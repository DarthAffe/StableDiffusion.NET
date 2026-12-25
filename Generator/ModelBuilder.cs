using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Enumeration;
using System.Linq;

namespace StableDiffusion.NET.Generator;

public sealed class ModelBuilder
{
    #region Constants

    private const string AUTO = "auto";

    #endregion

    #region Properties & Fields

    private readonly Mapping _mapping;
    private readonly Upstream _upstream;
    private readonly NameBuilder _names;

    private readonly List<OptionSpec> _specs;
    private readonly Dictionary<string, ManagedEnum> _enums = [];
    private readonly Dictionary<string, ManagedClass> _groups = [];

    #endregion

    #region Constructors

    public ModelBuilder(Mapping mapping, Upstream upstream, IReadOnlyList<OptionSpec> obsolete)
    {
        this._mapping = mapping;
        this._upstream = upstream;

        _names = new NameBuilder(mapping);
        _specs = [.. upstream.Options, .. obsolete];
    }

    #endregion

    #region Methods

    public ManagedModel Build()
    {
        string? unknownKey = _mapping.ModelDefaults.FirstOrDefault(x => _specs.All(s => s.Key != x));
        if (unknownKey != null) throw new GeneratorException($"mapping.json: The key '{unknownKey}' used by modelDefaults does not exist.");

        foreach (NativeEnum native in _upstream.Api.Enums)
            _enums[native.Name] = BuildHeaderEnum(native);

        List<ManagedClass> roots = [];
        foreach (Operations operation in Enum.GetValues<Operations>())
        {
            // The parameters of UpscaleModel.Upscale don't have a class
            if (!_mapping.Operations.TryGetValue(operation.ToString().ToLowerInvariant(), out string? name)) continue;

            ManagedClass root = new(name, operation, BuildProperties(string.Empty, operation), BuildGroups(string.Empty, operation));
            ValidateNames(root);

            roots.Add(root);
        }

        List<ManagedAsset> assets = BuildAssets(out List<string> missingAssets, out List<string> unusedAssets);

        return new ManagedModel(roots,
            [.. _groups.Values.OrderBy(x => x.Name, StringComparer.Ordinal)],
            [.. _enums.Values.OrderBy(x => x.Name, StringComparer.Ordinal)],
                                assets,
                                missingAssets,
                                unusedAssets);
    }

    private List<ManagedAsset> BuildAssets(out List<string> missing, out List<string> unused)
    {
        List<ManagedAsset> assets = [];
        missing = [];

        foreach (AssetMapping asset in _mapping.Assets)
        {
            ReleaseAsset[] matches =
            [
                .. _upstream.Version.Assets.Where(x =>
                    FileSystemName.MatchesSimpleExpression(asset.File, x.Name, false))
            ];
            if (matches.Length > 1) throw new GeneratorException($"mapping.json: '{asset.File}' matches multiple files ({string.Join(", ", matches.Select(x => x.Name))}).");

            if (matches.Length == 1)
                assets.Add(new ManagedAsset(asset.Backend, asset.Platforms, matches[0]));
            else
                missing.Add($"There is no file matching '{asset.File}', {asset.Backend} can't be downloaded on {string.Join(" and ", asset.Platforms)}");
        }

        unused = [.. _upstream.Version.Assets.Except(assets.Select(x => x.Asset)).Select(x => x.Name)];

        return assets;
    }

    #region Options

    // sample.guidance.txt_cfg is the property TxtCfg of the group sample.guidance
    private List<ManagedGroup> BuildGroups(string prefix, Operations? operation)
    {
        List<ManagedGroup> groups = [];
        foreach (string key in GetGroupKeys(prefix, operation))
        {
            string groupPrefix = $"{prefix}{key}.";
            string name = GetGroupName(groupPrefix);

            if (!_groups.TryGetValue(groupPrefix, out ManagedClass? managed))
            {
                // Groups are shared between operations and have to contain everything
                managed = new ManagedClass($"{name}Parameter", Operations.None, BuildProperties(groupPrefix, null), BuildGroups(groupPrefix, null));
                _groups[groupPrefix] = managed;
            }

            groups.Add(new ManagedGroup(_names.ToName(key), name, managed));
        }

        return groups;
    }

    private IEnumerable<string> GetGroupKeys(string prefix, Operations? operation)
        => GetSpecs(prefix, operation).Select(x => x.Key[prefix.Length..])
                                      .Where(x => x.Contains('.'))
                                      .Select(x => x.Split('.')[0])
                                      .Distinct()
                                      .Order(StringComparer.Ordinal);

    // The parents are only part of the name if it would not be unique without them
    private string GetGroupName(string prefix)
    {
        string name = prefix.TrimEnd('.').Split('.')[^1];
        bool isUnique = _specs.Select(x => x.Key[..(x.Key.LastIndexOf('.') + 1)])
                              .Distinct()
                              .Count(x => $".{x}".EndsWith($".{name}.", StringComparison.Ordinal)) <= 1;

        return _names.ToName(isUnique ? name : prefix);
    }

    private IEnumerable<OptionSpec> GetSpecs(string prefix, Operations? operation)
        => _specs.Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal))
                 .Where(x => (operation == null) || ((x.Operations & operation) != 0));

    private List<ManagedProperty> BuildProperties(string prefix, Operations? operation)
    {
        OptionSpec[] specs =
        [
            .. GetSpecs(prefix, operation).Where(x => !x.Key[prefix.Length..].Contains('.'))
                .OrderBy(x => _upstream.Config.GetIndex(GetConfigPath(x, operation)))
                .ThenBy(x => x.Key, StringComparer.Ordinal)
        ];

        Operations groupOperations = Operations.None;
        foreach (OptionSpec spec in specs)
            groupOperations |= spec.Operations;

        List<ManagedProperty> properties = [];
        foreach (OptionSpec spec in specs)
        {
            bool isPartial = (operation == null) && (spec.Operations != groupOperations);
            properties.Add(BuildProperty(spec, prefix, operation, isPartial));
        }

        return properties;
    }

    private ManagedProperty BuildProperty(OptionSpec spec, string prefix, Operations? operation, bool isPartial)
    {
        string key = spec.Key[prefix.Length..];
        string group = prefix.Length > 0 ? GetGroupName(prefix) : string.Empty;

        string name = _names.ToName(key);
        string? itemType = GetItemType(spec);
        ManagedEnum? managedEnum = GetEnum(spec);

        // Images and numbers are added at once
        bool isSingleItem = GetIsSingleItem(spec.Type);
        string with = $"With{group}{(isSingleItem ? NameBuilder.ToSingular(name) : name)}";
        if (key == "enabled")
        {
            name = "IsEnabled";
            with = $"With{group}";
        }

        string? nativeDefault = GetNativeDefault(spec, managedEnum, operation);
        ManagedEnumMember? defaultMember = managedEnum?.Members.FirstOrDefault(x => x.NativeName == nativeDefault);
        string? defaultValue = GetDefault(spec, managedEnum, defaultMember, nativeDefault);

        string type = $"List<{itemType}>";
        if (itemType == null)
            type = defaultValue != null ? GetTypeName(spec, managedEnum) : $"{GetTypeName(spec, managedEnum)}?";

        return new ManagedProperty
        {
            Spec = spec,
            Name = name,
            Type = type,
            ItemType = itemType,
            IsSingleItem = isSingleItem,
            Doc = CreateDoc(spec, defaultMember?.Name ?? nativeDefault, operation, isPartial),
            Default = defaultValue,
            NativeDefault = nativeDefault,
            With = with,
            IsMask = key.Split('_').Contains("mask"),
            Enum = managedEnum
        };
    }

    private static string? GetItemType(OptionSpec spec)
        => spec.Type switch
        {
            OptionType.Loras => "Lora",
            OptionType.Embeddings => "Embedding",
            OptionType.Audios => "Audio",
            OptionType.Videos => "Video",
            OptionType.Tensors => "IImage",
            OptionType.Tensor when spec.IsVideoTensor => "IImage",
            OptionType.Floats => "float",
            OptionType.Ints => "int",
            _ => null
        };

    private static bool GetIsSingleItem(OptionType type) => type is OptionType.Loras or OptionType.Embeddings or OptionType.Audios or OptionType.Videos;

    private static string GetTypeName(OptionSpec spec, ManagedEnum? managedEnum)
        => spec.Type switch
        {
            OptionType.Bool => "bool",
            OptionType.Int => spec.Is64Bit ? "long" : "int",
            OptionType.Float => "float",
            OptionType.String => managedEnum?.Name ?? "string",
            OptionType.Tensor => "IImage",
            _ => throw new GeneratorException($"Unknown type '{spec.Type}' for key '{spec.Key}'.")
        };

    private string? CreateDoc(OptionSpec spec, string? defaultValue, Operations? operation, bool isPartial)
    {
        string? path = GetConfigPath(spec, operation);
        string? comment = path != null ? _upstream.Config.GetComment(path) : null;

        if ((defaultValue != null) && _mapping.ModelDefaults.Contains(spec.Key))
            defaultValue += ", some models have their own";

        List<string> lines = [];
        if (comment != null)
            lines.Add(comment);

        if (defaultValue != null)
        {
            if (lines.Count == 0)
                lines.Add($"default: {defaultValue}");
            else if (!lines[0].Contains("(default"))
                lines[0] += $" (default: {defaultValue})";
        }

        if (isPartial)
            lines.Add($"only supported for: {spec.Operations.ToString().ToLowerInvariant()}");

        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    // Paths start with the name of the operation they belong to
    private static string? GetConfigPath(OptionSpec spec, Operations? operation)
    {
        string prefix = $"{operation.ToString()?.ToLowerInvariant()}.";

        return spec.ConfigPaths.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal)) ?? spec.ConfigPaths.FirstOrDefault();
    }

    private string? GetNativeDefault(OptionSpec spec, ManagedEnum? managedEnum, Operations? operation)
    {
        // Groups are shared between operations, there is only a default if it's the same for all of them
        IEnumerable<string> paths = spec.ConfigPaths;
        if ((operation != null) && (GetConfigPath(spec, operation) is { } path))
            paths = [path];

        string?[] values = [.. paths.Select(_upstream.Config.GetDefault).Distinct()];
        if (values.Length != 1) return null;

        string? value = values[0];
        if (value == null) return null;

        if (spec.AllowAuto && value.EndsWith("_COUNT", StringComparison.Ordinal)) return AUTO;
        if (spec.ParseFunction == null) return GetDefaultText(spec.Type, value);

        // Enums without a value are 0
        return value == "{}" ? managedEnum?.Members[0].NativeName : _upstream.Values.GetName(spec.ParseFunction, value);
    }

    private string? GetDefault(OptionSpec spec, ManagedEnum? managedEnum, ManagedEnumMember? member, string? nativeDefault)
    {
        if (_mapping.ModelDefaults.Contains(spec.Key)) return null;
        if (member != null) return $"{managedEnum?.Name}.{member.Name}";

        switch (spec.Type)
        {
            case OptionType.Bool:
                return nativeDefault;

            case OptionType.Int when long.TryParse(nativeDefault, CultureInfo.InvariantCulture, out _):
                return nativeDefault;

            case OptionType.Float when float.TryParse(nativeDefault, CultureInfo.InvariantCulture, out _):
                return $"{nativeDefault}f";

            default:
                return null;
        }
    }

    private static string? GetDefaultText(OptionType type, string value)
    {
        switch (value)
        {
            case "nullptr":
                return null;

            case "INFINITY":
                return "automatic";

            case "sd_get_num_physical_cores()":
                return "number of physical cores";
        }

        bool isEmpty = value == "{}";
        switch (type)
        {
            case OptionType.Bool when isEmpty:
                return "false";

            case OptionType.Bool when value is "true" or "false":
                return value;

            case OptionType.Int when isEmpty:
                return "0";

            case OptionType.Int when long.TryParse(value, CultureInfo.InvariantCulture, out _):
                return value;

            case OptionType.Float when isEmpty:
                return "0";

            case OptionType.Float when float.TryParse(value.TrimEnd('f'), CultureInfo.InvariantCulture, out float number):
                return number.ToString(CultureInfo.InvariantCulture);

            case OptionType.String when value.StartsWith('"'):
                return value.Trim('"');

            default:
                return null;
        }
    }

    #endregion

    #region Enums

    private ManagedEnum? GetEnum(OptionSpec spec)
    {
        if (_mapping.OptionEnums.TryGetValue(spec.Key, out string? optionEnum)) return GetOptionEnum(spec, optionEnum);
        if (spec.ParseFunction == null) return null;

        string nativeName = GetNativeEnum(spec.ParseFunction) ?? throw new GeneratorException($"The enum returned by '{spec.ParseFunction}' used by key '{spec.Key}' is unknown.");
        if (_enums.TryGetValue(nativeName, out ManagedEnum? existing)) return existing;

        IReadOnlyList<string> values = _upstream.Values.GetValues(spec.ParseFunction)
                                    ?? throw new GeneratorException($"No values found for '{spec.ParseFunction}' used by key '{spec.Key}'.");

        return AddEnum(nativeName, values, spec.AllowAuto);
    }

    private ManagedEnum GetOptionEnum(OptionSpec spec, string nativeName)
    {
        if (_enums.TryGetValue(nativeName, out ManagedEnum? existing)) return existing;

        IReadOnlyList<string> constants = _upstream.Values.GetConstants(nativeName)
                                       ?? throw new GeneratorException($"mapping.json: '{nativeName}' used by key '{spec.Key}' does not exist.");

        string prefix = GetCommonPrefix(constants);
        List<string> values =
            [.. constants.Select(x => x[prefix.Length..].ToLowerInvariant()).Where(x => x != "count")];

        return AddEnum(nativeName, values, spec.AllowAuto);
    }

    private ManagedEnum AddEnum(string nativeName, IReadOnlyList<string> values, bool allowAuto)
    {
        List<ManagedEnumMember> members = [];

        // The value is explicit to not change whenever a new member is added
        if (allowAuto && !values.Contains(AUTO))
            members.Add(new ManagedEnumMember(_names.ToMemberName(AUTO), -1, AUTO, null));

        IReadOnlyList<string> constants = _upstream.Values.GetConstants(nativeName) ?? [];
        for (int i = 0; i < values.Count; i++)
        {
            string? comment = i < constants.Count ? _upstream.Values.GetComment(constants[i]) : null;
            members.Add(new ManagedEnumMember(_names.ToMemberName(values[i]), null, values[i], comment));
        }

        ValidateMembers(nativeName, members);

        _enums[nativeName] = new ManagedEnum(_names.ToTypeName(nativeName), nativeName, false, null, true, members);
        return _enums[nativeName];
    }

    private string? GetNativeEnum(string parseFunction)
        => _upstream.Values.GetEnum(parseFunction) ?? _upstream.Api.Functions.FirstOrDefault(x => x.Name == parseFunction)?.ReturnType.Name;

    private ManagedEnum BuildHeaderEnum(NativeEnum native)
    {
        OptionSpec[] options =
            [.. _specs.Where(x => (x.ParseFunction != null) && (GetNativeEnum(x.ParseFunction) == native.Name))];
        bool allowAuto = options.Any(x => x.AllowAuto);

        string prefix = GetCommonPrefix([.. native.Members.Select(x => x.Name)]);

        List<ManagedEnumMember> members = [];
        foreach (NativeEnumMember member in native.Members)
        {
            string name = member.Name[prefix.Length..];
            string? comment = _upstream.Values.GetComment(member.Name);

            // Used as 'not specified' by options
            if (name == "COUNT")
            {
                if (allowAuto)
                    members.Add(new ManagedEnumMember(_names.ToMemberName(AUTO), member.Value, AUTO, null));

                continue;
            }

            // Names like Q4_K or BF16 are known in this spelling
            if (!name.Any(char.IsDigit))
                name = _names.ToMemberName(name);

            members.Add(new ManagedEnumMember(name, member.Value, null, comment));
        }

        ValidateMembers(native.Name, members);

        bool isInternal = (options.Length == 0) && !_mapping.PublicEnums.Contains(native.Name);
        string? nameFunction = options.Length > 0 ? GetNameFunction(native) : null;

        return new ManagedEnum(_names.ToTypeName(native.Name), native.Name, isInternal, nameFunction, options.Length > 0, members);
    }

    // sd_type_t -> sd_type_name
    private string GetNameFunction(NativeEnum native)
    {
        string name = $"{native.Name[..^"_t".Length]}_name";
        if (_upstream.Api.Functions.All(x => x.Name != name)) throw new GeneratorException($"There is no function '{name}' to get the names of '{native.Name}'.");

        return name;
    }

    private static string GetCommonPrefix(IReadOnlyList<string> constants)
    {
        string prefix = constants[0];
        foreach (string constant in constants)
            while (!constant.StartsWith(prefix, StringComparison.Ordinal))
                prefix = prefix[..^1];

        return prefix[..(prefix.LastIndexOf('_') + 1)];
    }

    #endregion

    #region Validation

    private static void ValidateMembers(string nativeName, List<ManagedEnumMember> members)
    {
        HashSet<string> names = [];
        foreach (ManagedEnumMember member in members)
            if (!names.Add(member.Name))
                throw new GeneratorException($"{member.Name} of {nativeName} is not unique, add a name to mapping.json.");
    }

    private static void ValidateNames(ManagedClass root)
    {
        Dictionary<string, string> keys = [];
        foreach (ManagedProperty property in root.GetAllProperties())
            if (!keys.TryAdd(property.With, property.Spec.Key))
                throw new GeneratorException($"{root.Name}: {property.With} is not unique ({keys[property.With]}, {property.Spec.Key}), add a name to mapping.json.");
    }

    #endregion

    #endregion
}
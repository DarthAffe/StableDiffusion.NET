using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using HPPH;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// Reading a value as something different than its <see cref="Kind" /> throws a <see cref="StableDiffusionException" />.
/// </summary>
[PublicAPI]
public sealed unsafe class DglValue : IReadOnlyList<DglValue>
{
    #region Properties & Fields

    private readonly NativeHandle _result;
    private readonly Native.Types.sd_dgl_value_t* _value;

    /// <summary>
    /// defines which method is able to read the value
    /// </summary>
    public DglValueKind Kind
    {
        get
        {
            using NativeUsage _ = _result.Use();

            return Native.sd_dgl_value_kind(_value);
        }
    }

    /// <summary>
    /// only set if the value is part of a dictionary
    /// </summary>
    public string? Name
    {
        get
        {
            using NativeUsage _ = _result.Use();

            return Native.sd_dgl_value_name(_value);
        }
    }

    /// <summary>
    /// number of elements in a list or dictionary, 0 for everything else
    /// </summary>
    public int Count
    {
        get
        {
            using NativeUsage _ = _result.Use();

            return (int)Native.sd_dgl_value_count(_value);
        }
    }

    #endregion

    #region Indexer

    /// <summary>
    /// element of a list or dictionary
    /// </summary>
    public DglValue this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

            using NativeUsage _ = _result.Use();

            return new DglValue(_result, Native.sd_dgl_value_at(_value, (nuint)index));
        }
    }

    /// <summary>
    /// value of a dictionary, throws if it does not exist
    /// </summary>
    public DglValue this[string name]
    {
        get
        {
            if (!TryGet(name, out DglValue? value)) throw new KeyNotFoundException($"The value does not contain '{name}'.");

            return value;
        }
    }

    #endregion

    #region Constructors

    internal DglValue(NativeHandle result, Native.Types.sd_dgl_value_t* value)
    {
        if (value == null) throw StableDiffusionException.Create(Status.InvalidArgument, "Reading the value");

        this._result = result;
        this._value = value;
    }

    #endregion

    #region Methods

    /// <summary>
    /// gets the value of a dictionary
    /// </summary>
    public bool TryGet(string name, [NotNullWhen(true)] out DglValue? value)
    {
        ArgumentNullException.ThrowIfNull(name);

        using NativeUsage _ = _result.Use();

        Native.Types.sd_dgl_value_t* field = Native.sd_dgl_value_field(_value, name);
        value = field == null ? null : new DglValue(_result, field);

        return value != null;
    }

    /// <summary>
    /// reads a <see cref="DglValueKind.Bool" />
    /// </summary>
    public bool AsBool()
    {
        using NativeUsage _ = _result.Use();

        ThrowIfFailed(Native.sd_dgl_value_get_bool(_value, out bool value));

        return value;
    }

    /// <summary>
    /// reads a <see cref="DglValueKind.Int" />
    /// </summary>
    public long AsInt()
    {
        using NativeUsage _ = _result.Use();

        ThrowIfFailed(Native.sd_dgl_value_get_int(_value, out long value));

        return value;
    }

    /// <summary>
    /// reads a <see cref="DglValueKind.Number" />
    /// </summary>
    public double AsNumber()
    {
        using NativeUsage _ = _result.Use();

        ThrowIfFailed(Native.sd_dgl_value_get_number(_value, out double value));

        return value;
    }

    /// <summary>
    /// reads a <see cref="DglValueKind.String" />
    /// </summary>
    public string AsString()
    {
        using NativeUsage _ = _result.Use();

        ThrowIfFailed(Native.sd_dgl_value_get_string(_value, out byte* value, out nuint size));

        return Encoding.UTF8.GetString(value, (int)size);
    }

    /// <summary>
    /// copies the data of <see cref="DglValueKind.Bytes" />
    /// </summary>
    public byte[] AsBytes()
    {
        using NativeUsage _ = _result.Use();

        ThrowIfFailed(Native.sd_dgl_value_get_bytes(_value, out void* value, out nuint size));

        return new ReadOnlySpan<byte>(value, (int)size).ToArray();
    }

    /// <summary>
    /// copies the data of a <see cref="DglValueKind.Tensor" />
    /// </summary>
    public DglTensor AsTensor()
    {
        using NativeUsage _ = _result.Use();

        return DglTensor.FromNative(GetTensor());
    }

    /// <summary>
    /// Only byte-tensors with the shape [channels, width, height] are supported, use image::to_u8 in the script to convert others.
    /// </summary>
    public IImage AsImage()
    {
        using NativeUsage _ = _result.Use();

        return ImageHelper.ToImage(GetTensor());
    }

    private Native.Types.sd_tensor_t* GetTensor()
    {
        Native.Types.sd_tensor_t* tensor = Native.sd_dgl_value_tensor(_value);
        if (tensor == null) throw StableDiffusionException.Create(Status.TypeMismatch, "Reading the tensor");

        return tensor;
    }

    private static void ThrowIfFailed(Status status) => StableDiffusionException.ThrowIfFailed(status, "Reading the value");

    /// <summary>
    /// enumerates the elements of a list or dictionary
    /// </summary>
    public IEnumerator<DglValue> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
            yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    #endregion
}
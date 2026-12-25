using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record ManagedClass(string Name, Operations Operation, IReadOnlyList<ManagedProperty> Properties, IReadOnlyList<ManagedGroup> Groups)
{
    #region Properties & Fields

    public bool IsRoot => Operation != Operations.None;
    public string Extension => $"{Name}Extension";

    #endregion

    #region Methods

    public IEnumerable<ManagedProperty> GetAllProperties()
    {
        foreach (ManagedProperty property in Properties)
            yield return property;

        foreach (ManagedGroup group in Groups)
            foreach (ManagedProperty property in group.Class.GetAllProperties())
                yield return property;
    }

    #endregion
}
using System;
using HPPH;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// value for a parameter of the main-function
/// </summary>
[PublicAPI]
public sealed class DglInput
{
    #region Properties & Fields

    /// <summary>
    /// name of the parameter in the script
    /// </summary>
    public string Name { get; }

    internal object Value { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// passes a tensor
    /// </summary>
    public DglInput(string name, DglTensor tensor)
        : this(name, tensor, nameof(tensor))
    { }

    /// <summary>
    /// passes a tensor with the shape [channels, width, height]
    /// </summary>
    public DglInput(string name, IImage image)
        : this(name, image, nameof(image))
    { }

    /// <summary>
    /// passes a string
    /// </summary>
    public DglInput(string name, string text)
        : this(name, text, nameof(text))
    { }

    /// <summary>
    /// passes raw data, e.g. the content of a file
    /// </summary>
    public DglInput(string name, byte[] data)
        : this(name, data, nameof(data))
    { }

    private DglInput(string name, object value, string valueName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value, valueName);

        this.Name = name;
        this.Value = value;
    }

    #endregion
}
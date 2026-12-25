using System;
using System.Runtime.InteropServices;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// multidimensional array
/// </summary>
[PublicAPI]
public sealed class DglTensor
{
    #region Properties & Fields

    private readonly byte[] _data;

    /// <summary>
    /// type of the elements
    /// </summary>
    public DglTensorType Type { get; }

    /// <summary>
    /// dimensions starting with the contiguous one, e.g. [channels, width, height] for an image
    /// </summary>
    public long[] Shape { get; }

    #endregion

    #region Constructors

    private DglTensor(DglTensorType type, long[] shape, byte[] data)
    {
        this.Type = type;
        this.Shape = shape;
        this._data = data;
    }

    #endregion

    #region Methods

    /// <summary>
    /// copies the data, supported types are byte, int, long, float and double
    /// </summary>
    public static DglTensor Create<T>(ReadOnlySpan<T> data, params long[] shape)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(shape);

        long count = 1;
        foreach (long dimension in shape)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(dimension, nameof(shape));
            count = checked(count * dimension);
        }

        if (count != data.Length) throw new ArgumentException($"The shape requires {count} elements but the data contains {data.Length}.", nameof(shape));

        DglTensorType type = (DglTensorType)NativeTensor.GetNativeType<T>();

        return new DglTensor(type, shape, [.. MemoryMarshal.AsBytes(data)]);
    }

    /// <summary>
    /// throws if T does not match <see cref="Type" />
    /// </summary>
    public ReadOnlySpan<T> AsSpan<T>()
        where T : unmanaged
    {
        if (NativeTensor.GetNativeType<T>() != (int)Type) throw new InvalidOperationException($"The tensor contains {Type} but not {typeof(T).Name}.");

        return MemoryMarshal.Cast<byte, T>(_data);
    }

    internal NativeTensor ToNative() => NativeTensor.Create<byte>((int)Type, _data, Shape);

    internal static unsafe DglTensor FromNative(Native.Types.sd_tensor_t* tensor)
    {
        DglTensorType type = (DglTensorType)Native.sd_tensor_type(tensor);
        long[] shape = NativeTensor.GetShape(tensor);
        byte[] data = [.. NativeTensor.GetData<byte>(tensor)];

        return new DglTensor(type, shape, data);
    }

    #endregion
}
namespace StableDiffusion.NET;

/// <summary>
/// type of the elements in a <see cref="DglTensor" />
/// </summary>
public enum DglTensorType
{
    /// <summary>
    /// byte
    /// </summary>
    U8 = Native.SD_TENSOR_U8,

    /// <summary>
    /// int
    /// </summary>
    I32 = Native.SD_TENSOR_I32,

    /// <summary>
    /// long
    /// </summary>
    I64 = Native.SD_TENSOR_I64,

    /// <summary>
    /// float
    /// </summary>
    F32 = Native.SD_TENSOR_F32,

    /// <summary>
    /// double
    /// </summary>
    F64 = Native.SD_TENSOR_F64
}
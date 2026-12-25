using System;

namespace StableDiffusion.NET;

internal sealed unsafe class NativeTensor : IDisposable
{
    #region Properties & Fields

    private bool _disposed;

    public Native.Types.sd_tensor_t* Handle { get; private set; }

    #endregion

    #region Constructors

    private NativeTensor(Native.Types.sd_tensor_t* handle)
    {
        this.Handle = handle;
    }

    ~NativeTensor() => Dispose();

    #endregion

    #region Methods

    public static NativeTensor Create<T>(ReadOnlySpan<T> data, params ReadOnlySpan<long> shape)
        where T : unmanaged
        => Create(GetNativeType<T>(), data, shape);

    // The data is copied, the shape starts with the contiguous dimension
    public static NativeTensor Create<T>(int type, ReadOnlySpan<T> data, params ReadOnlySpan<long> shape)
        where T : unmanaged
    {
        fixed (T* dataPtr = data)
        fixed (long* shapePtr = shape)
        {
            nuint sizeInBytes = (nuint)data.Length * (nuint)sizeof(T);

            Native.Types.sd_tensor_t* handle = Native.sd_tensor_create(type, (nuint)shape.Length, shapePtr, dataPtr, sizeInBytes);
            if (handle == null) throw StableDiffusionException.Create(Status.InvalidArgument, "Creating the tensor");

            return new NativeTensor(handle);
        }
    }

    public static long[] GetShape(Native.Types.sd_tensor_t* tensor)
    {
        long[] shape = new long[(int)Native.sd_tensor_rank(tensor)];
        for (int i = 0; i < shape.Length; i++)
            shape[i] = Native.sd_tensor_dim(tensor, (nuint)i);

        return shape;
    }

    // Only valid as long as the tensor is
    public static ReadOnlySpan<T> GetData<T>(Native.Types.sd_tensor_t* tensor)
        where T : unmanaged
    {
        long count = (long)Native.sd_tensor_byte_size(tensor) / sizeof(T);

        return new ReadOnlySpan<T>(Native.sd_tensor_data(tensor), checked((int)count));
    }

    public static int GetNativeType<T>()
        where T : unmanaged
    {
        if (typeof(T) == typeof(byte)) return Native.SD_TENSOR_U8;
        if (typeof(T) == typeof(int)) return Native.SD_TENSOR_I32;
        if (typeof(T) == typeof(long)) return Native.SD_TENSOR_I64;
        if (typeof(T) == typeof(float)) return Native.SD_TENSOR_F32;
        if (typeof(T) == typeof(double)) return Native.SD_TENSOR_F64;

        throw new NotSupportedException($"Tensors of '{typeof(T).Name}' are not supported.");
    }

    public void Dispose()
    {
        if (_disposed) return;

        if (Handle != null)
            Native.sd_tensor_free(Handle);

        Handle = null;

        GC.SuppressFinalize(this);
        _disposed = true;
    }

    #endregion
}
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using HPPH;

namespace StableDiffusion.NET;

internal sealed unsafe class NativeDglInputs : IDisposable
{
    #region Properties & Fields

    private bool _disposed;

    private readonly List<nint> _strings = [];
    private readonly List<NativeTensor> _tensors = [];
    private readonly List<GCHandle> _buffers = [];

    public Native.Types.sd_dgl_input_t* Handle { get; private set; }
    public nuint Count { get; }

    #endregion

    #region Constructors

    public NativeDglInputs(IReadOnlyList<DglInput> inputs)
    {
        this.Count = (nuint)inputs.Count;

        if (inputs.Count == 0) return;

        Handle = (Native.Types.sd_dgl_input_t*)NativeMemory.AllocZeroed(Count, (nuint)sizeof(Native.Types.sd_dgl_input_t));
        try
        {
            for (int i = 0; i < inputs.Count; i++)
                Handle[i] = ToNative(inputs[i]);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    ~NativeDglInputs() => Dispose();

    #endregion

    #region Methods

    private Native.Types.sd_dgl_input_t ToNative(DglInput input)
    {
        Native.Types.sd_dgl_input_t native = new() { name = ToNative(input.Name) };

        switch (input.Value)
        {
            case DglTensor tensor:
                native.kind = DglInputKind.Tensor;
                native.value.tensor = AddTensor(tensor.ToNative());
                break;

            case IImage image:
                native.kind = DglInputKind.Tensor;
                native.value.tensor = AddTensor(image.ToTensor());
                break;

            case string text:
                native.kind = DglInputKind.String;
                native.value.@string = ToNative(text);
                break;

            case byte[] data:
                GCHandle buffer = GCHandle.Alloc(data, GCHandleType.Pinned);
                _buffers.Add(buffer);

                native.kind = DglInputKind.Bytes;
                native.value.bytes.data = (void*)buffer.AddrOfPinnedObject();
                native.value.bytes.size = (nuint)data.Length;
                break;

            default:
                throw new NotSupportedException($"Inputs of type '{input.Value.GetType().Name}' are not supported.");
        }

        return native;
    }

    private byte* ToNative(string text)
    {
        nint ptr = Marshal.StringToCoTaskMemUTF8(text);
        _strings.Add(ptr);

        return (byte*)ptr;
    }

    private Native.Types.sd_tensor_t* AddTensor(NativeTensor tensor)
    {
        _tensors.Add(tensor);

        return tensor.Handle;
    }

    public void Dispose()
    {
        if (_disposed) return;

        foreach (nint ptr in _strings)
            Marshal.FreeCoTaskMem(ptr);

        foreach (NativeTensor tensor in _tensors)
            tensor.Dispose();

        foreach (GCHandle buffer in _buffers)
            buffer.Free();

        if (Handle != null)
            NativeMemory.Free(Handle);

        Handle = null;

        GC.SuppressFinalize(this);
        _disposed = true;
    }

    #endregion
}
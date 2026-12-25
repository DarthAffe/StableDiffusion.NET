namespace StableDiffusion.NET.Generator;

// IsConst: const T*, IsPointerConst: T* const* (used for arrays)
public sealed record NativeType(NativeTypeKind Kind, string Name, int PointerDepth, bool IsConst, bool IsPointerConst = false)
{
    #region Properties & Fields

    public bool IsString => (Kind == NativeTypeKind.Char) && (PointerDepth == 1) && IsConst;

    #endregion

    #region Methods

    public override string ToString() => (IsConst ? "const " : "") + Name + new string('*', PointerDepth);

    #endregion
}
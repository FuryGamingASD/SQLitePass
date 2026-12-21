namespace SQLitePass.Core.Services;

/// <summary>
/// Signals invalid or unresolved KeePass field-reference input during Auto-Type compilation.
/// This is user-authored configuration, not evidence that the vault storage is corrupt.
/// </summary>
public sealed class AutoTypeReferenceException : ArgumentException
{
    public AutoTypeReferenceException(string message) : base(message) { }
}

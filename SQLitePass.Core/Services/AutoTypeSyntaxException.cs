namespace SQLitePass.Core.Services;

/// <summary>Invalid user-authored Auto-Type syntax.</summary>
public sealed class AutoTypeSyntaxException(string message) : ArgumentException(message);

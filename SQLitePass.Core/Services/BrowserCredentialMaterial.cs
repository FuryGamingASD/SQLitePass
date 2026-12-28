using System.Security.Cryptography;

namespace SQLitePass.Core.Services;

/// <summary>Short-lived UTF-8 credential buffers produced only after browser authorization.</summary>
public sealed class BrowserCredentialMaterial : IDisposable
{
    private byte[]? _userNameUtf8;
    private byte[]? _passwordUtf8;

    internal BrowserCredentialMaterial(byte[] userNameUtf8, byte[] passwordUtf8)
    {
        _userNameUtf8 = userNameUtf8 ?? throw new ArgumentNullException(nameof(userNameUtf8));
        _passwordUtf8 = passwordUtf8 ?? throw new ArgumentNullException(nameof(passwordUtf8));
    }

    public ReadOnlyMemory<byte> UserNameUtf8 => _userNameUtf8 ?? throw new ObjectDisposedException(nameof(BrowserCredentialMaterial));
    public ReadOnlyMemory<byte> PasswordUtf8 => _passwordUtf8 ?? throw new ObjectDisposedException(nameof(BrowserCredentialMaterial));

    public void Dispose()
    {
        byte[]? userName = Interlocked.Exchange(ref _userNameUtf8, null);
        byte[]? password = Interlocked.Exchange(ref _passwordUtf8, null);
        if (userName != null) CryptographicOperations.ZeroMemory(userName);
        if (password != null) CryptographicOperations.ZeroMemory(password);
    }
}

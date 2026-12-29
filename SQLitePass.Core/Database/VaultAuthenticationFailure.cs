using System.Security.Cryptography;

namespace SQLitePass.Core.Database;

/// <summary>Marks a cryptographic exception caused by an incorrect vault credential.</summary>
public static class VaultAuthenticationFailure
{
    private const string ExceptionMarker = "SQLitePass.Core.Database.VaultAuthenticationFailure";

    public static CryptographicException CreateException()
    {
        var exception = new CryptographicException("Credenziale del vault non corretta.");
        exception.Data[ExceptionMarker] = true;
        return exception;
    }

    public static bool IsAuthenticationFailure(CryptographicException exception) =>
        exception.Data[ExceptionMarker] is true;
}

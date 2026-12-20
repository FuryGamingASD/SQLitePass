using System.Globalization;
using System.Security.Cryptography;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public readonly record struct HmacOtpGeneration(string Value, ulong UsedCounter, ulong NextCounter);

/// <summary>Generates KeePass-compatible RFC 4226 codes and validates the stored counter.</summary>
public static class HmacOtpService
{
    public static void ValidateConfiguration(PwEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        byte[] secret = TimeOtpService.ReadProtectedOtpSecret(entry, "HmacOtp");
        try
        {
            if (ReadCounter(entry) == ulong.MaxValue)
                throw new InvalidDataException("The KeePass HmacOtp-Counter cannot be incremented further.");
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public static HmacOtpGeneration GenerateNext(PwEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ulong counter = ReadCounter(entry);
        if (counter == ulong.MaxValue)
            throw new InvalidDataException("The KeePass HmacOtp-Counter cannot be incremented further.");

        byte[] secret = TimeOtpService.ReadProtectedOtpSecret(entry, "HmacOtp");
        byte[] counterBytes = new byte[8];
        byte[]? digest = null;
        try
        {
            ulong encodedCounter = counter;
            for (int index = 7; index >= 0; index--)
            {
                counterBytes[index] = (byte)encodedCounter;
                encodedCounter >>= 8;
            }
            digest = HMACSHA1.HashData(secret, counterBytes);
            int offset = digest[^1] & 0x0F;
            uint binaryCode = ((uint)(digest[offset] & 0x7F) << 24) |
                ((uint)digest[offset + 1] << 16) | ((uint)digest[offset + 2] << 8) | digest[offset + 3];
            string value = (binaryCode % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            return new HmacOtpGeneration(value, counter, counter + 1);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            CryptographicOperations.ZeroMemory(counterBytes);
            if (digest != null) CryptographicOperations.ZeroMemory(digest);
        }
    }

    public static ulong ReadCounter(PwEntry entry)
    {
        var fields = entry.CustomFields
            .Where(field => field.Key.Equals("HmacOtp-Counter", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (fields.Length > 1) throw new InvalidDataException("KeePass HmacOtp-Counter occurs more than once.");
        if (fields.Length == 0) return 0;
        string value = fields[0].Value.Trim();
        if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong counter))
            throw new InvalidDataException("KeePass HmacOtp-Counter must be an unsigned decimal integer.");
        return counter;
    }
}

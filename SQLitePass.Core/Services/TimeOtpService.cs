using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public readonly record struct TimeOtpCode(string Value, long SecondsRemaining, TimeSpan TimeUntilExpiry);

/// <summary>Generates KeePass-compatible RFC 6238 codes from protected TimeOtp-* custom fields.</summary>
public static class TimeOtpService
{
    private const int MaximumEncodedSecretLength = 4096;
    private const int MaximumSecretBytes = 1024;

    public static TimeOtpCode Generate(PwEntry entry, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        byte[] secret = ReadProtectedOtpSecret(entry, "TimeOtp");
        byte[] counterBytes = new byte[8];
        byte[]? digest = null;
        try
        {
            int digits = ReadOptionalInteger(entry, "TimeOtp-Length", 6, 1, 8);
            uint period = ReadOptionalUnsignedInteger(entry, "TimeOtp-Period", 30);
            string algorithm = ReadOptionalString(entry, "TimeOtp-Algorithm") ?? "HMAC-SHA-1";
            DateTimeOffset timestamp = now ?? DateTimeOffset.UtcNow;
            long unixSeconds = timestamp.ToUnixTimeSeconds();
            if (unixSeconds < 0) throw new InvalidDataException("TOTP is unavailable before the Unix epoch.");

            ulong counter = (ulong)(unixSeconds / period);
            for (int index = 7; index >= 0; index--)
            {
                counterBytes[index] = (byte)counter;
                counter >>= 8;
            }

            digest = algorithm.ToUpperInvariant() switch
            {
                "HMAC-SHA-1" => HMACSHA1.HashData(secret, counterBytes),
                "HMAC-SHA-256" => HMACSHA256.HashData(secret, counterBytes),
                "HMAC-SHA-512" => HMACSHA512.HashData(secret, counterBytes),
                _ => throw new InvalidDataException("TimeOtp-Algorithm must be HMAC-SHA-1, HMAC-SHA-256 or HMAC-SHA-512.")
            };

            int offset = digest[^1] & 0x0F;
            uint binaryCode = ((uint)(digest[offset] & 0x7F) << 24) |
                ((uint)digest[offset + 1] << 16) | ((uint)digest[offset + 2] << 8) | digest[offset + 3];
            uint divisor = 1;
            for (int index = 0; index < digits; index++) divisor *= 10;
            string code = (binaryCode % divisor).ToString($"D{digits}", CultureInfo.InvariantCulture);
            uint secondsRemaining = period - (uint)(unixSeconds % period);
            long fractionalTicks = timestamp.UtcDateTime.Ticks % TimeSpan.TicksPerSecond;
            TimeSpan timeUntilExpiry = TimeSpan.FromSeconds(secondsRemaining) - TimeSpan.FromTicks(fractionalTicks);
            return new TimeOtpCode(code, secondsRemaining, timeUntilExpiry);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            CryptographicOperations.ZeroMemory(counterBytes);
            if (digest != null) CryptographicOperations.ZeroMemory(digest);
        }
    }

    internal static byte[] ReadProtectedOtpSecret(PwEntry entry, string prefix)
    {
        (string Key, string Encoding)[] supported =
        [
            ($"{prefix}-Secret", "UTF-8"),
            ($"{prefix}-Secret-Hex", "HEX"),
            ($"{prefix}-Secret-Base32", "BASE32"),
            ($"{prefix}-Secret-Base64", "BASE64")
        ];
        var matches = supported
            .SelectMany(candidate => entry.CustomFields.Where(field => field.Key.Equals(candidate.Key, StringComparison.OrdinalIgnoreCase))
                .Select(field => (Field: field, candidate.Encoding)))
            .ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"Configure exactly one KeePass {prefix}-Secret field.");

        var (field, encoding) = matches[0];
        if (!field.IsProtected)
            throw new InvalidDataException($"The KeePass {prefix} secret must be a protected custom field.");
        string value = encoding == "UTF-8" ? field.Value : field.Value.Trim();
        if (value.Length is < 1 or > MaximumEncodedSecretLength)
            throw new InvalidDataException($"The KeePass {prefix} secret has an invalid length.");

        byte[] secret;
        try
        {
            secret = encoding switch
            {
                "UTF-8" => new UTF8Encoding(false, true).GetBytes(value),
                "HEX" => Convert.FromHexString(value),
                "BASE32" => DecodeBase32(value),
                "BASE64" => Convert.FromBase64String(value),
                _ => throw new InvalidOperationException("Unknown internal secret encoding.")
            };
        }
        catch (Exception error) when (error is FormatException or ArgumentException or DecoderFallbackException)
        {
            throw new InvalidDataException($"The KeePass {prefix} secret encoding is invalid.", error);
        }

        if (secret.Length is < 1 or > MaximumSecretBytes)
        {
            CryptographicOperations.ZeroMemory(secret);
            throw new InvalidDataException($"The KeePass {prefix} secret must decode to between 1 and 1024 bytes.");
        }
        return secret;
    }

    private static byte[] DecodeBase32(string value)
    {
        int paddingStart = value.IndexOf('=');
        string text = paddingStart < 0 ? value : value[..paddingStart];
        if (text.Length == 0) throw new FormatException("The Base32 secret is empty.");
        if (paddingStart >= 0)
        {
            int expectedPadding = (text.Length % 8) switch
            {
                2 => 6,
                4 => 4,
                5 => 3,
                7 => 1,
                _ => 0
            };
            if (expectedPadding == 0 || value.Length - paddingStart != expectedPadding)
                throw new FormatException("The Base32 secret has invalid padding.");
        }
        var result = new byte[(text.Length * 5) / 8];
        uint buffer = 0;
        int bits = 0;
        int output = 0;
        bool valid = false;
        try
        {
            foreach (char character in text)
            {
                int value5 = character switch
                {
                    >= 'A' and <= 'Z' => character - 'A',
                    >= 'a' and <= 'z' => character - 'a',
                    >= '2' and <= '7' => character - '2' + 26,
                    _ => throw new FormatException("The Base32 secret contains an invalid character.")
                };
                buffer = (buffer << 5) | (uint)value5;
                bits += 5;
                if (bits < 8) continue;
                bits -= 8;
                result[output++] = (byte)(buffer >> bits);
                buffer &= (1u << bits) - 1;
            }
            if (bits >= 5 || (bits > 0 && buffer != 0))
                throw new FormatException("The Base32 secret has invalid trailing bits.");
            valid = true;
            return result;
        }
        finally
        {
            if (!valid) CryptographicOperations.ZeroMemory(result);
        }
    }

    private static string? ReadOptionalString(PwEntry entry, string key)
    {
        var fields = entry.CustomFields.Where(field => field.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (fields.Length > 1) throw new InvalidDataException($"The KeePass TOTP field {key} occurs more than once.");
        if (fields.Length == 0) return null;
        string value = fields[0].Value.Trim();
        return value.Length == 0 ? null : value;
    }

    private static int ReadOptionalInteger(PwEntry entry, string key, int fallback, int minimum, int maximum)
    {
        string? value = ReadOptionalString(entry, key);
        if (value == null) return fallback;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed < minimum || parsed > maximum)
            throw new InvalidDataException($"The KeePass TOTP field {key} must be between {minimum} and {maximum}.");
        return parsed;
    }

    private static uint ReadOptionalUnsignedInteger(PwEntry entry, string key, uint fallback)
    {
        string? value = ReadOptionalString(entry, key);
        if (value == null) return fallback;
        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed) || parsed == 0)
            throw new InvalidDataException($"The KeePass TOTP field {key} must be between 1 and {uint.MaxValue}.");
        return parsed;
    }
}

using System.Globalization;
using System.Security.Cryptography;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public enum OtpAuthKind
{
    TimeBased,
    CounterBased
}

public sealed record OtpAuthSettings(
    OtpAuthKind Kind,
    string Base32Secret,
    int Digits,
    uint PeriodSeconds,
    string KeePassAlgorithm,
    ulong Counter);

/// <summary>Parses the Google Authenticator Key URI format without silently dropping unsupported settings.</summary>
public static class OtpAuthUriParser
{
    private static readonly HashSet<string> AllowedParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "secret", "issuer", "algorithm", "digits", "period", "counter"
    };

    public static OtpAuthSettings Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        string input = value.Trim();
        if (input.Length > 8192 || input.Any(char.IsControl))
            throw new InvalidDataException("The OTP authentication URI is invalid.");
        ValidateEscapes(input);
        if (!Uri.TryCreate(input, UriKind.Absolute, out Uri? uri) ||
            !uri.Scheme.Equals("otpauth", StringComparison.OrdinalIgnoreCase) ||
            uri.UserInfo.Length != 0 || uri.Port != -1 || uri.Fragment.Length != 0)
            throw new InvalidDataException("The OTP authentication URI is invalid.");

        OtpAuthKind kind = uri.Host.ToLowerInvariant() switch
        {
            "totp" => OtpAuthKind.TimeBased,
            "hotp" => OtpAuthKind.CounterBased,
            _ => throw new InvalidDataException("The OTP URI type is unsupported.")
        };

        string encodedLabel = uri.AbsolutePath;
        if (encodedLabel.Length < 2 || encodedLabel[0] != '/' || encodedLabel[1..].Contains('/'))
            throw new InvalidDataException("The OTP URI must contain one entry label.");
        string label = DecodeComponent(encodedLabel[1..]);
        if (label.Length == 0 || label.Any(char.IsControl))
            throw new InvalidDataException("The OTP URI entry label is invalid.");

        Dictionary<string, string> parameters = ParseParameters(uri.Query);
        foreach (string key in parameters.Keys)
            if (!AllowedParameters.Contains(key))
                throw new InvalidDataException("The OTP URI contains an unsupported parameter.");
        if ((kind == OtpAuthKind.TimeBased && parameters.ContainsKey("counter")) ||
            (kind == OtpAuthKind.CounterBased && parameters.ContainsKey("period")))
            throw new InvalidDataException("The OTP URI contains a parameter that does not apply to its type.");

        if (!parameters.TryGetValue("secret", out string? secret) || string.IsNullOrWhiteSpace(secret))
            throw new InvalidDataException("The OTP URI does not contain a secret.");
        if (secret.Length > 4096 || secret.Any(char.IsWhiteSpace))
            throw new InvalidDataException("The OTP URI secret is invalid.");

        string algorithm = ParseAlgorithm(parameters.GetValueOrDefault("algorithm"), kind);
        int digits = ParseDigits(parameters.GetValueOrDefault("digits"), kind);
        uint period = kind == OtpAuthKind.TimeBased
            ? ParsePeriod(parameters.GetValueOrDefault("period"))
            : 30;
        ulong counter = kind == OtpAuthKind.CounterBased
            ? ParseCounter(parameters.GetValueOrDefault("counter"))
            : 0;

        ValidateSecret(secret, kind, algorithm, digits, period, counter);
        return new OtpAuthSettings(kind, secret, digits, period, algorithm, counter);
    }

    private static Dictionary<string, string> ParseParameters(string query)
    {
        if (query.Length < 2 || query[0] != '?')
            throw new InvalidDataException("The OTP URI does not contain parameters.");

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in query[1..].Split('&', StringSplitOptions.None))
        {
            int separator = part.IndexOf('=');
            if (separator <= 0) throw new InvalidDataException("The OTP URI query is invalid.");
            string key = DecodeComponent(part[..separator]);
            string fieldValue = DecodeComponent(part[(separator + 1)..]);
            if (key.Length == 0 || key.Any(char.IsControl) || fieldValue.Any(char.IsControl) ||
                !result.TryAdd(key, fieldValue))
                throw new InvalidDataException("The OTP URI contains duplicate or invalid parameters.");
        }
        return result;
    }

    private static string DecodeComponent(string value)
    {
        try { return Uri.UnescapeDataString(value.Replace('+', ' ')); }
        catch (UriFormatException error) { throw new InvalidDataException("The OTP URI escaping is invalid.", error); }
    }

    private static void ValidateEscapes(string value)
    {
        for (int index = 0; index < value.Length; index++)
        {
            if (value[index] != '%') continue;
            if (index + 2 >= value.Length || !Uri.IsHexDigit(value[index + 1]) || !Uri.IsHexDigit(value[index + 2]))
                throw new InvalidDataException("The OTP URI contains invalid escaping.");
            index += 2;
        }
    }

    private static string ParseAlgorithm(string? value, OtpAuthKind kind)
    {
        string normalized = string.IsNullOrEmpty(value) ? "SHA1" : value.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant();
        return normalized switch
        {
            "SHA1" => "HMAC-SHA-1",
            "SHA256" when kind == OtpAuthKind.TimeBased => "HMAC-SHA-256",
            "SHA512" when kind == OtpAuthKind.TimeBased => "HMAC-SHA-512",
            _ => throw new InvalidDataException("The OTP URI algorithm is unsupported.")
        };
    }

    private static int ParseDigits(string? value, OtpAuthKind kind)
    {
        int digits = ParseOptionalInteger(value, 6, 1, 8, "digits");
        if (kind == OtpAuthKind.CounterBased && digits != 6)
            throw new InvalidDataException("HOTP currently supports six digits.");
        return digits;
    }

    private static uint ParsePeriod(string? value)
    {
        if (string.IsNullOrEmpty(value)) return 30;
        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint period) || period == 0)
            throw new InvalidDataException("The OTP URI period is invalid.");
        return period;
    }

    private static ulong ParseCounter(string? value)
    {
        if (string.IsNullOrEmpty(value)) return 0;
        if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong counter) || counter == ulong.MaxValue)
            throw new InvalidDataException("The OTP URI counter is invalid.");
        return counter;
    }

    private static int ParseOptionalInteger(string? value, int fallback, int minimum, int maximum, string name)
    {
        if (string.IsNullOrEmpty(value)) return fallback;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ||
            parsed < minimum || parsed > maximum)
            throw new InvalidDataException($"The OTP URI {name} is invalid.");
        return parsed;
    }

    private static void ValidateSecret(string secret, OtpAuthKind kind, string algorithm, int digits, uint period,
        ulong counter)
    {
        var entry = new PwEntry();
        entry.CustomFields.Add(new PwCustomField
        {
            Key = kind == OtpAuthKind.TimeBased ? "TimeOtp-Secret-Base32" : "HmacOtp-Secret-Base32",
            Value = secret,
            IsProtected = true
        });
        if (kind == OtpAuthKind.TimeBased)
        {
            entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Length", Value = digits.ToString(CultureInfo.InvariantCulture) });
            entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Period", Value = period.ToString(CultureInfo.InvariantCulture) });
            entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Algorithm", Value = algorithm });
        }
        else entry.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = counter.ToString(CultureInfo.InvariantCulture) });

        try
        {
            if (kind == OtpAuthKind.CounterBased)
            {
                HmacOtpService.ValidateConfiguration(entry);
            }
            else
            {
                byte[] secretBytes = TimeOtpService.ReadProtectedOtpSecret(entry, "TimeOtp");
                CryptographicOperations.ZeroMemory(secretBytes);
            }
        }
        finally { entry.ClearSecrets(); }
    }
}

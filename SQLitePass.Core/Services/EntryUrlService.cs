using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public readonly record struct EntryUrlResolution(Uri Uri, bool IsOverride);

/// <summary>Resolves an entry URL without invoking a shell or executing placeholders.</summary>
public static class EntryUrlService
{
    public const int MaximumTemplateLength = 4096;
    internal static bool RequiresSensitiveFields(string template) =>
        template.Contains("{PASSWORD}", StringComparison.OrdinalIgnoreCase) ||
        template.Contains("{NOTES}", StringComparison.OrdinalIgnoreCase) ||
        template.Contains("{S:", StringComparison.OrdinalIgnoreCase) || template.Contains('%');

    public static Uri Resolve(PwEntry entry) => Resolve(entry, null, null, null, null);

    internal static Uri Resolve(PwEntry entry, string? groupName, string? groupPath, string? groupNotes,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver)
    {
        ArgumentNullException.ThrowIfNull(entry);
        bool overridden = !string.IsNullOrWhiteSpace(entry.OverrideUrl);
        string value;
        if (overridden)
        {
            if (entry.OverrideUrl.Length > MaximumTemplateLength ||
                groupName == null && entry.OverrideUrl.Contains("{GROUP", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The URL override uses an unsupported template.");
            var now = DateTimeOffset.Now;
            value = AutoTypeService.ExpandUrlTemplate(entry.OverrideUrl, entry, now, groupName, groupPath,
                groupNotes, referenceResolver).Trim();
        }
        else
        {
            value = entry.Url.Trim();
            if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        }

        if (value.Length == 0 || value.Any(char.IsControl) || value.Contains('{') || value.Contains('}') ||
            !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0)
            throw new InvalidOperationException("Only absolute HTTP and HTTPS URLs without embedded credentials can be opened.");
        return uri;
    }
}

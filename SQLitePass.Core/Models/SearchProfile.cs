using SQLitePass.Core.Services;

namespace SQLitePass.Core.Models;

/// <summary>A bounded, local preference that restores an entry-search configuration.</summary>
public sealed class SearchProfile
{
    public const int MaximumNameLength = 64;
    public const int MaximumTagLength = 256;

    public string Name { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
    public EntrySearchOptions? AdvancedSearch { get; set; }
    public EntryExpiryFilter Expiry { get; set; } = EntryExpiryFilter.All;
    public string Tag { get; set; } = string.Empty;
    public EntrySortField SortBy { get; set; } = EntrySortField.Title;
    public bool Descending { get; set; }

    public override string ToString() => Name;

    public SearchProfile Copy() => new()
    {
        Name = Name,
        SearchText = SearchText,
        AdvancedSearch = AdvancedSearch,
        Expiry = Expiry,
        Tag = Tag,
        SortBy = SortBy,
        Descending = Descending
    };

    public static bool TryNormalize(SearchProfile? source, out SearchProfile normalized)
    {
        normalized = new SearchProfile();
        if (source == null) return false;
        string name = source.Name?.Trim() ?? string.Empty;
        string searchText = source.SearchText ?? string.Empty;
        string tag = source.Tag?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaximumNameLength || name.Any(char.IsControl) ||
            searchText.Length > 4096 || searchText.Any(char.IsControl) && source.AdvancedSearch?.Mode != EntrySearchMode.RegularExpression ||
            tag.Length > MaximumTagLength || tag.Any(char.IsControl) ||
            !Enum.IsDefined(source.Expiry) || !Enum.IsDefined(source.SortBy)) return false;

        try
        {
            if (source.AdvancedSearch == null) QuickEntrySearch.Validate(searchText);
            else EntrySearchValidation.Validate(searchText, source.AdvancedSearch);
        }
        catch (ArgumentException) { return false; }
        normalized = source.Copy();
        normalized.Name = name;
        normalized.SearchText = searchText;
        normalized.Tag = tag;
        return true;
    }
}

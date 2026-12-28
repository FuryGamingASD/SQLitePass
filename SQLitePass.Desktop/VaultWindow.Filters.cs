using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private sealed record BrowseOption<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    private bool _changingBrowseControls;
    private bool _liveSearch;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(280) };

    private void InitializeBrowseOptions()
    {
        RefreshSearchProfiles();
        ExpiryFilter.ItemsSource = new BrowseOption<EntryExpiryFilter>[]
        {
            new(EntryExpiryFilter.All, Text("ExpiryFilterAll")),
            new(EntryExpiryFilter.Expired, Text("ExpiryFilterExpired")),
            new(EntryExpiryFilter.NextThirtyDays, Text("ExpiryFilterSoon"))
        };
        SortField.ItemsSource = new BrowseOption<EntrySortField>[]
        {
            new(EntrySortField.Title, Text("ColTitle")),
            new(EntrySortField.UserName, Text("ColUserName")),
            new(EntrySortField.Password, Text("ColPassword")),
            new(EntrySortField.Url, Text("ColUrl")),
            new(EntrySortField.Notes, Text("ColNotes")),
            new(EntrySortField.UpdatedAt, Text("ColUpdatedAt"))
        };
        AutomationProperties.SetName(ExpiryFilter, Text("ExpiryFilterLabel"));
        AutomationProperties.SetName(TagFilter, Text("TagFilterLabel"));
        AutomationProperties.SetName(SearchProfiles, Text("SearchProfileLabel"));
        AutomationProperties.SetName(SortField, Text("SortByEntryColumn"));
        ToolTip.SetTip(SearchProfiles, Text("SearchProfileHint"));
        SaveSearchProfile.Content = Text("SearchProfileSave");
        DeleteSearchProfile.Content = Text("SearchProfileDelete");
        TagFilter.PlaceholderText = Text("TagFilterLabel");
        ToolTip.SetTip(TagFilter, Text("TagFilterHint"));
        SortDescending.Content = Text("SortEntriesDescending");
        ResetFilters.Content = Text("ResetEntryFilters");
        AdvancedSearch.Content = Text("AdvancedSearchTitle");
        ResetBrowseOptions();
        SearchBox.TextChanged += QueueLiveSearch;
        TagFilter.TextChanged += QueueLiveSearch;
        _searchTimer.Tick += RunLiveSearch;
        Closed += (_, _) => _searchTimer.Stop();
    }

    private void RefreshSearchProfiles(string? selectedName = null)
    {
        string? current = selectedName ?? (SearchProfiles.SelectedItem as SearchProfile)?.Name;
        _changingBrowseControls = true;
        try
        {
            SearchProfiles.ItemsSource = AppSettingsManager.GetSearchProfiles();
            SearchProfiles.SelectedItem = SearchProfiles.Items.OfType<SearchProfile>()
                .FirstOrDefault(profile => string.Equals(profile.Name, current, StringComparison.OrdinalIgnoreCase));
            if (SearchProfiles.SelectedItem == null) SearchProfiles.Text = current ?? string.Empty;
        }
        finally { _changingBrowseControls = false; }
    }

    private SearchProfile ReadSearchProfile(string name) => new()
    {
        Name = name,
        SearchText = _query.AdvancedSearch != null ? _query.SearchText : SearchBox.Text?.Trim() ?? string.Empty,
        AdvancedSearch = _query.AdvancedSearch,
        Expiry = (ExpiryFilter.SelectedItem as BrowseOption<EntryExpiryFilter>)?.Value ?? EntryExpiryFilter.All,
        Tag = TagFilter.Text?.Trim() ?? string.Empty,
        SortBy = (SortField.SelectedItem as BrowseOption<EntrySortField>)?.Value ?? EntrySortField.Title,
        Descending = SortDescending.IsChecked == true
    };

    private async void SearchProfile_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_changingBrowseControls || SearchProfiles.SelectedItem is not SearchProfile profile || _session == null) return;
        _changingBrowseControls = true;
        try
        {
            _query = _query with { SearchText = profile.SearchText, AdvancedSearch = profile.AdvancedSearch };
            SearchBox.Text = profile.AdvancedSearch == null ? profile.SearchText : Text("AdvancedSearchActive");
            SearchBox.IsReadOnly = profile.AdvancedSearch != null;
            TagFilter.Text = profile.Tag;
            ExpiryFilter.SelectedItem = ExpiryFilter.Items.OfType<BrowseOption<EntryExpiryFilter>>().Single(item => item.Value == profile.Expiry);
            SortField.SelectedItem = SortField.Items.OfType<BrowseOption<EntrySortField>>().Single(item => item.Value == profile.SortBy);
            SortDescending.IsChecked = profile.Descending;
        }
        finally { _changingBrowseControls = false; }
        await SearchAsync();
    }

    private void SaveSearchProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_session == null) return;
        string name = SearchProfiles.Text?.Trim() ?? string.Empty;
        try
        {
            AppSettingsManager.SaveSearchProfile(ReadSearchProfile(name));
            RefreshSearchProfiles(name); SearchProfiles.Text = name;
        }
        catch (ArgumentException) { StatusText.Text = Text("SearchProfileInvalid"); SearchProfiles.Focus(); }
    }

    private void DeleteSearchProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (_session == null) return;
        string name = SearchProfiles.Text?.Trim() ?? string.Empty;
        if (!AppSettingsManager.DeleteSearchProfile(name)) return;
        RefreshSearchProfiles(); SearchProfiles.Text = string.Empty;
    }

    private void QueueLiveSearch(object? sender, TextChangedEventArgs e)
    {
        if (_session == null || _changingBrowseControls || _closing || _systemLocked) return;
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async void RunLiveSearch(object? sender, EventArgs e)
    {
        _searchTimer.Stop();
        if (_session == null || _closing || _systemLocked) return;
        if (_operation != null) { _searchTimer.Start(); return; }
        _liveSearch = true;
        try { await SearchAsync(); }
        finally
        {
            _liveSearch = false;
            UpdateControls();
        }
    }

    private async void ColumnSort_Click(object? sender, RoutedEventArgs e)
    {
        if (_session == null || _operation != null || sender is not Button { Tag: string tag } ||
            !Enum.TryParse<EntrySortField>(tag, out var sort)) return;
        var option = SortField.Items.OfType<BrowseOption<EntrySortField>>().Single(item => item.Value == sort);
        _changingBrowseControls = true;
        try
        {
            bool same = Equals(SortField.SelectedItem, option);
            SortField.SelectedItem = option;
            SortDescending.IsChecked = same && SortDescending.IsChecked != true;
        }
        finally { _changingBrowseControls = false; }
        await SearchAsync();
    }

    private EntryPageQuery ReadBrowseOptions(EntryPageQuery query) => query with
    {
        SearchText = query.AdvancedSearch != null ? query.SearchText : SearchBox.Text?.Trim() ?? "",
        Tag = TagFilter.Text?.Trim() ?? "",
        Expiry = (ExpiryFilter.SelectedItem as BrowseOption<EntryExpiryFilter>)?.Value ?? EntryExpiryFilter.All,
        ExpiryReferenceDate = DateOnly.FromDateTime(DateTime.Today),
        SortBy = (SortField.SelectedItem as BrowseOption<EntrySortField>)?.Value ?? EntrySortField.Title,
        Descending = SortDescending.IsChecked == true
    };

    private async void AdvancedSearch_Click(object? sender, RoutedEventArgs e)
    {
        if (_session == null || _operation != null || _systemLocked || _closing) return;
        var dialog = new AdvancedSearchDialog(_query.AdvancedSearch != null ? _query.SearchText : SearchBox.Text ?? "",
            _query.AdvancedSearch ?? new(), key => Text(key));
        if (!await ShowOwnedAsync(dialog) || dialog.Result is not { } result || _session == null) return;
        _changingBrowseControls = true;
        try
        {
            _query = _query with { SearchText = result.Text, AdvancedSearch = result.Options,
                GroupId = result.Options.Scope == EntrySearchScope.CurrentGroup ? _query.GroupId ?? RootFolderId : _query.GroupId };
            SearchBox.Text = Text("AdvancedSearchActive"); SearchBox.IsReadOnly = true;
            ToolTip.SetTip(SearchBox, Text("AdvancedSearchActive"));
        }
        finally { _changingBrowseControls = false; }
        await SearchAsync();
    }

    private async Task RefreshEntryQueryAsync(VaultSession session, EntryPageQuery query, CancellationToken token,
        (Guid Id, long Revision)? reselectAfterWrite = null)
    {
        try { await LoadPageAsync(session, query, null, token, reselectAfterWrite); }
        catch (VaultPageChangedException) when (query.GroupId.HasValue)
        {
            query = query with { GroupId = null, OnlyRecycleBin = false };
            await LoadPageAsync(session, query, null, token);
            StatusText.Text = Text("EntryPageChanged");
        }
        _query = query;
    }

    private async void BrowseOption_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_changingBrowseControls && _session != null) await SearchAsync();
    }

    private async void BrowseSort_Click(object? sender, RoutedEventArgs e) => await SearchAsync();

    private async void ResetFilters_Click(object? sender, RoutedEventArgs e)
    {
        ClearSearchFilters();
        await SearchAsync();
    }

    private void ResetBrowseOptions()
    {
        ClearSearchFilters();
        SortField.SelectedIndex = 0;
        SortDescending.IsChecked = false;
    }

    private void ClearSearchFilters()
    {
        _changingBrowseControls = true;
        try
        {
            SearchBox.Clear();
            SearchBox.IsReadOnly = false;
            ToolTip.SetTip(SearchBox, null);
            _query = _query with { SearchText = "", AdvancedSearch = null };
            TagFilter.Clear();
            ExpiryFilter.SelectedIndex = 0;
            SearchProfiles.SelectedItem = null; SearchProfiles.Text = string.Empty;
        }
        finally { _changingBrowseControls = false; }
    }

    private void ClearAdvancedSearch()
    {
        if (_query.AdvancedSearch == null) return;
        _changingBrowseControls = true;
        try
        {
            _query = _query with { SearchText = "", AdvancedSearch = null };
            SearchBox.Clear(); SearchBox.IsReadOnly = false; ToolTip.SetTip(SearchBox, null);
        }
        finally { _changingBrowseControls = false; }
    }
}

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using SQLitePass.Core.Database;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

internal sealed class VaultMergeDialog : Window
{
    private sealed record Candidate(VaultWindow Window, VaultSession Session, string Label);
    private sealed record ChoiceOption(VaultMergeChoice Choice, string Label);

    private readonly VaultWindow _destinationWindow;
    private readonly Func<string, string> _text;
    private readonly ComboBox _baseChoice;
    private readonly ComboBox _sourceChoice;
    private readonly StackPanel _changeList;
    private readonly StackPanel _conflictList;
    private readonly TextBlock _summary;
    private readonly TextBlock _status;
    private readonly Button _compare;
    private readonly Button _apply;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<Guid, ComboBox> _resolutionControls = [];
    private VaultMergePlan? _plan;
    private int _selectionVersion;
    private bool _closed;
    private bool _applying;

    public VaultMergeDialog(VaultWindow destination, IReadOnlyList<VaultWindow> openWindows,
        Func<string, string> text)
    {
        _destinationWindow = destination;
        _text = text;
        var destinationSession = destination.CurrentSession ?? throw new InvalidOperationException("Il vault di destinazione è bloccato.");
        Candidate[] candidates = openWindows.Where(window => !ReferenceEquals(window, destination) &&
                window.CurrentSession?.Metadata.VaultId == destinationSession.Metadata.VaultId)
            .Select(window => new Candidate(window, window.CurrentSession!, DisplayPath(window.CurrentSession!.Storage.FilePath)))
            .ToArray();

        Title = text("VaultMergeTitle");
        Width = 820;
        Height = 720;
        MinWidth = 680;
        MinHeight = 560;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var title = new TextBlock { Text = text("VaultMergeTitle"), FontSize = 21, FontWeight = FontWeight.SemiBold };
        var introduction = new TextBlock
        {
            Text = text("VaultMergeIntro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("WorkspaceMuted")
        };

        _baseChoice = CreateCandidateCombo(candidates, text("VaultMergeBase"));
        _sourceChoice = CreateCandidateCombo(candidates, text("VaultMergeSource"));
        _baseChoice.SelectedItem = candidates.FirstOrDefault();
        _sourceChoice.SelectedItem = candidates.Skip(1).FirstOrDefault();
        _baseChoice.SelectionChanged += SelectionChanged;
        _sourceChoice.SelectionChanged += SelectionChanged;

        var roles = new Grid { ColumnDefinitions = new ColumnDefinitions("135,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), RowSpacing = 8 };
        roles.Children.Add(new TextBlock { Text = text("VaultMergeBase"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetRow(_baseChoice, 0); Grid.SetColumn(_baseChoice, 1); roles.Children.Add(_baseChoice);
        var sourceLabel = new TextBlock { Text = text("VaultMergeSource"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(sourceLabel, 1); roles.Children.Add(sourceLabel);
        Grid.SetRow(_sourceChoice, 1); Grid.SetColumn(_sourceChoice, 1); roles.Children.Add(_sourceChoice);
        var destinationLabel = new TextBlock { Text = text("VaultMergeDestination"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(destinationLabel, 2); roles.Children.Add(destinationLabel);
        var destinationValue = new TextBlock
        {
            Text = DisplayPath(destinationSession.Storage.FilePath),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(destinationValue, 2); Grid.SetColumn(destinationValue, 1); roles.Children.Add(destinationValue);

        _compare = new Button { Name = "MergeCompare", Content = text("VaultMergeCompare"), MinWidth = 130,
            HorizontalAlignment = HorizontalAlignment.Left };
        _compare.Click += CompareClicked;
        _summary = new TextBlock { Name = "MergeSummary", TextWrapping = TextWrapping.Wrap, IsVisible = false };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("WorkspaceLink") };
        _changeList = new StackPanel { Spacing = 3 };
        _conflictList = new StackPanel { Spacing = 8 };
        var review = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,*"), RowSpacing = 8 };
        review.Children.Add(_summary);
        var changesHeading = new TextBlock { Text = text("VaultMergeChangesHeader"), FontWeight = FontWeight.SemiBold };
        Grid.SetRow(changesHeading, 1); review.Children.Add(changesHeading);
        var changesScroll = new ScrollViewer { Content = _changeList, MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(changesScroll, 2); review.Children.Add(changesScroll);
        var conflictSection = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        conflictSection.Children.Add(new TextBlock { Text = text("VaultMergeConflictsHeader"), FontWeight = FontWeight.SemiBold });
        var conflictScroll = new ScrollViewer { Content = _conflictList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(conflictScroll, 1); conflictSection.Children.Add(conflictScroll);
        Grid.SetRow(conflictSection, 3); review.Children.Add(conflictSection);

        _apply = new Button { Name = "MergeApply", Content = text("VaultMergeApply"), MinWidth = 140, IsEnabled = false };
        var close = new Button { Content = text("VaultMergeClose"), MinWidth = 100, IsCancel = true };
        _apply.Click += ApplyClicked;
        close.Click += (_, _) => Close(false);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
            Children = { _apply, close } };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 12,
            Children = { title, introduction, roles, _compare, _status, review, actions } };
        Content = body;
        Closed += (_, _) =>
        {
            _closed = true;
            _lifetime.Cancel();
            _plan?.Dispose();
            _plan = null;
        };
        Closing += (_, args) => { if (_applying) args.Cancel = true; };

        if (candidates.Length < 2)
        {
            _compare.IsEnabled = false;
            _status.Text = text("VaultMergeNeedThreeOpen");
        }
    }

    private static ComboBox CreateCandidateCombo(IReadOnlyList<Candidate> candidates, string automationName)
    {
        var combo = new ComboBox
        {
            ItemsSource = candidates,
            ItemTemplate = new FuncDataTemplate<Candidate>((candidate, _) =>
                new TextBlock { Text = candidate?.Label ?? string.Empty, TextTrimming = TextTrimming.CharacterEllipsis }, false),
            MinHeight = 36,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(combo, automationName);
        return combo;
    }

    private void SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _selectionVersion++;
        _plan?.Dispose();
        _plan = null;
        _summary.IsVisible = false;
        _changeList.Children.Clear();
        _conflictList.Children.Clear();
        _resolutionControls.Clear();
        _apply.IsEnabled = false;
        _status.Text = string.Empty;
    }

    private async void CompareClicked(object? sender, RoutedEventArgs e)
    {
        if (_baseChoice.SelectedItem is not Candidate baseline || _sourceChoice.SelectedItem is not Candidate source ||
            ReferenceEquals(baseline.Window, source.Window))
        {
            _status.Text = _text("VaultMergeChooseDifferent");
            return;
        }
        if (_destinationWindow.CurrentSession is not { } destination)
        {
            _status.Text = _text("VaultMergeNeedThreeOpen");
            return;
        }
        _plan?.Dispose();
        _plan = null;
        int selectionVersion = _selectionVersion;
        _compare.IsEnabled = false;
        _status.Text = string.Empty;
        VaultMergePlan? compared = null;
        try
        {
            compared = await VaultMergeService.CompareAsync(baseline.Session, source.Session, destination, _lifetime.Token);
            if (_closed || selectionVersion != _selectionVersion) return;
            _plan = compared;
            compared = null;
            RenderPlan(_plan);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            AppLogger.LogError("Could not compare vault copies", error);
            if (!_closed) _status.Text = _text("VaultMergeFailed");
        }
        finally
        {
            compared?.Dispose();
            if (!_closed) _compare.IsEnabled = true;
        }
    }

    private void RenderPlan(VaultMergePlan plan)
    {
        _changeList.Children.Clear();
        _conflictList.Children.Clear();
        _resolutionControls.Clear();
        _summary.Text = string.Concat(_text("VaultMergeChangesCount"), " ", plan.Changes.Count,
            "  ·  ", _text("VaultMergeConflictsCount"), " ", plan.Conflicts.Count,
            "  ·  ", _text("VaultMergeAbsencesCount"), " ", plan.IgnoredAbsences);
        _summary.IsVisible = true;
        if (plan.IgnoredAbsences > 0)
            _changeList.Children.Add(new TextBlock { Text = _text("VaultMergeAbsenceNote"), TextWrapping = TextWrapping.Wrap, Foreground = Brush("WorkspaceMuted") });
        foreach (VaultMergeChange change in plan.Changes.Take(250))
        {
            string kind = EntityText(change.EntityKind);
            _changeList.Children.Add(new TextBlock
            {
                Text = $"{kind} · {ShortId(change.EntityId)} · {_text("VaultMergeSourceChange")}",
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        if (plan.Changes.Count > 250)
            _changeList.Children.Add(new TextBlock { Text = _text("VaultMergeMoreChanges"), Foreground = Brush("WorkspaceMuted") });
        if (plan.Changes.Count == 0)
            _changeList.Children.Add(new TextBlock { Text = _text("VaultMergeNoChanges"), Foreground = Brush("WorkspaceMuted") });

        foreach (VaultMergeConflict conflict in plan.Conflicts)
        {
            var identifier = new TextBlock
            {
                Text = $"{EntityText(conflict.EntityKind)} · {ShortId(conflict.EntityId)} · {ConflictText(conflict.Kind)}",
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            var consequence = new TextBlock
            {
                Text = conflict.Kind switch
                {
                    VaultMergeConflictKind.AmbiguousKeePassUuid => _text("VaultMergeAmbiguousHelp"),
                    VaultMergeConflictKind.GroupCycle or VaultMergeConflictKind.InvalidHierarchy => _text("VaultMergeHierarchyHelp"),
                    VaultMergeConflictKind.MissingFromDestination => _text("VaultMergeMissingHelp"),
                    _ => _text("VaultMergeConflictHelp")
                },
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("WorkspaceMuted")
            };
            ChoiceOption[] options = conflict.AvailableChoices.Select(choice => new ChoiceOption(choice, ChoiceText(choice))).ToArray();
            var combo = new ComboBox
            {
                ItemsSource = options,
                ItemTemplate = new FuncDataTemplate<ChoiceOption>((option, _) => new TextBlock { Text = option?.Label ?? string.Empty }, false),
                MinHeight = 34,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(combo,
                $"{_text("VaultMergeDecision")} {EntityText(conflict.EntityKind)} {ShortId(conflict.EntityId)}");
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is ChoiceOption option && ReferenceEquals(_plan, plan))
                    plan.Resolve(conflict.Id, option.Choice);
                UpdateApplyState();
            };
            _resolutionControls.Add(conflict.Id, combo);
            var panel = new StackPanel { Spacing = 5, Children = { identifier, consequence, combo } };
            _conflictList.Children.Add(new Border
            {
                Padding = new Thickness(10),
                BorderThickness = new Thickness(1),
                BorderBrush = Brush("WorkspaceBorder"),
                CornerRadius = new CornerRadius(7),
                Child = panel
            });
        }
        if (plan.Conflicts.Count == 0)
            _conflictList.Children.Add(new TextBlock { Text = _text("VaultMergeNoConflicts"), Foreground = Brush("WorkspaceMuted") });
        UpdateApplyState();
    }

    private void UpdateApplyState() => _apply.IsEnabled = _plan is { PendingConflictCount: 0 } plan &&
        (plan.Changes.Count > 0 || plan.Conflicts.Count > 0);

    private async void ApplyClicked(object? sender, RoutedEventArgs e)
    {
        if (_plan is not { PendingConflictCount: 0 } plan) return;
        if (!await ConfirmApplyAsync()) return;
        _applying = true;
        _apply.IsEnabled = _compare.IsEnabled = false;
        try
        {
            await plan.ApplyAsync();
            _applying = false;
            Close(true);
        }
        catch (Exception error)
        {
            AppLogger.LogError("Could not apply vault merge", error);
            _status.Text = _text("VaultMergeApplyFailed");
        }
        finally
        {
            _applying = false;
            _compare.IsEnabled = true;
            if (IsVisible) UpdateApplyState();
        }
    }

    private async Task<bool> ConfirmApplyAsync()
    {
        var message = new TextBlock { Text = _text("VaultMergeConfirmText"), TextWrapping = TextWrapping.Wrap };
        var accept = new Button { Name = "MergeConfirm", Content = _text("Ok"), IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = _text("Cancel"), IsCancel = true, MinWidth = 90 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { accept, cancel } };
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 14, Children = { message, buttons } };
        var confirmation = new Window
        {
            Title = _text("VaultMergeConfirmTitle"), Width = 480, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel
        };
        accept.Click += (_, _) => confirmation.Close(true);
        cancel.Click += (_, _) => confirmation.Close(false);
        return await confirmation.ShowDialog<bool>(this);
    }

    private string EntityText(VaultMergeEntityKind kind) => _text(kind switch
    {
        VaultMergeEntityKind.Group => "VaultMergeGroup",
        VaultMergeEntityKind.Entry => "VaultMergeEntry",
        VaultMergeEntityKind.CustomIcon => "VaultMergeCustomIcon",
        _ => "VaultMergeKeePassTombstone"
    });

    private string ConflictText(VaultMergeConflictKind kind) => _text(kind switch
    {
        VaultMergeConflictKind.ConcurrentChange => "VaultMergeConcurrentTitle",
        VaultMergeConflictKind.EditVersusRecycle => "VaultMergeRecycleTitle",
        VaultMergeConflictKind.AmbiguousKeePassUuid => "VaultMergeAmbiguousTitle",
        VaultMergeConflictKind.MissingFromDestination => "VaultMergeMissingTitle",
        VaultMergeConflictKind.CustomIconCollision => "VaultMergeIconTitle",
        VaultMergeConflictKind.KeePassDeletedObjectCollision => "VaultMergeTombstoneTitle",
        VaultMergeConflictKind.GroupCycle => "VaultMergeCycleTitle",
        _ => "VaultMergeHierarchyTitle"
    });

    private string ChoiceText(VaultMergeChoice choice) => _text(choice switch
    {
        VaultMergeChoice.KeepDestination => "VaultMergeKeepDestination",
        VaultMergeChoice.UseSource => "VaultMergeUseSource",
        _ => "VaultMergeUseBase"
    });

    private static string ShortId(Guid id) => id.ToString("N")[..8];
    private static IBrush Brush(string key) => Application.Current?.Resources.TryGetResource(key, null, out object? value) == true && value is IBrush brush
        ? brush : Brushes.Gray;

    private static string DisplayPath(string path) => $"{Path.GetFileName(path)}  ·  {Path.GetDirectoryName(path)}";
}

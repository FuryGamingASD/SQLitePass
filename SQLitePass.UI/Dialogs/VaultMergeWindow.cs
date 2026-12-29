using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SQLitePass.Core.Database;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class VaultMergeWindow : Window
{
    private sealed record Candidate(MainWindow Window, string Label);
    private sealed record ChoiceOption(VaultMergeChoice Choice, string Label);

    private readonly MainWindow _destination;
    private readonly Func<string, string> _text;
    private readonly ComboBox _baseChoice;
    private readonly ComboBox _sourceChoice;
    private readonly StackPanel _changes;
    private readonly StackPanel _conflicts;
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

    public VaultMergeWindow(MainWindow destination, IReadOnlyList<MainWindow> windows,
        Func<string, string> text)
    {
        _destination = destination;
        _text = text;
        Candidate[] candidates = windows.Where(window => !ReferenceEquals(window, destination) &&
                window.MergeVaultId == destination.MergeVaultId)
            .Select(window => new Candidate(window, DisplayPath(window.MergePath))).ToArray();

        Title = text("VaultMergeTitle");
        Width = 820;
        Height = 720;
        MinWidth = 680;
        MinHeight = 560;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _baseChoice = CreateCandidateCombo(candidates, text("VaultMergeBase"));
        _sourceChoice = CreateCandidateCombo(candidates, text("VaultMergeSource"));
        _baseChoice.SelectedItem = candidates.FirstOrDefault();
        _sourceChoice.SelectedItem = candidates.Skip(1).FirstOrDefault();
        _baseChoice.SelectionChanged += SelectionChanged;
        _sourceChoice.SelectionChanged += SelectionChanged;

        var root = new StackPanel { Margin = new Thickness(18), Orientation = Orientation.Vertical };
        root.Children.Add(new TextBlock
        {
            Text = text("VaultMergeTitle"), FontSize = 21, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        });
        root.Children.Add(new TextBlock
        {
            Text = text("VaultMergeIntro"), TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("TextSecondary"), Margin = new Thickness(0, 0, 0, 12)
        });
        root.Children.Add(RoleRow(text("VaultMergeBase"), _baseChoice));
        root.Children.Add(RoleRow(text("VaultMergeSource"), _sourceChoice));
        root.Children.Add(RoleRow(text("VaultMergeDestination"), new TextBlock
        {
            Text = DisplayPath(destination.MergePath), TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        }));

        _compare = new Button { Name = "MergeCompare", Content = text("VaultMergeCompare"), MinWidth = 130, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 9, 0, 6), Padding = new Thickness(12, 6, 12, 6) };
        _compare.Click += CompareClicked;
        _summary = new TextBlock { Name = "MergeSummary", TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 8) };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("Accent"), Margin = new Thickness(0, 4, 0, 6) };
        _changes = new StackPanel { Orientation = Orientation.Vertical };
        _conflicts = new StackPanel { Orientation = Orientation.Vertical };
        root.Children.Add(_compare);
        root.Children.Add(_status);
        root.Children.Add(_summary);
        root.Children.Add(new TextBlock { Text = text("VaultMergeChangesHeader"), FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 4, 0, 3) });
        var changesScroll = new ScrollViewer { Content = _changes, MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(changesScroll);
        root.Children.Add(new TextBlock { Text = text("VaultMergeConflictsHeader"), FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 3) });
        root.Children.Add(new ScrollViewer { Content = _conflicts, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var close = new Button { Content = text("VaultMergeClose"), MinWidth = 100, Padding = new Thickness(12, 6, 12, 6), IsCancel = true };
        _apply = new Button { Name = "MergeApply", Content = text("VaultMergeApply"), MinWidth = 140,
            Padding = new Thickness(12, 6, 12, 6), IsEnabled = false };
        _apply.Click += ApplyClicked;
        close.Click += (_, _) => DialogResult = false;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(_apply);
        actions.Children.Add(close);
        root.Children.Add(actions);
        Content = root;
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
            DisplayMemberPath = nameof(Candidate.Label),
            MinHeight = 34,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(combo, automationName);
        return combo;
    }

    private static Grid RoleRow(string label, FrameworkElement control)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(caption, 0);
        Grid.SetColumn(control, 1);
        row.Children.Add(caption);
        row.Children.Add(control);
        return row;
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectionVersion++;
        _plan?.Dispose();
        _plan = null;
        _summary.Visibility = Visibility.Collapsed;
        _changes.Children.Clear();
        _conflicts.Children.Clear();
        _resolutionControls.Clear();
        _apply.IsEnabled = false;
        _status.Text = string.Empty;
    }

    private async void CompareClicked(object sender, RoutedEventArgs e)
    {
        if (_baseChoice.SelectedItem is not Candidate baseline || _sourceChoice.SelectedItem is not Candidate source ||
            ReferenceEquals(baseline.Window, source.Window))
        {
            _status.Text = _text("VaultMergeChooseDifferent");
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
            compared = await VaultMergeService.CompareAsync(baseline.Window.MergeStorage, baseline.Window.MergeCrypto,
                source.Window.MergeStorage, source.Window.MergeCrypto, _destination.MergeStorage, _destination.MergeCrypto,
                _lifetime.Token);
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
        _changes.Children.Clear();
        _conflicts.Children.Clear();
        _resolutionControls.Clear();
        _summary.Text = $"{_text("VaultMergeChangesCount")} {plan.Changes.Count}  ·  " +
            $"{_text("VaultMergeConflictsCount")} {plan.Conflicts.Count}  ·  " +
            $"{_text("VaultMergeAbsencesCount")} {plan.IgnoredAbsences}";
        _summary.Visibility = Visibility.Visible;
        if (plan.IgnoredAbsences > 0)
            _changes.Children.Add(new TextBlock { Text = _text("VaultMergeAbsenceNote"), TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("TextSecondary"), Margin = new Thickness(2, 2, 2, 5) });
        foreach (VaultMergeChange change in plan.Changes.Take(250))
            _changes.Children.Add(new TextBlock
            {
                Text = $"{EntityText(change.EntityKind)} · {ShortId(change.EntityId)} · {_text("VaultMergeSourceChange")}",
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 1, 2, 1)
            });
        if (plan.Changes.Count > 250)
            _changes.Children.Add(new TextBlock { Text = _text("VaultMergeMoreChanges"), Foreground = Brush("TextSecondary") });
        if (plan.Changes.Count == 0)
            _changes.Children.Add(new TextBlock { Text = _text("VaultMergeNoChanges"), Foreground = Brush("TextSecondary") });

        foreach (VaultMergeConflict conflict in plan.Conflicts)
        {
            var identifier = new TextBlock
            {
                Text = $"{EntityText(conflict.EntityKind)} · {ShortId(conflict.EntityId)} · {ConflictText(conflict.Kind)}",
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            string helpKey = conflict.Kind switch
            {
                VaultMergeConflictKind.AmbiguousKeePassUuid => "VaultMergeAmbiguousHelp",
                VaultMergeConflictKind.GroupCycle or VaultMergeConflictKind.InvalidHierarchy => "VaultMergeHierarchyHelp",
                VaultMergeConflictKind.MissingFromDestination => "VaultMergeMissingHelp",
                _ => "VaultMergeConflictHelp"
            };
            var help = new TextBlock { Text = _text(helpKey), TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("TextSecondary"), Margin = new Thickness(0, 0, 0, 5) };
            ChoiceOption[] options = conflict.AvailableChoices.Select(choice => new ChoiceOption(choice, ChoiceText(choice))).ToArray();
            var combo = new ComboBox { ItemsSource = options, DisplayMemberPath = nameof(ChoiceOption.Label), MinHeight = 32 };
            AutomationProperties.SetName(combo,
                $"{_text("VaultMergeDecision")} {EntityText(conflict.EntityKind)} {ShortId(conflict.EntityId)}");
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is ChoiceOption option && ReferenceEquals(_plan, plan))
                    plan.Resolve(conflict.Id, option.Choice);
                UpdateApplyState();
            };
            _resolutionControls.Add(conflict.Id, combo);
            var panel = new StackPanel { Orientation = Orientation.Vertical };
            panel.Children.Add(identifier); panel.Children.Add(help); panel.Children.Add(combo);
            _conflicts.Children.Add(new Border
            {
                Padding = new Thickness(10), Margin = new Thickness(0, 3, 0, 3),
                BorderThickness = new Thickness(1), BorderBrush = Brush("BorderSubtle"),
                CornerRadius = new CornerRadius(7), Child = panel
            });
        }
        if (plan.Conflicts.Count == 0)
            _conflicts.Children.Add(new TextBlock { Text = _text("VaultMergeNoConflicts"), Foreground = Brush("TextSecondary") });
        UpdateApplyState();
    }

    private void UpdateApplyState() => _apply.IsEnabled = _plan is { PendingConflictCount: 0 } plan &&
        (plan.Changes.Count > 0 || plan.Conflicts.Count > 0);

    private async void ApplyClicked(object sender, RoutedEventArgs e)
    {
        if (_plan is not { PendingConflictCount: 0 } plan) return;
        if (MessageBox.Show(this, _text("VaultMergeConfirmText"), _text("VaultMergeConfirmTitle"),
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return;
        _applying = true;
        _apply.IsEnabled = _compare.IsEnabled = false;
        try
        {
            await plan.ApplyAsync();
            _applying = false;
            DialogResult = true;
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
    private static string DisplayPath(string path) => $"{System.IO.Path.GetFileName(path)}  ·  {System.IO.Path.GetDirectoryName(path)}";
    private static Brush Brush(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
}

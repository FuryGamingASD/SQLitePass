using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class TriggerRulesVerification
{
    internal static async Task<object> VerifyAsync(string temporaryDirectory)
    {
        string settingsDirectory = Path.Combine(temporaryDirectory, "trigger-rules-settings");
        var store = new AppSettingsStore(settingsDirectory);
        var service = new VaultTriggerAutomationService(store);
        Guid scopeId = Guid.NewGuid();
        Guid vaultId = Guid.NewGuid();
        int deleteConfirmations = 0;
        var window = new VaultTriggerRulesWindow(service, scopeId, vaultId, key => key,
            _ => Task.FromResult(6), () => { deleteConfirmations++; return true; });
        try
        {
            window.Show();
            TextBox threshold = Find<TextBox>(window, "TriggerThreshold");
            ListBox rules = Find<ListBox>(window, "TriggerRulesList");
            ListBox audit = Find<ListBox>(window, "TriggerAuditList");
            TextBlock status = Find<TextBlock>(window, "TriggerRulesStatus");

            Require(AutomationProperties.GetName(window) == "TriggerRulesTitle" &&
                AutomationProperties.GetName(threshold) == "TriggerRulesThreshold" &&
                AutomationProperties.GetName(rules) == "TriggerRulesTitle" &&
                AutomationProperties.GetName(audit) == "TriggerRulesAuditHeader",
                "The WPF trigger manager is missing accessible names.");

            threshold.Text = "invalid";
            Click(window, "TriggerRulesCreate");
            Require(status.Text == "TriggerRulesInvalidThreshold" && service.GetRules(scopeId, vaultId).Count == 0,
                "The WPF trigger manager accepted an invalid threshold.");

            threshold.Text = "2";
            Click(window, "TriggerRulesCreate");
            Require(rules.Items.Count == 1, "The WPF trigger manager did not create a rule.");
            VaultTriggerRule rule = service.GetRules(scopeId, vaultId).Single();
            Require(!rule.Enabled, "A WPF-created trigger rule was enabled by default.");

            rules.SelectedIndex = 0;
            threshold.Text = "5";
            Click(window, "TriggerRulesUpdate");
            Require(new VaultTriggerAutomationService(new AppSettingsStore(settingsDirectory))
                .GetRules(scopeId, vaultId).Single().MinimumActiveEntries == 5,
                "The WPF trigger manager did not persist its update.");

            Click(window, "TriggerRulesToggle");
            Require(new VaultTriggerAutomationService(new AppSettingsStore(settingsDirectory))
                .GetRules(scopeId, vaultId).Single().Enabled,
                "The WPF trigger manager did not persist activation.");
            Click(window, "TriggerRulesPreview");
            Require(status.Text == "TriggerRulesPreviewTrue", "The WPF trigger preview did not report its authenticated count result.");

            VaultTriggerDispatchResult dispatch = await service.DispatchVaultOpenedAsync(scopeId, vaultId,
                Guid.NewGuid(), _ => Task.FromResult(6), () => true, () => { });
            Require(dispatch.Status == VaultTriggerDispatchStatus.Completed && dispatch.ActionsDispatched == 1,
                "The synthetic WPF trigger did not dispatch its generic action.");
            Click(window, "TriggerRulesRefreshAudit");
            Require(audit.Items.Count == 1, "The WPF trigger manager did not display the redacted audit record.");

            Click(window, "TriggerRulesDelete");
            var reopened = new VaultTriggerAutomationService(new AppSettingsStore(settingsDirectory));
            Require(deleteConfirmations == 1 && reopened.GetRules(scopeId, vaultId).Count == 0,
                "The WPF trigger manager did not confirm and persist deletion.");
            Require(reopened.GetRecentAudit(scopeId, vaultId).Count == 1,
                "Deleting a WPF trigger rule removed its audit record.");

            return new
            {
                accessibleNames = true,
                invalidThresholdRejected = true,
                createUpdateTogglePreviewDelete = true,
                persistedAfterReopen = true,
                auditRetainedAfterDelete = true,
                auditCount = audit.Items.Count
            };
        }
        finally { window.Close(); }
    }

    private static void Click(Window window, string name) => Find<Button>(window, name).RaiseEvent(
        new RoutedEventArgs(Button.ClickEvent));

    private static T Find<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        if (root is T element && element.Name == name) return element;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependencyObject)
            {
                try { return Find<T>(dependencyObject, name); }
                catch (InvalidDataException) { }
            }
        throw new InvalidDataException($"The WPF trigger manager is missing {name}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

[Collection("Avalonia headless")]
public sealed class AvaloniaTriggerRulesWindowTests
{
    private sealed class HeadlessStartup
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    [Fact]
    public async Task TriggerRuleManagerExposesAccessibleControlsAndPersistsExplicitChanges()
    {
        using var fixture = new SettingsFixture();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            Guid scope = Guid.NewGuid();
            Guid vault = Guid.NewGuid();
            var service = new VaultTriggerAutomationService(new AppSettingsStore(fixture.Folder));
            var window = new VaultTriggerRulesWindow(service, scope, vault, key => key, _ => Task.FromResult(8));
            window.Show();
            Assert.Equal("TriggerRulesTitle", AutomationProperties.GetName(window));
            Assert.Equal("TriggerRulesThreshold", AutomationProperties.GetName(window.FindControl<TextBox>("TriggerThreshold")!));
            Assert.Equal("TriggerRulesTitle", AutomationProperties.GetName(window.FindControl<ListBox>("TriggerRulesList")!));
            Assert.Equal("TriggerRulesAuditHeader", AutomationProperties.GetName(window.FindControl<ListBox>("TriggerAuditList")!));

            var threshold = window.FindControl<TextBox>("TriggerThreshold")!;
            var rules = window.FindControl<ListBox>("TriggerRulesList")!;
            threshold.Text = "2";
            window.FindControl<Button>("TriggerRulesCreate")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, rules.ItemCount);
            Assert.False(service.GetRules(scope, vault).Single().Enabled);
            rules.SelectedIndex = 0;
            threshold.Text = "5";
            window.FindControl<Button>("TriggerRulesUpdate")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(5, service.GetRules(scope, vault).Single().MinimumActiveEntries);
            window.FindControl<Button>("TriggerRulesToggle")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(service.GetRules(scope, vault).Single().Enabled);
            Assert.Empty(service.GetRecentAudit(scope, vault));
            window.Close();
            await Task.CompletedTask;
        }, timeout.Token);
    }

    private sealed class SettingsFixture : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "SQLitePass-trigger-ui-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            string resolved = Path.GetFullPath(Folder);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-trigger-ui-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }
}

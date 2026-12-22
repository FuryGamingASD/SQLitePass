using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void CustomIconMaintenance_Click(object? sender, RoutedEventArgs e) =>
        await RunOperationAsync(async token =>
        {
            if (_session is not { Storage.IsReadOnly: false } session) return;
            CustomIconMaintenanceReport report = await session.Storage.InspectCustomIconMaintenanceAsync(token);
            if (!ReferenceEquals(_session, session)) return;
            if (report.Unreferenced.Count == 0)
            {
                StatusText.Text = Text("CustomIconMaintenanceNoUnused");
                return;
            }

            var dialog = new CustomIconMaintenanceWindow(report, Text);
            if (!await ShowOwnedAsync(dialog) || !ReferenceEquals(_session, session)) return;
            int count = dialog.Action == CustomIconMaintenanceAction.RemoveSelected
                ? dialog.SelectedUuids.Count
                : report.Unreferenced.Count;
            if (!await ConfirmAsync(Text("CustomIconMaintenanceTitle"), Text("CustomIconMaintenanceConfirm", count),
                    acceptLabel: Text("CustomIconMaintenanceConfirmButton"))) return;

            CustomIconMaintenanceResult result = dialog.Action == CustomIconMaintenanceAction.RemoveSelected
                ? await session.Storage.RemoveUnusedCustomIconsAsync(dialog.SelectedUuids, cancellationToken: token)
                : await session.Storage.PruneUnusedCustomIconsAsync(DateTime.UtcNow.AddDays(-dialog.DaysValue), token);
            if (!ReferenceEquals(_session, session)) return;
            await RefreshEntryQueryAsync(session, _query, token);
            if (ReferenceEquals(_session, session))
                StatusText.Text = Text("CustomIconMaintenanceCompleted", result.Removed.Count,
                    result.SkippedReferenced.Count, result.SkippedAgeGuard.Count);
        }, canCancel: true);
}

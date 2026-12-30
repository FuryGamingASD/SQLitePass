using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void HistoryMaintenance_Click(object? sender, RoutedEventArgs e) =>
        await RunOperationAsync(async token =>
        {
            if (_session is not { Storage.IsReadOnly: false } session) return;
            var dialog = new HistoryMaintenanceWindow(Text, session.Metadata.KeePassMaintenanceHistoryDays ?? 365);
            if (!await ShowOwnedAsync(dialog)) return;
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;

            var progress = new Progress<HistoryMaintenanceProgress>(value =>
            {
                if (ReferenceEquals(_session, session) && !token.IsCancellationRequested)
                    StatusText.Text = Text("HistoryMaintenanceProgress", value.CompletedEntries, value.TotalEntries);
            });
            HistoryMaintenanceResult result = await session.Storage.DeleteHistoryOlderThanDaysAsync(
                dialog.DaysValue, session.Crypto, token, progress);
            if (!ReferenceEquals(_session, session)) return;
            await RefreshEntryQueryAsync(session, _query, token);
            if (ReferenceEquals(_session, session))
                StatusText.Text = Text("HistoryMaintenanceCompleted", result.RevisionsRemoved,
                    result.EntriesChanged, result.DaysRetained);
        }, canCancel: true);
}

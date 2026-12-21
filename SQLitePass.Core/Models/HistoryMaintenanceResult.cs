namespace SQLitePass.Core.Models;

public sealed record HistoryMaintenanceProgress(int CompletedEntries, int TotalEntries);

public sealed record HistoryMaintenanceResult(
    int DaysRetained,
    DateTime CutoffUtc,
    int EntriesScanned,
    int EntriesChanged,
    int RevisionsRemoved);

using System.Security.Cryptography;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>A temporary, snapshot-bound entry returned while resolving a KeePass field reference.</summary>
public sealed class AutoTypeReferenceTarget(PwEntry entry, string groupName, string groupPath, string groupNotes) : IDisposable
{
    private bool _disposed;

    public PwEntry Entry { get; } = entry ?? throw new ArgumentNullException(nameof(entry));
    public string GroupName { get; private set; } = groupName ?? string.Empty;
    public string GroupPath { get; private set; } = groupPath ?? string.Empty;
    public string GroupNotes { get; private set; } = groupNotes ?? string.Empty;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Entry.ClearSecrets();
        GroupName = GroupPath = GroupNotes = string.Empty;
    }
}

/// <summary>A compiled Auto-Type run prepared from one authenticated vault snapshot.</summary>
public sealed class AutoTypeExecutionPlan : IDisposable
{
    private bool _disposed;
    private readonly List<AutoTypeStep> _steps;

    internal AutoTypeExecutionPlan(PwEntry entry, List<AutoTypeStep> steps)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _steps = steps ?? throw new ArgumentNullException(nameof(steps));
    }

    public PwEntry Entry { get; }
    public bool RequiresHmacOtp => _steps.Any(step => step.GenerateHmacOtpOnExecution);
    internal List<AutoTypeStep> Steps
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _steps;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var step in _steps) step.ClearSensitiveText();
        _steps.Clear();
        Entry.ClearSecrets();
    }
}

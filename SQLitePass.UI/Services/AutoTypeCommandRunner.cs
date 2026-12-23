using System.Diagnostics;
using System.IO;
using System.Text;
using SQLitePass.Core.Services;

namespace SQLitePass.UI.Services;

/// <summary>Runs only allowlisted executables directly; it never invokes a shell.</summary>
public static class AutoTypeCommandRunner
{
    private static readonly TimeSpan MaximumWait = TimeSpan.FromSeconds(30);

    public static async Task<string?> RunAsync(AutoTypeCommandRequest request, IReadOnlyList<string> allowlist,
        Func<AutoTypeCommandRequest, CancellationToken, Task<bool>> confirm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(allowlist);
        ArgumentNullException.ThrowIfNull(confirm);
        cancellationToken.ThrowIfCancellationRequested();
        if (!AutoTypeCommandPolicy.IsAllowed(request.ExecutablePath, allowlist))
            throw new AutoTypeCommandException("CMD: eseguibile non presente nella allowlist locale.");
        if (!File.Exists(request.ExecutablePath))
            throw new AutoTypeCommandException("CMD: eseguibile non trovato.");
        if (!await confirm(request, cancellationToken).ConfigureAwait(true))
            throw new AutoTypeCommandException("CMD: esecuzione non confermata.");

        var start = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            Arguments = request.Arguments,
            UseShellExecute = false,
            CreateNoWindow = request.WindowStyle == AutoTypeCommandWindowStyle.Hidden,
            WindowStyle = request.WindowStyle switch
            {
                AutoTypeCommandWindowStyle.Hidden => ProcessWindowStyle.Hidden,
                AutoTypeCommandWindowStyle.Minimized => ProcessWindowStyle.Minimized,
                AutoTypeCommandWindowStyle.Maximized => ProcessWindowStyle.Maximized,
                _ => ProcessWindowStyle.Normal
            },
            RedirectStandardOutput = request.CaptureOutput,
            RedirectStandardError = request.CaptureOutput
        };
        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        try
        {
            if (!process.Start()) throw new AutoTypeCommandException("CMD: impossibile avviare l’eseguibile.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(MaximumWait);
            Task<string> output = request.CaptureOutput ? ReadBoundedAsync(process.StandardOutput, timeout.Token) : Task.FromResult(string.Empty);
            Task<string> error = request.CaptureOutput ? ReadBoundedAsync(process.StandardError, timeout.Token) : Task.FromResult(string.Empty);
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), output, error).ConfigureAwait(false);
            return request.CaptureOutput ? output.Result : string.Empty;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new AutoTypeCommandException("CMD: timeout di esecuzione.");
        }
        catch
        {
            TryKill(process);
            throw;
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        char[] buffer = new char[4096];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) return builder.ToString();
            if (builder.Length > AutoTypeCommandPolicy.MaximumOutputLength - read)
                throw new AutoTypeCommandException("CMD ha prodotto un output troppo lungo.");
            builder.Append(buffer, 0, read);
        }
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException) { }
    }
}

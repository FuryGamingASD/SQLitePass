using System.Diagnostics;
using System.Text;

namespace SQLitePass.Desktop.Services;

internal static class PrintReportLauncher
{
    public static Task PrintAsync(string text, string title, CancellationToken cancellationToken) =>
        PrintWithSpoolerAsync(text, (path, token) => SubmitAsync(path, title, token), cancellationToken);

    internal static async Task PrintWithSpoolerAsync(string text, Func<string, CancellationToken, Task> submit,
        CancellationToken cancellationToken, string? temporaryDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(submit);
        cancellationToken.ThrowIfCancellationRequested();
        string path = Path.Combine(temporaryDirectory ?? Path.GetTempPath(), ".SQLitePass-print-" + Guid.NewGuid().ToString("N") + ".txt");
        bool created = false;
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                BufferSize = 4096, Options = FileOptions.Asynchronous
            };
            if (OperatingSystem.IsLinux()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(path, options))
            {
                created = true;
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            await submit(path, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // A cleanup failure must be visible because the file contains plaintext.
            if (created && File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task SubmitAsync(string path, string title, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsLinux())
        {
            var start = new ProcessStartInfo("lp") { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("-t"); start.ArgumentList.Add(title); start.ArgumentList.Add(path);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The system print spooler could not be started.");
            try { await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                // Stop the local lp client if it is still running. A submitted job may already be queued.
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                throw;
            }
            if (process.ExitCode != 0) throw new InvalidOperationException("The system print spooler rejected the report.");
        }
        else if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = path, Verb = "print", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
            }) ?? throw new InvalidOperationException("No print handler is registered for text reports.");
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidOperationException("The system print handler rejected the report.");
        }
        else throw new PlatformNotSupportedException("Printing is supported on Windows and Linux desktop.");
    }
}

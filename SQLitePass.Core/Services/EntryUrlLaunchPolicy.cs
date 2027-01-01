namespace SQLitePass.Core.Services;

public enum EntryUrlLaunchResult
{
    Cancelled,
    SessionChanged,
    Opened,
    LaunchFailed
}

/// <summary>Applies the shared confirmation and session checks before a resolved URL reaches a desktop launcher.</summary>
public static class EntryUrlLaunchPolicy
{
    public static string GetOverrideConfirmationPreview(Uri destination)
    {
        ValidateWebDestination(destination);
        return destination.AbsoluteUri;
    }

    public static async Task<EntryUrlLaunchResult> TryLaunchAsync(
        EntryUrlResolution resolution,
        Func<Uri, CancellationToken, Task<bool>> confirmOverrideAsync,
        Func<bool> canContinue,
        Func<Uri, CancellationToken, Task<bool>> launchAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(confirmOverrideAsync);
        ArgumentNullException.ThrowIfNull(canContinue);
        ArgumentNullException.ThrowIfNull(launchAsync);
        ValidateWebDestination(resolution.Uri);
        cancellationToken.ThrowIfCancellationRequested();
        if (!canContinue()) return EntryUrlLaunchResult.SessionChanged;

        if (resolution.IsOverride && !await confirmOverrideAsync(resolution.Uri, cancellationToken))
            return EntryUrlLaunchResult.Cancelled;

        cancellationToken.ThrowIfCancellationRequested();
        if (!canContinue()) return EntryUrlLaunchResult.SessionChanged;
        return await launchAsync(resolution.Uri, cancellationToken)
            ? EntryUrlLaunchResult.Opened
            : EntryUrlLaunchResult.LaunchFailed;
    }

    private static void ValidateWebDestination(Uri destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.IsAbsoluteUri ||
            (destination.Scheme != Uri.UriSchemeHttp && destination.Scheme != Uri.UriSchemeHttps) ||
            destination.Host.Length == 0 || destination.UserInfo.Length != 0)
            throw new InvalidOperationException("Only absolute HTTP and HTTPS URLs without embedded credentials can be opened.");
    }
}

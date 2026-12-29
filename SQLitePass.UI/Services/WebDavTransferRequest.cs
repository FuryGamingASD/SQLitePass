namespace SQLitePass.UI.Services;

public enum WebDavTransferAction
{
    UploadCurrentVault,
    DownloadRemoteCopy
}

public sealed record WebDavTransferRequest(string ResourceUrl, string Username, string Password,
    WebDavTransferAction Action);

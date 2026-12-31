using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SQLitePass.BrowserNativeHost;
using SQLitePass.BrowserIntegration.Services;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class BrowserDirectFillPipeServerTests
{
    [Fact]
    public async Task PipeServerRequiresContextRecheckBeforeReturningCredentials()
    {
        BrowserDirectFillRequest? received = null;
        await using var server = new BrowserDirectFillPipeServer(async (request, readContext, token) =>
        {
            received = request;
            BrowserFillContext context = await readContext(token);
            Assert.Equal(request.TabId, context.TabId);
            Assert.Equal("https://example.com", context.PageUrl);
            return new BrowserCredentialMaterial(Encoding.UTF8.GetBytes("synthetic-user"),
                Encoding.UTF8.GetBytes("synthetic-password"));
        });
        await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5_000);

        BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create("chromium", BrowserDirectFillProtocol.ExtensionId);
        byte[] request = BrowserDirectFillProtocol.CreateAuthorizationRequest("pipe-test", 84,
            "https://example.com/login", extension);
        await BrowserDirectFillProtocol.WriteFrameAsync(client, request);
        CryptographicOperations.ZeroMemory(request);

        byte[] challenge = await BrowserDirectFillProtocol.ReadFrameAsync(client);
        try
        {
            Assert.Equal("context-check", BrowserDirectFillProtocol.ReadMessageType(challenge));
            Assert.Equal("pipe-test", BrowserDirectFillProtocol.ReadRequestId(challenge));
        }
        finally { CryptographicOperations.ZeroMemory(challenge); }

        byte[] context = BrowserDirectFillProtocol.CreateContextResult("pipe-test", 84, "https://example.com/account");
        await BrowserDirectFillProtocol.WriteFrameAsync(client, context);
        CryptographicOperations.ZeroMemory(context);

        byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(client);
        try
        {
            Assert.Equal("credentials", BrowserDirectFillProtocol.ReadMessageType(response));
            Assert.Equal("pipe-test", BrowserDirectFillProtocol.ReadRequestId(response));
            using var document = JsonDocument.Parse(response);
            JsonElement payload = document.RootElement.GetProperty("payload");
            Assert.Equal("synthetic-user", Encoding.UTF8.GetString(payload.GetProperty("userName").GetBytesFromBase64()));
            Assert.Equal("synthetic-password", Encoding.UTF8.GetString(payload.GetProperty("password").GetBytesFromBase64()));
            Assert.Equal(extension, received?.Extension);
        }
        finally { CryptographicOperations.ZeroMemory(response); }
    }

    [Fact]
    public async Task PipeServerReturnsOnlyGenericDenialWhenUiDoesNotAuthorize()
    {
        await using var server = new BrowserDirectFillPipeServer((_, _, _) =>
            Task.FromResult<BrowserCredentialMaterial?>(null));
        await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5_000);

        BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create("chromium", BrowserDirectFillProtocol.ExtensionId);
        byte[] request = BrowserDirectFillProtocol.CreateAuthorizationRequest("denied-test", 85,
            "https://example.com/login", extension);
        await BrowserDirectFillProtocol.WriteFrameAsync(client, request);
        CryptographicOperations.ZeroMemory(request);
        byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(client);
        try
        {
            Assert.Equal("denied", BrowserDirectFillProtocol.ReadMessageType(response));
            Assert.Equal("denied-test", BrowserDirectFillProtocol.ReadRequestId(response));
            Assert.DoesNotContain("synthetic", Encoding.UTF8.GetString(response), StringComparison.Ordinal);
        }
        finally { CryptographicOperations.ZeroMemory(response); }
    }

    [Fact]
    public async Task DisposingPipeServerCancelsPendingUiAuthorizationWithoutReturningCredentials()
    {
        var handlerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new BrowserDirectFillPipeServer(async (_, _, token) =>
        {
            handlerStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new BrowserCredentialMaterial(Encoding.UTF8.GetBytes("synthetic-user"),
                Encoding.UTF8.GetBytes("synthetic-password"));
        });
        await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        bool serverDisposed = false;
        try
        {
            await client.ConnectAsync(5_000);
            BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create("chromium", BrowserDirectFillProtocol.ExtensionId);
            byte[] request = BrowserDirectFillProtocol.CreateAuthorizationRequest("cancel-pending-ui", 88,
                "https://example.com/login", extension);
            await BrowserDirectFillProtocol.WriteFrameAsync(client, request);
            CryptographicOperations.ZeroMemory(request);
            await handlerStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await server.DisposeAsync();
            serverDisposed = true;
            await Assert.ThrowsAsync<InvalidDataException>(async () =>
                await BrowserDirectFillProtocol.ReadFrameAsync(client).AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { if (!serverDisposed) await server.DisposeAsync(); }
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("firefox")]
    public async Task NativeHostForwardsAuthorizationContextAndCredentialFramesWithoutChangingPayloads(string browser)
    {
        BrowserDirectFillRequest? received = null;
        await using var server = new BrowserDirectFillPipeServer(async (request, readContext, token) =>
        {
            received = request;
            BrowserFillContext context = await readContext(token);
            Assert.Equal(86, context.TabId);
            Assert.Equal("https://example.com", context.PageUrl);
            return new BrowserCredentialMaterial(Encoding.UTF8.GetBytes("synthetic-user"),
                Encoding.UTF8.GetBytes("synthetic-password"));
        });

        using var extensionToHostServer = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None);
        using var hostInput = new AnonymousPipeClientStream(PipeDirection.In, extensionToHostServer.ClientSafePipeHandle);
        using var hostToExtensionServer = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None);
        using var extensionOutput = new AnonymousPipeClientStream(PipeDirection.In, hostToExtensionServer.ClientSafePipeHandle);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string extensionId = browser == "firefox" ? BrowserDirectFillProtocol.FirefoxExtensionId : BrowserDirectFillProtocol.ExtensionId;
        string firefoxManifestFileName = OperatingSystem.IsWindows()
            ? "org.sqlitepass.browser.firefox.json"
            : "org.sqlitepass.browser.json";
        string[] hostArguments = browser == "firefox"
            ? [Path.Combine(Path.GetTempPath(), firefoxManifestFileName), extensionId]
            : [$"chrome-extension://{extensionId}/", "--parent-window=123"];
        Task<int> host = Program.RunAsync(hostArguments,
            hostInput, hostToExtensionServer, timeout.Token);

        BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create(browser, extensionId);
        byte[] request = BrowserDirectFillProtocol.CreateAuthorizationRequest("native-host-test", 86,
            "https://example.com/login?synthetic-sensitive=1", extension);
        await BrowserDirectFillProtocol.WriteFrameAsync(extensionToHostServer, request, timeout.Token);
        CryptographicOperations.ZeroMemory(request);

        byte[] contextCheck = await BrowserDirectFillProtocol.ReadFrameAsync(extensionOutput, timeout.Token);
        try
        {
            Assert.Equal("context-check", BrowserDirectFillProtocol.ReadMessageType(contextCheck));
            Assert.Equal("native-host-test", BrowserDirectFillProtocol.ReadRequestId(contextCheck));
        }
        finally { CryptographicOperations.ZeroMemory(contextCheck); }

        byte[] context = BrowserDirectFillProtocol.CreateContextResult("native-host-test", 86,
            "https://example.com/account?synthetic-sensitive=2");
        await BrowserDirectFillProtocol.WriteFrameAsync(extensionToHostServer, context, timeout.Token);
        CryptographicOperations.ZeroMemory(context);

        byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(extensionOutput, timeout.Token);
        try
        {
            Assert.Equal("credentials", BrowserDirectFillProtocol.ReadMessageType(response));
            Assert.Equal("native-host-test", BrowserDirectFillProtocol.ReadRequestId(response));
            using var document = JsonDocument.Parse(response);
            JsonElement payload = document.RootElement.GetProperty("payload");
            Assert.Equal("synthetic-user", Encoding.UTF8.GetString(payload.GetProperty("userName").GetBytesFromBase64()));
            Assert.Equal("synthetic-password", Encoding.UTF8.GetString(payload.GetProperty("password").GetBytesFromBase64()));
        }
        finally { CryptographicOperations.ZeroMemory(response); }

        Assert.Equal(0, await host);
        Assert.Equal("https://example.com", received?.Origin.ToString());
    }

    [Theory]
    [InlineData("--parent-window=not-a-number")]
    [InlineData("unexpected-argument")]
    public async Task NativeHostRejectsInvalidPlatformArguments(string argument)
    {
        using var input = new MemoryStream();
        using var output = new MemoryStream();
        int exitCode = await Program.RunAsync([$"chrome-extension://{BrowserDirectFillProtocol.ExtensionId}/", argument],
            input, output, CancellationToken.None);
        Assert.Equal(2, exitCode);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task FirefoxNativeHostRejectsMismatchedManifestLaunchIdentity()
    {
        string validManifestPath = Path.Combine(Path.GetTempPath(), OperatingSystem.IsWindows()
            ? "org.sqlitepass.browser.firefox.json"
            : "org.sqlitepass.browser.json");
        string[][] invalidLaunchArguments =
        [
            ["org.sqlitepass.browser.json", BrowserDirectFillProtocol.FirefoxExtensionId],
            [Path.Combine(Path.GetTempPath(), "unrelated-host.json"), BrowserDirectFillProtocol.FirefoxExtensionId],
            [validManifestPath, "unexpected-extension@example.invalid"]
        ];

        foreach (string[] arguments in invalidLaunchArguments)
        {
            using var input = new MemoryStream();
            using var output = new MemoryStream();
            int exitCode = await Program.RunAsync(arguments, input, output, CancellationToken.None);
            Assert.Equal(2, exitCode);
            Assert.Equal(0, output.Length);
        }
    }

    [Fact]
    public async Task NativeHostReturnsGenericDenialWhenDesktopPipeIsUnavailable()
    {
        const string requestId = "desktop-unavailable-test";
        BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create("chromium",
            BrowserDirectFillProtocol.ExtensionId);
        byte[] authorization = BrowserDirectFillProtocol.CreateAuthorizationRequest(requestId, 87,
            "https://example.com/login", extension);
        using var input = new MemoryStream();
        using var output = new MemoryStream();
        await BrowserDirectFillProtocol.WriteFrameAsync(input, authorization);
        CryptographicOperations.ZeroMemory(authorization);
        input.Position = 0;

        int exitCode = await Program.RunAsync(
            [$"chrome-extension://{BrowserDirectFillProtocol.ExtensionId}/", "--parent-window=123"],
            input, output, CancellationToken.None,
            _ => ValueTask.FromException<Stream>(new TimeoutException("Synthetic unavailable desktop pipe.")));

        Assert.Equal(0, exitCode);
        output.Position = 0;
        byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(output);
        try
        {
            Assert.Equal("denied", BrowserDirectFillProtocol.ReadMessageType(response));
            Assert.Equal(requestId, BrowserDirectFillProtocol.ReadRequestId(response));
            Assert.DoesNotContain("synthetic", Encoding.UTF8.GetString(response), StringComparison.Ordinal);
            using var document = JsonDocument.Parse(response);
            Assert.Equal("desktop_unavailable", document.RootElement.GetProperty("payload")
                .GetProperty("reason").GetString());
        }
        finally { CryptographicOperations.ZeroMemory(response); }
    }
}

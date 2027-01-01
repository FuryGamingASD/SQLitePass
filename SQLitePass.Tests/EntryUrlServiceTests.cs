using System.Net;
using System.Net.Sockets;
using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryUrlServiceTests
{
    [Fact]
    public void OverrideConfirmationPreviewShowsTheExactResolvedDestination()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/verify?marker=synthetic");

        Assert.Equal(destination.AbsoluteUri, EntryUrlLaunchPolicy.GetOverrideConfirmationPreview(destination));
    }

    [Fact]
    public async Task CancellingOverrideConfirmationDoesNotLaunchTheDestination()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/cancel?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        int launchCount = 0;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => Task.FromResult(false),
            () => true,
            (_, _) => { launchCount++; return Task.FromResult(true); });

        Assert.Equal(EntryUrlLaunchResult.Cancelled, result);
        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task ConfirmedOverrideLaunchesTheExactDestinationAfterSessionCheck()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/confirm?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        Uri? previewed = null;
        Uri? launched = null;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (uri, _) =>
            {
                previewed = new Uri(EntryUrlLaunchPolicy.GetOverrideConfirmationPreview(uri));
                return Task.FromResult(true);
            },
            () => true,
            (uri, _) => { launched = uri; return Task.FromResult(true); });

        Assert.Equal(EntryUrlLaunchResult.Opened, result);
        Assert.Equal(destination, previewed);
        Assert.Same(destination, launched);
    }

    [Fact]
    public async Task ConfirmedOverrideReachesTheExactLocalSyntheticHttpDestination()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task<string> requestLine = Task.Run(async () =>
        {
            using TcpClient accepted = await listener.AcceptTcpClientAsync(timeout.Token);
            await using NetworkStream stream = accepted.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            string line = await reader.ReadLineAsync(timeout.Token) ?? string.Empty;
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(timeout.Token))) { }
            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response, timeout.Token);
            return line;
        }, timeout.Token);

        var destination = new Uri($"http://127.0.0.1:{port}/override/verified?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        using var client = new HttpClient();
        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => Task.FromResult(true),
            () => true,
            async (uri, cancellationToken) => (await client.GetAsync(uri, cancellationToken)).IsSuccessStatusCode,
            timeout.Token);

        string line = await requestLine.WaitAsync(timeout.Token);
        Assert.Equal(EntryUrlLaunchResult.Opened, result);
        Assert.Equal("GET /override/verified?marker=synthetic HTTP/1.1", line);
    }

    [Fact]
    public async Task SessionChangeAfterConfirmationPreventsLaunch()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/stale?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        bool canContinue = true;
        int launchCount = 0;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => { canContinue = false; return Task.FromResult(true); },
            () => canContinue,
            (_, _) => { launchCount++; return Task.FromResult(true); });

        Assert.Equal(EntryUrlLaunchResult.SessionChanged, result);
        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task SessionChangeBeforeConfirmationSkipsPromptAndLaunch()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/stale-before-prompt?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        int callbackCount = 0;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => { callbackCount++; return Task.FromResult(true); },
            () => false,
            (_, _) => { callbackCount++; return Task.FromResult(true); });

        Assert.Equal(EntryUrlLaunchResult.SessionChanged, result);
        Assert.Equal(0, callbackCount);
    }

    [Fact]
    public async Task CancellationAfterConfirmationPreventsLaunch()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/cancelled?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        using var cancellation = new CancellationTokenSource();
        int launchCount = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => { cancellation.Cancel(); return Task.FromResult(true); },
            () => true,
            (_, _) => { launchCount++; return Task.FromResult(true); }, cancellation.Token));

        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task LauncherFailureIsReportedWithoutChangingTheResolvedTarget()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/unavailable?marker=synthetic");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        Uri? attempted = null;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => Task.FromResult(true),
            () => true,
            (uri, _) => { attempted = uri; return Task.FromResult(false); });

        Assert.Equal(EntryUrlLaunchResult.LaunchFailed, result);
        Assert.Same(destination, attempted);
    }

    [Fact]
    public async Task OrdinaryUrlSkipsOverrideConfirmationAndLaunches()
    {
        var destination = new Uri("http://127.0.0.1:51327/entry/ordinary");
        var resolution = new EntryUrlResolution(destination, IsOverride: false);
        int confirmationCount = 0;
        Uri? launched = null;

        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => { confirmationCount++; return Task.FromResult(false); },
            () => true,
            (uri, _) => { launched = uri; return Task.FromResult(true); });

        Assert.Equal(EntryUrlLaunchResult.Opened, result);
        Assert.Equal(0, confirmationCount);
        Assert.Same(destination, launched);
    }

    [Fact]
    public async Task UnsafeDestinationIsRejectedBeforeConfirmationOrLaunch()
    {
        var destination = new Uri("file:///synthetic/secret.txt");
        var resolution = new EntryUrlResolution(destination, IsOverride: true);
        int callbackCount = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (_, _) => { callbackCount++; return Task.FromResult(true); },
            () => { callbackCount++; return true; },
            (_, _) => { callbackCount++; return Task.FromResult(true); }));

        Assert.Equal(0, callbackCount);
    }

    [Fact]
    public void ParsesSchemeRulesAndMatchesExplicitAndImplicitSchemes()
    {
        var rules = UrlSchemeOverrides.Parse("HTTPS = https://proxy.invalid/{BASE:HOST}\n# ftp = https://proxy.invalid/{BASE:RMVSCM}\ncustom+app = https://proxy.invalid/{BASE}");
        Assert.Equal(3, rules.Count);
        Assert.False(rules[1].Enabled);
        Assert.Equal("https://proxy.invalid/{BASE:HOST}", UrlSchemeOverrides.Match("example.invalid:8443/path", rules));
        Assert.Equal("https://proxy.invalid/{BASE:HOST}", UrlSchemeOverrides.Match("HTTPS://example.invalid", rules));
        Assert.Null(UrlSchemeOverrides.Match("ftp://example.invalid", rules));
        Assert.Equal("https://proxy.invalid/{BASE}", UrlSchemeOverrides.Match("custom+app://example.invalid", rules));
    }

    [Fact]
    public void RejectsMalformedAndDuplicateSchemeRules()
    {
        foreach (string text in new[] { "https", "= value", "1bad = value", "https = ",
            "https = first\n#HTTPS = second", "https = " + new string('x', 4097), new string('x', 65537) })
            Assert.Throws<ArgumentException>(() => UrlSchemeOverrides.Parse(text));
    }

    [Fact]
    public void ResolvesEntryOverridesAndKeepsTheOriginalUrl()
    {
        var entry = new PwEntry
        {
            Url = "https://example.invalid/path",
            UserName = "synthetic",
            OverrideUrl = "https://alternate.invalid/{URL:HOST}?user={USERNAME}"
        };
        try
        {
            Assert.Equal("https://alternate.invalid/example.invalid?user=synthetic", EntryUrlService.Resolve(entry).AbsoluteUri);
            Assert.Equal("https://example.invalid/path", entry.Url);
            entry.OverrideUrl = "";
            Assert.Equal(entry.Url, EntryUrlService.Resolve(entry).AbsoluteUri);
            entry.Url = "example.invalid";
            Assert.Equal("https://example.invalid/", EntryUrlService.Resolve(entry).AbsoluteUri);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void RejectsUnsupportedOrUnsafeOverridesWithoutFallingBack()
    {
        var entry = new PwEntry { Url = "https://example.invalid" };
        try
        {
            foreach (string value in new[] { "cmd://program", "file:///tmp/test", "javascript:alert(1)",
                "https://user@example.invalid", "https://example.invalid/{CMD:test}",
                "https://example.invalid/{GROUP}", "https://example.invalid/{REF:P@T:test}",
                "https://example.invalid/\nnext" })
            {
                entry.OverrideUrl = value;
                Exception? error = Record.Exception(() => EntryUrlService.Resolve(entry));
                Assert.True(error is InvalidOperationException or AutoTypeReferenceException);
            }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void RejectsPlainHttpCredentialsAndNonHttpSchemes()
    {
        var entry = new PwEntry { Url = "https://example.invalid" };
        try
        {
            foreach (string value in new[] { "http://user:password@example.invalid/", "ftp://example.invalid/" })
            {
                entry.OverrideUrl = value;
                Exception? error = Record.Exception(() => EntryUrlService.Resolve(entry));
                Assert.True(error is InvalidOperationException or AutoTypeReferenceException);
            }
        }
        finally { entry.ClearSecrets(); }
    }
}

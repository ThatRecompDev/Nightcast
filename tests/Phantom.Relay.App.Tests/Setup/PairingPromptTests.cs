// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using Phantom.Relay.App.Setup;
using Phantom.Relay.Stream.Setup;
using Phantom.Relay.Tools.Probe.Tests.Fakes;

namespace Phantom.Relay.App.Tests.Setup;

/// <summary>The gateway pairing on the setup screen: its QR code and code while it waits, a line once paired.</summary>
public sealed class PairingPromptTests : IDisposable
{
    private const string Link = "https://gateway.example/#pair=req-1";

    private readonly FakeAuth _auth = new() { IsSignedIn = true };
    private readonly FakeSessions _sessions = new();
    private readonly ScreenWriter _screen = new(TextWriter.Null);
    private readonly ScreenConsoleChoice _choice = new();
    private readonly PairingPrompt _prompt = new();
    private readonly SetupSession _session;

    public PairingPromptTests()
    {
        _session = new SetupSession(new TextSetup(_auth, _sessions, _choice, _screen, null), _screen, _choice, _prompt);
    }

    public void Dispose()
    {
        _session.Dispose();
        _screen.Dispose();
    }

    [Fact]
    public void Nothing_shows_before_the_gateway_answers()
    {
        Assert.Null(_prompt.Read().Code);
        Assert.DoesNotContain(PairingPrompt.ScanLine, _session.Lines());
    }

    [Fact]
    public void A_request_shows_its_qr_code_and_the_code_to_compare()
    {
        int before = _session.Version;

        _prompt.Ask(Link, "K7PX2M");

        Assert.Equal(QrCode.Encode(Link).ToString(), _prompt.Read().Code!.ToString());
        Assert.Contains(PairingPrompt.ScanLine, _session.Lines());
        Assert.Contains(_session.Lines(), static line => line.Contains("K7PX2M", StringComparison.Ordinal));
        Assert.True(_session.Version > before);
    }

    [Fact]
    public void Once_settled_the_qr_code_goes_and_the_line_stays()
    {
        _prompt.Ask(Link, "K7PX2M");

        _prompt.Settle("Paired.");

        Assert.Null(_prompt.Read().Code);
        Assert.Contains("Paired.", _session.Lines());
        Assert.DoesNotContain(PairingPrompt.ScanLine, _session.Lines());
    }

    [Fact]
    public void Settled_with_nothing_shows_nothing()
    {
        _prompt.Ask(Link, "K7PX2M");

        _prompt.Settle(string.Empty);

        Assert.Empty(_prompt.Read().Lines);
    }

    [Fact]
    public void The_code_fits_the_window_on_whole_modules_beside_the_text()
    {
        var code = QrCode.Encode(Link);

        // Version 3: 29 modules and the quiet zone, 37 across. Half of 800 is 400 high (40 % of 1280 is 512 wide).
        Assert.Equal(3, code.Version);
        Assert.Equal(10, SetupQr.ModulePixels(code, 1280, 800));
        Assert.Equal(1, SetupQr.ModulePixels(code, 40, 40));
    }
}

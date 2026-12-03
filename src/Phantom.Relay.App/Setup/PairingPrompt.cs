// Copyright (c) 2026 Phantom.Relay. All rights reserved.

namespace Phantom.Relay.App.Setup;

/// <summary>
/// What the setup screen shows of pairing with the user's devices gateway, for its relay away from home: the QR code
/// the phone scans with the code to compare, and then that it worked. The head's pairing runs on the thread pool and
/// writes here; the window reads it each frame it lays out. Pairing never holds up the console choice: the player can
/// pick a console without scanning, and the pairing goes on behind the stream.
/// </summary>
public sealed class PairingPrompt
{
    /// <summary>The lines beside the QR code while it waits for the phone.</summary>
    public const string ScanLine = "Away from home: scan the code with your phone";

    private readonly Lock _lock = new();
    private QrCode? _code;
    private string[] _lines = [];
    private int _version;

    /// <summary>Grows with every change.</summary>
    public int Version
    {
        get
        {
            lock (_lock)
            {
                return _version;
            }
        }
    }

    /// <summary>Shows a QR code for <paramref name="link"/> and the code the phone shows too.</summary>
    public void Ask(string link, string code)
    {
        var qr = QrCode.Encode(link);

        lock (_lock)
        {
            _code = qr;
            _lines = [ScanLine, $"and approve code {code} there."];
            _version++;
        }
    }

    /// <summary>The QR code goes; <paramref name="line"/> stays (or nothing, when empty).</summary>
    public void Settle(string line)
    {
        lock (_lock)
        {
            _code = null;
            _lines = line.Length == 0 ? [] : [line];
            _version++;
        }
    }

    /// <summary>The QR code to draw (null when none) and the lines to show.</summary>
    public (QrCode? Code, string[] Lines) Read()
    {
        lock (_lock)
        {
            return (_code, _lines);
        }
    }
}

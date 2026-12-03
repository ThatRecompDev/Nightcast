// Copyright (c) 2026 Phantom.Relay. All rights reserved.

namespace Phantom.Relay.Desktop.Relay;

/// <summary>The gateway's pairing request: its public id (in the QR code), the secret that collects the token, the code to compare.</summary>
internal sealed record PairingStartReply(string? Id, string? Secret, string? Code, int ExpiresInSeconds, int IntervalSeconds);

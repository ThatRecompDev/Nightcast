// Copyright (c) 2026 Phantom.Relay. All rights reserved.

namespace Phantom.Relay.Desktop.Relay;

/// <summary>"waiting", or "approved" with the token.</summary>
internal sealed record PairingCollectReply(string? Status, string? Token);

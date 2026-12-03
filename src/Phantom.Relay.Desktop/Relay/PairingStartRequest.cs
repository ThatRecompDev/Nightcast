// Copyright (c) 2026 Phantom.Relay. All rights reserved.

namespace Phantom.Relay.Desktop.Relay;

/// <summary>Asking the gateway to pair: the name the phone shows.</summary>
internal sealed record PairingStartRequest(string Name);

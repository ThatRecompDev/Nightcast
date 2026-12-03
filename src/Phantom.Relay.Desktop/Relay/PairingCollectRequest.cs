// Copyright (c) 2026 Phantom.Relay. All rights reserved.

namespace Phantom.Relay.Desktop.Relay;

/// <summary>Collecting the token with the request's secret.</summary>
internal sealed record PairingCollectRequest(string Secret);

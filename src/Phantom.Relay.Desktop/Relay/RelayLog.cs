// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using Microsoft.Extensions.Logging;

namespace Phantom.Relay.Desktop.Relay;

/// <summary>The TURN relay's setup messages, source-generated; none names the key, a credential or a full path.</summary>
internal static partial class RelayLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "TURN relay ready ({Server}), for when no direct path reaches the console")]
    public static partial void RelayReady(this ILogger log, string server);

    [LoggerMessage(Level = LogLevel.Warning, Message = "TURN relay off: {Reason}")]
    public static partial void RelayOff(this ILogger log, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway pairing: the QR code is on the setup screen, waiting for the phone")]
    public static partial void GatewayPairingShown(this ILogger log);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway pairing approved: the token is kept for the next starts")]
    public static partial void GatewayPaired(this ILogger log);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway pairing: the gateway is out of reach ({Reason}), trying again shortly")]
    public static partial void GatewayUnreachable(this ILogger log, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The gateway no longer knows this device: pairing again")]
    public static partial void GatewayForgotUs(this ILogger log);
}

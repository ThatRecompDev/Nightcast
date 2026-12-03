// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using Microsoft.Extensions.Logging;
using Phantom.Relay.App.Setup;
using Phantom.Relay.Stream.Setup;
using Phantom.Relay.WebRtc.Turn;

namespace Phantom.Relay.Desktop.Relay;

/// <summary>
/// The stream's relay from the owner's gateway, made ready from the start on the thread pool: with a kept token its
/// credentials are asked for at once; without one (or with one the gateway refused) Nightcast pairs, the QR code on
/// the setup screen, and asks once paired. <see cref="Take"/> gives what is there when a console is chosen, waiting a
/// moment for an answer on its way; pairing goes on behind the stream when the player chose before scanning, and
/// counts from the next stream.
/// </summary>
internal sealed class GatewayRelay : IDisposable
{
    private readonly HomeGateway _gateway;
    private readonly PairingPrompt _prompt;
    private readonly string _name;
    private readonly ILogger _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _firstAnswer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _work;
    private TurnServer? _server;

    public GatewayRelay(HomeGateway gateway, PairingPrompt prompt, string name, ILogger log)
    {
        _gateway = gateway;
        _prompt = prompt;
        _name = name;
        _log = log;
    }

    /// <summary>The name the phone shows for this device.</summary>
    public static string DeviceName()
    {
        return $"{RelayApp.Name} on {Environment.MachineName}";
    }

    public void Start()
    {
        _work ??= Task.Run(() => RunAsync(_stop.Token));
    }

    /// <summary>The relay, waiting at most <paramref name="wait"/> for an answer on its way; null without one.</summary>
    public TurnServer? Take(TimeSpan wait)
    {
        _firstAnswer.Task.Wait(wait);

        return Volatile.Read(ref _server);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            string? token = _gateway.Token;

            if (token is not null && await FetchAsync(token, stop))
            {
                return;
            }

            // Not paired, or no longer: nothing to wait for at a console choice until the phone approves.
            _firstAnswer.TrySetResult();
            token = await _gateway.PairAsync(_prompt, _name, stop);

            if (token is not null)
            {
                await FetchAsync(token, stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Nightcast is closing.
        }
        catch (Exception problem) when (HomeGateway.IsNetwork(problem))
        {
            _log.RelayOff($"the gateway did not answer ({problem.GetType().Name})");
        }
        finally
        {
            _firstAnswer.TrySetResult();
        }
    }

    /// <summary>Asks for the relay with <paramref name="token"/>; false when the gateway refused it (the token is forgotten).</summary>
    private async Task<bool> FetchAsync(string token, CancellationToken stop)
    {
        var (server, rejected) = await _gateway.RelayAsync(token, stop);

        if (rejected)
        {
            _gateway.Forget();
            _log.GatewayForgotUs();

            return false;
        }

        Volatile.Write(ref _server, server);

        if (server is null)
        {
            _log.RelayOff("the gateway has no TURN relay to give");
        }
        else if (_log.IsEnabled(LogLevel.Information))
        {
            _log.RelayReady(server.ToString());
        }

        _firstAnswer.TrySetResult();

        return true;
    }
}

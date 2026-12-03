// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Phantom.Engine.Content.Storage;
using Phantom.Relay.App.Setup;
using Phantom.Relay.WebRtc.Turn;

namespace Phantom.Relay.Desktop.Relay;

/// <summary>
/// The owner's devices gateway, the one place Nightcast's relay credentials come from away from home. Nightcast pairs
/// with it once: it asks for a pairing request, shows its link as a QR code (<see cref="PairingPrompt"/>), the owner
/// approves it on their phone, signed in with their passkey, and Nightcast collects a token it keeps in the user's
/// store. From then on each stream asks the gateway for TURN credentials with that token (they expire within a day);
/// the gateway's Cloudflare key never leaves it. The address is the owner's own, built in at their request
/// (2026-12-03): Nightcast is for their use only.
/// </summary>
internal sealed class HomeGateway
{
    /// <summary>The owner's gateway, served through Cloudflare's tunnel.</summary>
    public static readonly Uri Address = new("https://devices.goreng.dev/");

    /// <summary>Where the token is kept in the user's store, beside the Microsoft account's.</summary>
    public const string TokenKey = "gateway.token";

    /// <summary>The header the gateway takes a paired app's token in.</summary>
    private const string TokenHeader = "X-Device-Token";

    private const string PairingPath = "api/pairing";
    private const string RelayPath = "api/devices/ice-servers";
    private const string PairHash = "#pair=";
    private const string Approved = "approved";
    private const string Waiting = "waiting";

    /// <summary>After a failure to reach the gateway, this long before asking again.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(15);

    /// <summary>The gateway's own poll interval, when it gives none.</summary>
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(2);

    private readonly HttpClient _client;
    private readonly Uri _address;
    private readonly IPersistentStore _store;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    public HomeGateway(HttpClient client, Uri address, IPersistentStore store, TimeProvider clock, ILogger log)
    {
        _client = client;
        _address = address;
        _store = store;
        _clock = clock;
        _log = log;
    }

    /// <summary>The poll interval in place of the gateway's (tests poll without waiting).</summary>
    internal TimeSpan? PollInterval { get; init; }

    /// <summary>The kept token, or null before pairing.</summary>
    public string? Token
    {
        get
        {
            byte[]? bytes = _store.Read(TokenKey);

            if (bytes is null || bytes.Length == 0)
            {
                return null;
            }

            return Encoding.UTF8.GetString(bytes);
        }
    }

    /// <summary>Forgets the token (the gateway refused it: the owner forgot this device there).</summary>
    public void Forget()
    {
        _store.Delete(TokenKey);
    }

    /// <summary>
    /// Pairs: a request shown on <paramref name="prompt"/>, polled until the phone approves it (a new one when it
    /// expires, a wait when the gateway is out of reach), the token kept. Returns it, or null once cancelled.
    /// </summary>
    public async Task<string?> PairAsync(PairingPrompt prompt, string name, CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                string? token = await PairOnceAsync(prompt, name, cancellation);

                if (token is not null)
                {
                    _store.Write(TokenKey, Encoding.UTF8.GetBytes(token));
                    prompt.Settle("Paired with your gateway: away from home is on.");
                    _log.GatewayPaired();

                    return token;
                }
            }
            catch (Exception problem) when (IsNetwork(problem) && !cancellation.IsCancellationRequested)
            {
                prompt.Settle(string.Empty);
                _log.GatewayUnreachable(problem.GetType().Name);
                await Task.Delay(RetryAfter, _clock, cancellation);
            }
        }

        return null;
    }

    /// <summary>The relay for one stream with <paramref name="token"/>; Rejected when the gateway no longer knows it.</summary>
    public async Task<(TurnServer? Server, bool Rejected)> RelayAsync(string token, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_address, RelayPath));
        request.Headers.Add(TokenHeader, token);
        using var response = await _client.SendAsync(request, cancellation);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return (null, true);
        }

        if (!response.IsSuccessStatusCode)
        {
            return (null, false);
        }

        var reply = await response.Content.ReadFromJsonAsync(TurnJsonContext.Default.IceServersReply, cancellation);

        return (await CloudflareTurn.ResolveAsync(reply, cancellation), false);
    }

    /// <summary>Whether <paramref name="problem"/> is the network's (or the gateway's answer), which a later try may not meet.</summary>
    public static bool IsNetwork(Exception problem)
    {
        return problem is HttpRequestException or JsonException or IOException or SocketException or TaskCanceledException;
    }

    /// <summary>One request, from asking to approval (the token) or expiry (null).</summary>
    private async Task<string?> PairOnceAsync(PairingPrompt prompt, string name, CancellationToken cancellation)
    {
        using var asked = await _client.PostAsJsonAsync(new Uri(_address, PairingPath), new PairingStartRequest(name), TurnJsonContext.Default.PairingStartRequest, cancellation);
        asked.EnsureSuccessStatusCode();
        var started = await asked.Content.ReadFromJsonAsync(TurnJsonContext.Default.PairingStartReply, cancellation);

        if (started?.Id is null || started.Secret is null || started.Code is null)
        {
            throw new JsonException("the gateway's pairing request is incomplete");
        }

        prompt.Ask(new Uri(_address, "/" + PairHash + started.Id).ToString(), started.Code);
        _log.GatewayPairingShown();
        var interval = DefaultInterval;

        if (started.IntervalSeconds > 0)
        {
            interval = TimeSpan.FromSeconds(started.IntervalSeconds);
        }

        interval = PollInterval ?? interval;
        var collect = new Uri(_address, $"{PairingPath}/{Uri.EscapeDataString(started.Id)}/token");

        while (true)
        {
            await Task.Delay(interval, _clock, cancellation);
            using var polled = await _client.PostAsJsonAsync(collect, new PairingCollectRequest(started.Secret), TurnJsonContext.Default.PairingCollectRequest, cancellation);

            // Expired or denied: a new request, with a new code.
            if (polled.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            polled.EnsureSuccessStatusCode();
            var reply = await polled.Content.ReadFromJsonAsync(TurnJsonContext.Default.PairingCollectReply, cancellation);

            if (reply?.Status == Approved && !string.IsNullOrEmpty(reply.Token))
            {
                return reply.Token;
            }

            if (reply?.Status != Waiting)
            {
                throw new JsonException("the gateway's pairing answer is unknown");
            }
        }
    }
}

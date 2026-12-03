// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Phantom.Engine.Content.Storage;
using Phantom.Relay.App.Setup;
using Phantom.Relay.Desktop.Relay;

namespace Phantom.Relay.Desktop.Tests.Relay;

/// <summary>Pairing with a gateway and asking it for the relay, against a fake gateway answering as the devices gateway does.</summary>
public sealed class HomeGatewayTests : IDisposable
{
    private static readonly Uri Address = new("https://gateway.example/");

    private readonly FakeGateway _fake = new();
    private readonly HttpClient _client;
    private readonly MemoryPersistentStore _store = new();
    private readonly PairingPrompt _prompt = new();

    public HomeGatewayTests()
    {
        _client = new HttpClient(_fake);
    }

    public void Dispose()
    {
        _client.Dispose();
        _fake.Dispose();
    }

    [Fact]
    public async Task Pairing_shows_the_link_and_code_then_keeps_the_token_once_the_phone_approves()
    {
        _fake.WaitingPolls = 2;
        var gateway = Gateway();

        string? token = await gateway.PairAsync(_prompt, "Nightcast on ALLY", CancellationToken.None);

        Assert.Equal("device-token", token);
        Assert.Equal("device-token", gateway.Token);

        Assert.Equal("""{"name":"Nightcast on ALLY"}""", _fake.StartBody);
        Assert.Equal(3, _fake.Polls);
        Assert.All(_fake.PollBodies, body => Assert.Equal("""{"secret":"s3cret"}""", body));
        Assert.Null(_prompt.Read().Code);
        Assert.Contains("Paired", Assert.Single(_prompt.Read().Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_qr_code_carries_the_gateways_pairing_link()
    {
        _fake.WaitingPolls = int.MaxValue;
        using var cancel = new CancellationTokenSource();
        var pairing = Gateway().PairAsync(_prompt, "Nightcast", cancel.Token);

        await _fake.FirstPoll.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var (code, lines) = _prompt.Read();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pairing);

        Assert.NotNull(code);
        Assert.Equal(QrCode.Encode("https://gateway.example/#pair=req-1").ToString(), code.ToString());
        Assert.Contains("approve code K7PX2M", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expired_request_is_followed_by_a_new_one()
    {
        _fake.ExpireFirst = true;

        string? token = await Gateway().PairAsync(_prompt, "Nightcast", CancellationToken.None);

        Assert.Equal("device-token", token);
        Assert.Equal(2, _fake.Starts);
    }

    [Fact]
    public async Task The_relay_comes_with_the_token_in_its_header()
    {
        var (server, rejected) = await Gateway().RelayAsync("device-token", CancellationToken.None);

        Assert.False(rejected);
        Assert.NotNull(server);
        Assert.Equal("device-token", _fake.RelayToken);
    }

    [Fact]
    public async Task A_token_the_gateway_forgot_is_rejected()
    {
        var (server, rejected) = await Gateway().RelayAsync("forgotten", CancellationToken.None);

        Assert.True(rejected);
        Assert.Null(server);
    }

    [Fact]
    public void A_kept_token_gives_the_relay_without_pairing()
    {
        _store.Write(HomeGateway.TokenKey, Encoding.UTF8.GetBytes("device-token"));
        using var relay = new GatewayRelay(Gateway(), _prompt, "Nightcast", NullLogger.Instance);

        relay.Start();

        Assert.NotNull(relay.Take(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, _fake.Starts);
        Assert.Equal(0, _prompt.Version);
    }

    [Fact]
    public async Task A_refused_token_is_forgotten_and_pairing_starts_again()
    {
        _store.Write(HomeGateway.TokenKey, Encoding.UTF8.GetBytes("forgotten"));
        _fake.WaitingPolls = int.MaxValue;
        using var relay = new GatewayRelay(Gateway(), _prompt, "Nightcast", NullLogger.Instance);

        relay.Start();
        await _fake.FirstPoll.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(relay.Take(TimeSpan.Zero));
        Assert.Null(_store.Read(HomeGateway.TokenKey));
        Assert.NotNull(_prompt.Read().Code);
    }

    private HomeGateway Gateway()
    {
        return new HomeGateway(_client, Address, _store, TimeProvider.System, NullLogger.Instance) { PollInterval = TimeSpan.FromMilliseconds(1) };
    }

    /// <summary>The devices gateway's pairing and relay calls.</summary>
    private sealed class FakeGateway : HttpMessageHandler
    {
        public int WaitingPolls { get; set; }

        public bool ExpireFirst { get; set; }

        public int Starts { get; private set; }

        public int Polls { get; private set; }

        public string? StartBody { get; private set; }

        public List<string> PollBodies { get; } = [];

        public string? RelayToken { get; private set; }

        public TaskCompletionSource FirstPoll { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);

            if (request.Method == HttpMethod.Post && path == "/api/pairing")
            {
                Starts++;
                StartBody = body;

                return Json($$"""{"id":"req-{{Starts}}","secret":"s3cret","code":"K7PX2M","expiresInSeconds":600,"intervalSeconds":2}""");
            }

            if (request.Method == HttpMethod.Post && path.StartsWith("/api/pairing/req-", StringComparison.Ordinal))
            {
                Polls++;
                PollBodies.Add(body);
                FirstPoll.TrySetResult();

                if (ExpireFirst && path == "/api/pairing/req-1/token")
                {
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                }

                if (Polls <= WaitingPolls)
                {
                    return Json("""{"status":"waiting"}""");
                }

                return Json("""{"status":"approved","token":"device-token"}""");
            }

            if (request.Method == HttpMethod.Get && path == "/api/devices/ice-servers")
            {
                RelayToken = request.Headers.TryGetValues("X-Device-Token", out var values) ? values.Single() : null;

                if (RelayToken != "device-token")
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                return Json("""{"iceServers":[{"urls":["turn:127.0.0.1:3478?transport=udp"],"username":"u","credential":"c"}]}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json)
        {
            using var check = JsonDocument.Parse(json);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}

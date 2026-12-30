namespace PoeLurker.UI.Services;

using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using PoeLurker.Core.Helpers;

internal sealed record SharedInspectionItem(
    int SchemaVersion, string Game, string DataVersion, string BaseType, int ItemLevel,
    string Rarity, string ClipboardText, string Title, IReadOnlyList<ItemInspectionAffix> Affixes);

internal sealed record SharedCraftResult(string Action, string Summary);

internal sealed record InspectionSnapshot(
    int Version, string RoomId, long Revision, SharedInspectionItem Item, SharedCraftResult CraftResult);

public sealed class ItemInspectionSession
{
    private const int Protocol = 1;
    private const int MaxPayload = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Regex JoinCodePattern = new(
        @"\A(?<room>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.(?<credential>[0-9]{13}\.[A-Za-z0-9_-]{43})\z");
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };
    private readonly PoeLurkerPatreonService _patreon;
    private readonly Uri _origin;
    private CancellationTokenSource _lifetime;
    private ClientWebSocket _socket;
    private Update _pending;
    private volatile string _code;
    private Guid _creationId;
    private bool _creating;

    public ItemInspectionSession(PoeLurkerPatreonService patreon)
        : this()
    {
        _patreon = patreon;
    }

    internal ItemInspectionSession()
    {
        var configured = Environment.GetEnvironmentVariable("POE_LURKER_SESSIONS_URL")
            ?? typeof(ItemInspectionSession).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "ItemInspectionSessionsUrl")?.Value;
        if (Uri.TryCreate(configured, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo))
        {
            _origin = new Uri(uri.GetLeftPart(UriPartial.Authority));
        }
    }

    internal event System.Action Changed;

    internal InspectionSnapshot Snapshot { get; private set; }
    internal string Status { get; private set; }
    internal string Feedback { get; private set; }
    internal bool Configured => _origin != null;
    internal bool InSession => _code != null;
    internal string JoinCode => _code;
    internal bool CanWrite => Status == "Session connected" && _pending == null;
    internal bool CanCreate => _patreon != null && _origin != null && !InSession && !_creating;
    internal string Invite => InSession ? new Uri(_origin, "/invite#" + _code).AbsoluteUri : null;

    internal async Task ShareAsync(SharedInspectionItem item)
    {
        if (!CanCreate || item == null)
        {
            return;
        }

        _creating = true;
        SetFeedback("Creating session…");
        if (_creationId == Guid.Empty)
        {
            _creationId = Guid.NewGuid();
        }

        try
        {
            var token = await _patreon.GetSessionAccessTokenAsync();
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (string.IsNullOrEmpty(token))
                {
                    SetFeedback("Sign in to Patreon to share a session.");
                    return;
                }

                using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_origin, "/sessions"))
                {
                    Content = JsonContent.Create(new { version = Protocol, requestId = _creationId, item }, options: Json),
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await _http.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    var room = await response.Content.ReadFromJsonAsync<Created>(Json);
                    if (!InSession && room?.Code != null && Join(room.Code))
                    {
                        _creationId = Guid.Empty;
                    }

                    return;
                }

                var error = await response.Content.ReadFromJsonAsync<Failure>(Json);
                if (error?.Code == "sign_in_required" && attempt == 0)
                {
                    token = await _patreon.GetSessionAccessTokenAsync(signIn: true);
                    continue;
                }

                if (error?.Code == "expired")
                {
                    _creationId = Guid.Empty;
                }

                SetFeedback(error?.Code switch
                {
                    "sign_in_required" => "Sign in to Patreon again to authorize Affix Lens.",
                    "ineligible" => "Sharing requires an eligible Poe Lurker Patreon membership.",
                    "creation_paused" => "New sessions are currently paused.",
                    "quota_reached" => "The daily room limit has been reached.",
                    "rate_limited" => "Too many attempts. Try again in a minute.",
                    "patreon_unavailable" => "Patreon is temporarily unavailable. Try again shortly.",
                    "invalid_request" => "This item cannot be shared.",
                    "expired" => "That creation attempt expired. Select Share session again.",
                    _ => "Could not create the session. Try again shortly.",
                });
                return;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            SetFeedback("Could not create the session. Try again shortly.");
        }
        finally
        {
            _creating = false;
            Changed?.Invoke();
        }
    }

    internal bool Join(string input)
    {
        var code = input?.Trim();
        if (code != null && Uri.TryCreate(code, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme == "poelurker" && uri.Host == "affix-lens")
            {
                code = uri.AbsolutePath.TrimStart('/');
            }
            else if (uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath == "/invite")
            {
                code = uri.Fragment.TrimStart('#');
            }
        }

        var match = JoinCodePattern.Match(code ?? string.Empty);
        if (!match.Success || _origin == null)
        {
            SetFeedback(_origin == null ? "The session service is not configured." : "Enter a valid Affix Lens invite or join code.");
            return false;
        }

        Leave();
        _code = code;
        var lifetime = new CancellationTokenSource();
        _lifetime = lifetime;
        SetStatus("Connecting…");
        _ = ConnectAsync(match.Groups["room"].Value, match.Groups["credential"].Value, lifetime);
        return true;
    }

    internal void Leave()
    {
        _lifetime?.Cancel();
        _lifetime = null;
        _socket = null;
        _pending = null;
        _code = null;
        Snapshot = null;
        SetStatus(null);
    }

    internal bool Submit(SharedInspectionItem item, string kind, SharedCraftResult craftResult = null)
    {
        if (!CanWrite || _socket == null || Snapshot == null)
        {
            SetFeedback("Wait for the session to synchronize before trying again.");
            return false;
        }

        var update = new Update(Protocol, Guid.NewGuid(), Snapshot.Revision, kind, item, craftResult);
        var payload = JsonSerializer.SerializeToUtf8Bytes(update, Json);
        if (payload.Length > MaxPayload)
        {
            SetFeedback("This item is too large to share.");
            return false;
        }

        _pending = update;
        SetFeedback(null);
        _ = SendAsync(_socket, payload, _lifetime.Token);
        return true;
    }

    private async Task ConnectAsync(string roomId, string credential, CancellationTokenSource lifetime)
    {
        var cancellation = lifetime.Token;
        var retrySeconds = 1;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                using var socket = new ClientWebSocket();
                socket.Options.CollectHttpResponseDetails = true;
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(10);
                socket.Options.SetRequestHeader("Authorization", "Bearer " + credential);
                _socket = socket;
                try
                {
                    using var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    handshake.CancelAfter(TimeSpan.FromSeconds(15));
                    var address = new UriBuilder(new Uri(_origin, $"/sessions/{roomId}/socket")) { Scheme = "wss" };
                    await socket.ConnectAsync(address.Uri, handshake.Token);
                    var first = true;
                    while (socket.State == WebSocketState.Open)
                    {
                        var incoming = await ReadAsync(socket, first ? handshake.Token : cancellation);
                        cancellation.ThrowIfCancellationRequested();
                        if (incoming == null)
                        {
                            if ((int?)socket.CloseStatus is 4001 or 4002)
                            {
                                SetStatus((int?)socket.CloseStatus == 4001 ? "Session expired" : "Incompatible session");
                                return;
                            }

                            break;
                        }

                        if (incoming.Snapshot is { } snapshot && (snapshot.RoomId != roomId || !CanRead(snapshot)))
                        {
                            SetStatus("Incompatible session");
                            SetFeedback("This item requires a compatible Poe Lurker build.");
                            return;
                        }

                        if (incoming.Snapshot is { } current && (Snapshot == null || current.Revision > Snapshot.Revision))
                        {
                            Snapshot = current;
                        }

                        if (_pending is { } pending && incoming.UpdateId == pending.UpdateId)
                        {
                            _pending = null;
                            if (incoming.Type == "conflict")
                            {
                                _ = ShowConflictAsync(cancellation);
                            }
                            else if (incoming.Type == "error")
                            {
                                SetFeedback(incoming.Code == "room_write_limit"
                                    ? "The room is limiting updates. Try again shortly." : "The room rejected the update.");
                            }
                        }

                        if (first && incoming.Type == "snapshot" && Snapshot != null)
                        {
                            first = false;
                            retrySeconds = 1;
                            SetStatus("Session connected");
                            if (_pending is { } retry)
                            {
                                await SendAsync(socket, JsonSerializer.SerializeToUtf8Bytes(retry, Json), cancellation);
                            }
                        }
                        else
                        {
                            Changed?.Invoke();
                        }
                    }
                }
                catch (Exception ex) when (ex is WebSocketException or IOException or OperationCanceledException or JsonException)
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        return;
                    }

                    if (socket.HttpStatusCode is HttpStatusCode.Gone or HttpStatusCode.Unauthorized)
                    {
                        SetStatus(socket.HttpStatusCode == HttpStatusCode.Gone ? "Session expired" : "Invalid invite");
                        return;
                    }

                    if (socket.HttpStatusCode == HttpStatusCode.Conflict)
                    {
                        SetStatus("Incompatible session");
                        return;
                    }

                }

                if (!cancellation.IsCancellationRequested)
                {
                    SetStatus("Reconnecting…");
                    if (socket.HttpStatusCode == HttpStatusCode.TooManyRequests)
                    {
                        SetFeedback("The room is full. Retrying…");
                    }

                    await Task.Delay(TimeSpan.FromSeconds(retrySeconds), cancellation);
                    retrySeconds = Math.Min(retrySeconds * 2, 15);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (_lifetime == lifetime)
            {
                _socket = null;
                _lifetime = null;
            }

            lifetime.Dispose();
        }
    }

    private static async Task SendAsync(ClientWebSocket socket, byte[] payload, CancellationToken cancellation)
    {
        try
        {
            await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, cancellation);
        }
        catch (Exception ex) when (ex is WebSocketException or InvalidOperationException or OperationCanceledException)
        {
            socket.Abort();
        }
    }

    private static async Task<Incoming> ReadAsync(ClientWebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[8192];
        using var stream = new MemoryStream();
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text || stream.Length + result.Count > MaxPayload + 2048)
            {
                throw new IOException("Invalid session frame.");
            }

            stream.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return JsonSerializer.Deserialize<Incoming>(stream.GetBuffer().AsSpan(0, (int)stream.Length), Json)
            ?? throw new JsonException("Missing session frame.");
    }

    private static bool CanRead(InspectionSnapshot snapshot) =>
        snapshot.Version == Protocol && snapshot.Revision >= 0
            && snapshot.Item is { SchemaVersion: 1, DataVersion: "clipboard-1", Game: "poe1" or "poe2", Affixes: not null };

    private async Task ShowConflictAsync(CancellationToken cancellation)
    {
        const string message = "The shared item changed. Review it and try the action again.";
        SetFeedback(message);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellation);
            if (Feedback == message)
            {
                SetFeedback(null);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SetStatus(string status)
    {
        Status = status;
        SetFeedback(null);
    }

    private void SetFeedback(string feedback)
    {
        Feedback = feedback;
        Changed?.Invoke();
    }

    private sealed record Update(int Version, Guid UpdateId, long ExpectedRevision, string Kind,
        SharedInspectionItem Item, SharedCraftResult CraftResult);

    private sealed record Incoming(string Type, string Code, Guid? UpdateId, InspectionSnapshot Snapshot);
    private sealed record Created(string Code);
    private sealed record Failure(string Code);
}

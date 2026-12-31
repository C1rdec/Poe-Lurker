namespace PoeLurker.UI.Services;

using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;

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
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Regex JoinCodePattern = new(
        @"\A(?<room>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.(?<credential>[0-9]{13}\.[A-Za-z0-9_-]{43})\z");
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };
    private readonly PoeLurkerPatreonService _patreon;
    private readonly SettingsService _settings;
    private readonly Uri _origin;
    private Connection _connection;
    private Task _leaving = Task.CompletedTask;
    private Update _pending;
    private SharedInspectionItem _queuedReplacement;
    private volatile string _code;
    private Guid _creationId;

    public ItemInspectionSession(PoeLurkerPatreonService patreon, SettingsService settings)
        : this()
    {
        _patreon = patreon;
        _settings = settings;
        LastSuccessfulJoinCode = LoadLastSuccessfulJoinCode();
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
    internal SharedInspectionItem DisplayItem => Status is "Session connected" or "Reconnecting…"
        ? _queuedReplacement ?? (_pending is { Kind: "replace" } replacement ? replacement.Item : Snapshot?.Item)
        : Snapshot?.Item;
    internal string Status { get; private set; }
    internal string Feedback { get; private set; }
    internal bool Configured => _origin != null;
    internal bool InSession => _code != null;
    internal string JoinCode => _code;
    internal string LastSuccessfulJoinCode { get; private set; }
    internal bool CanWrite => Status == "Session connected" && _pending == null;
    internal bool IsCreating { get; private set; }
    internal bool SessionsAvailable => Configured && AffixLensEnabled;
    internal bool CanJoin => SessionsAvailable && !IsCreating;
    internal bool CanShare => SessionsAvailable && _patreon?.Pledging == true;
    internal bool CanCreate => CanShare && !InSession && !IsCreating;

    // The standalone SessionTest client has no app settings.
    private bool AffixLensEnabled => _settings?.AffixLensEnabled ?? true;

    internal async Task<string> ShareAsync(SharedInspectionItem item)
    {
        if (!CanCreate)
        {
            return null;
        }

        IsCreating = true;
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
                    return null;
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
                    if (!AffixLensEnabled)
                    {
                        SetFeedback(null);
                        return null;
                    }

                    if (!InSession && room?.Code != null && Join(room.Code))
                    {
                        _creationId = Guid.Empty;
                        return JoinCode;
                    }

                    return null;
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
                    "expired" => "That creation attempt expired. Select Create Session again.",
                    _ => "Could not create the session. Try again shortly.",
                });
                return null;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            SetFeedback("Could not create the session. Try again shortly.");
        }
        finally
        {
            IsCreating = false;
            Changed?.Invoke();
        }

        return null;
    }

    internal bool Join(string input)
    {
        if (!AffixLensEnabled)
        {
            return false;
        }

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

        _ = LeaveAsync();
        _code = code;
        var connection = new Connection();
        _connection = connection;
        SetStatus("Connecting…");
        _ = ConnectAsync(code, match.Groups["room"].Value, match.Groups["credential"].Value, connection);
        return true;
    }

    internal Task LeaveAsync()
    {
        if (_connection is { } connection)
        {
            _connection = null;
            _leaving = Task.WhenAll(_leaving, connection.LeaveAsync());
        }

        _pending = null;
        _queuedReplacement = null;
        _code = null;
        Snapshot = null;
        SetStatus(null);
        return _leaving;
    }

    internal bool Submit(SharedInspectionItem item, string kind, SharedCraftResult craftResult = null)
    {
        if (kind == "replace" && (SameCapturedItem(item, Snapshot?.Item)
            || (_pending is { Kind: "replace" } pending && SameCapturedItem(item, pending.Item))))
        {
            if (_queuedReplacement != null)
            {
                _queuedReplacement = null;
                Changed?.Invoke();
            }

            return true;
        }

        if (kind == "replace" && SameCapturedItem(item, _queuedReplacement))
        {
            return true;
        }

        if (kind == "replace" && _pending is { Kind: "replace" } && Status == "Session connected")
        {
            _queuedReplacement = item;
            Changed?.Invoke();
            return true;
        }

        if (!CanWrite || _connection is not { Socket: { } socket } connection || Snapshot == null)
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
        _ = connection.SendAsync(socket, payload, connection.Lifetime.Token);
        return true;
    }

    // The advanced clipboard text represents the item even when its affix highlights change.
    internal static bool SameCapturedItem(SharedInspectionItem item, SharedInspectionItem other) =>
        item != null && other != null
        && item.SchemaVersion == other.SchemaVersion
        && item.Game == other.Game
        && item.DataVersion == other.DataVersion
        && item.ClipboardText == other.ClipboardText;

    private async Task ConnectAsync(string code, string roomId, string credential, Connection connection)
    {
        var cancellation = connection.Lifetime.Token;
        var retrySeconds = 1;
        var receiveBuffer = new byte[8192];
        using var fragments = new MemoryStream();
        try
        {
            while (_connection == connection)
            {
                using var socket = new ClientWebSocket();
                socket.Options.CollectHttpResponseDetails = true;
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(10);
                socket.Options.SetRequestHeader("Authorization", "Bearer " + credential);
                connection.Socket = socket;
                try
                {
                    using var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    handshake.CancelAfter(TimeSpan.FromSeconds(15));
                    var address = new UriBuilder(new Uri(_origin, $"/sessions/{roomId}/socket")) { Scheme = "wss" };
                    await socket.ConnectAsync(address.Uri, handshake.Token);
                    var first = true;
                    while (socket.State == WebSocketState.Open)
                    {
                        var incoming = await ReadAsync(socket, receiveBuffer, fragments, first ? handshake.Token : cancellation);
                        if (_connection != connection)
                        {
                            return;
                        }

                        if (incoming == null)
                        {
                            await connection.CloseSocketAsync(socket, socket.CloseStatus ?? WebSocketCloseStatus.NormalClosure);
                            if (_connection != connection)
                            {
                                return;
                            }

                            if ((int?)socket.CloseStatus is 4001 or 4002)
                            {
                                if ((int?)socket.CloseStatus == 4001)
                                {
                                    ForgetExpiredOrInvalidCode(code);
                                }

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

                        CompleteUpdate(incoming, cancellation);

                        if (first && incoming.Type == "snapshot" && incoming.Snapshot != null)
                        {
                            first = false;
                            retrySeconds = 1;
                            RememberJoinCode(code);
                            SetStatus("Session connected");
                            if (_pending is { } retry)
                            {
                                await connection.SendAsync(socket, JsonSerializer.SerializeToUtf8Bytes(retry, Json), cancellation);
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
                    if (_connection != connection)
                    {
                        return;
                    }

                    if (socket.HttpStatusCode is HttpStatusCode.Gone or HttpStatusCode.Unauthorized)
                    {
                        ForgetExpiredOrInvalidCode(code);
                        SetStatus(socket.HttpStatusCode == HttpStatusCode.Gone ? "Session expired" : "Invalid invite");
                        return;
                    }

                    if (socket.HttpStatusCode == HttpStatusCode.Conflict)
                    {
                        SetStatus("Incompatible session");
                        return;
                    }
                }
                finally
                {
                    // A detached connection still owns its socket until the close handshake finishes.
                    await connection.Closing;
                    connection.Socket = null;
                }

                if (_connection == connection)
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
            if (_connection == connection)
            {
                _connection = null;
            }

            await connection.Closing;
            connection.Lifetime.Dispose();
        }
    }

    private string LoadLastSuccessfulJoinCode()
    {
        if (_settings.ProtectedItemInspectionJoinCode is not { Length: > 0 } storedCode)
        {
            return null;
        }

        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(storedCode), null, DataProtectionScope.CurrentUser);
            var code = Encoding.UTF8.GetString(bytes);
            return JoinCodePattern.IsMatch(code) ? code : null;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            Logger.Warn("Could not read the saved Affix Lens join code.");
            return null;
        }
    }

    private void ForgetExpiredOrInvalidCode(string code)
    {
        if (LastSuccessfulJoinCode == code)
        {
            RememberJoinCode(null);
        }
    }

    private void RememberJoinCode(string code)
    {
        if (_settings == null || LastSuccessfulJoinCode == code)
        {
            return;
        }

        LastSuccessfulJoinCode = code;
        try
        {
            _settings.ProtectedItemInspectionJoinCode = code == null ? null : Convert.ToBase64String(
                ProtectedData.Protect(Encoding.UTF8.GetBytes(code), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            Logger.Warn("Could not save the Affix Lens join code.");
        }
    }

    private void CompleteUpdate(Incoming incoming, CancellationToken cancellation)
    {
        if (_pending is not { } pending || incoming.UpdateId != pending.UpdateId)
        {
            return;
        }

        var queued = _queuedReplacement;
        _pending = null;
        _queuedReplacement = null;
        if (pending.Kind == "replace" && SameCapturedItem(queued ?? pending.Item, Snapshot?.Item))
        {
            return;
        }

        if (incoming.Type == "conflict")
        {
            _ = ShowConflictAsync(cancellation);
        }
        else if (incoming.Type == "error")
        {
            SetFeedback(incoming.Code == "room_write_limit"
                ? "The room is limiting updates. Try again shortly." : "The room rejected the update.");
        }
        else if (incoming.Type == "ack" && queued != null)
        {
            // A replay acknowledgement can refer to a revision that another participant has already replaced.
            if (Snapshot is { } snapshot && incoming.Revision == snapshot.Revision)
            {
                Submit(queued, "replace");
            }
            else
            {
                _ = ShowConflictAsync(cancellation);
            }
        }
    }

    private static async Task<Incoming> ReadAsync(ClientWebSocket socket, byte[] buffer, MemoryStream fragments, CancellationToken cancellation)
    {
        fragments.SetLength(0);
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text || fragments.Length + result.Count > MaxPayload + 2048)
            {
                throw new IOException("Invalid session frame.");
            }

            if (result.EndOfMessage && fragments.Length == 0)
            {
                return ParseIncoming(buffer.AsSpan(0, result.Count));
            }

            fragments.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return ParseIncoming(fragments.GetBuffer().AsSpan(0, (int)fragments.Length));
            }
        }
    }

    private static Incoming ParseIncoming(ReadOnlySpan<byte> payload) =>
        JsonSerializer.Deserialize<Incoming>(payload, Json) ?? throw new JsonException("Missing session frame.");

    private static bool CanRead(InspectionSnapshot snapshot) =>
        snapshot.Version == Protocol && snapshot.Revision >= 0
            && (snapshot is { Revision: 0, Item: null, CraftResult: null }
                || snapshot.Item is { SchemaVersion: 1, DataVersion: "clipboard-1", Game: "poe1" or "poe2", Affixes: not null });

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

    private sealed class Connection
    {
        private readonly SemaphoreSlim _sendGate = new(1);

        public CancellationTokenSource Lifetime { get; } = new();
        public ClientWebSocket Socket { get; set; }
        public Task Closing { get; private set; } = Task.CompletedTask;

        public Task LeaveAsync() => Closing = LeaveCoreAsync();

        private async Task LeaveCoreAsync()
        {
            try
            {
                await CloseSocketAsync(Socket, WebSocketCloseStatus.NormalClosure).ConfigureAwait(false);
            }
            finally
            {
                Lifetime.Cancel();
            }
        }

        public async Task CloseSocketAsync(ClientWebSocket socket, WebSocketCloseStatus status)
        {
            if (socket?.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
            {
                return;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await _sendGate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    {
                        await socket.CloseAsync(status, null, timeout.Token).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _sendGate.Release();
                }
            }
            catch (Exception ex) when (ex is WebSocketException or IOException or InvalidOperationException or OperationCanceledException)
            {
                socket.Abort();
            }
        }

        public async Task SendAsync(ClientWebSocket socket, byte[] payload, CancellationToken cancellation)
        {
            try
            {
                await _sendGate.WaitAsync(cancellation).ConfigureAwait(false);
                try
                {
                    if (socket.State == WebSocketState.Open)
                    {
                        await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, cancellation).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _sendGate.Release();
                }
            }
            catch (Exception ex) when (ex is WebSocketException or InvalidOperationException or OperationCanceledException)
            {
                socket.Abort();
            }
        }
    }

    private sealed record Update(int Version, Guid UpdateId, long ExpectedRevision, string Kind,
        SharedInspectionItem Item, SharedCraftResult CraftResult);

    private sealed record Incoming(string Type, string Code, Guid? UpdateId, long? Revision, InspectionSnapshot Snapshot);
    private sealed record Created(string Code);
    private sealed record Failure(string Code);
}

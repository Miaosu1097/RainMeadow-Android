#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SteamKit2;
using SteamKit2.Authentication;
using SteamKit2.Discovery;
#if MEADOW_STEAM_GAMEPLAY
using System.Globalization;
using System.IO;
using ProtoBuf;
using SteamKit2.Internal;
#endif

namespace RainMeadow
{
    internal static class SteamLobbyProbe
    {
        internal static Task<SteamLobbySession?> RunAsync(
            Action<string> update,
            Action<string?> showChallenge,
            bool verifyQrOnly,
            CancellationToken cancellationToken,
            IReadOnlyList<ServerRecord>? tcpServers = null)
        {
            return RunSessionAsync(update, async client =>
            {
                try
                {
                    update("Requesting Steam Guard QR code…");
                    var auth = await client.Authentication.BeginAuthSessionViaQRAsync(new AuthSessionDetails
                    {
                        DeviceFriendlyName = "Rain Meadow Android",
                        IsPersistentSession = true,
                    }).ConfigureAwait(false);

                    void ShowCurrentChallenge()
                    {
                        ValidateChallenge(auth.ChallengeURL);
                        showChallenge(auth.ChallengeURL);
                    }

                    auth.ChallengeURLChanged = ShowCurrentChallenge;
                    update("Steam issued a sign-in QR challenge.");
                    ShowCurrentChallenge();
                    return verifyQrOnly
                        ? null
                        : SteamLoginTicket.From(await auth.PollingWaitForResultAsync(cancellationToken).ConfigureAwait(false));
                }
                finally
                {
                    showChallenge(null);
                }
            }, cancellationToken, tcpServers);
        }

        internal static async Task<SteamLobbySession?> RunWithCredentialsAsync(
            Action<string> update,
            AuthSessionDetails credentials,
            CancellationToken cancellationToken,
            IReadOnlyList<ServerRecord> tcpServers)
        {
            try
            {
                return await RunSessionAsync(update, async client =>
                {
                    CredentialsAuthSession auth;
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        update("Requesting Steam key and submitting encrypted credentials…");
                        auth = await WaitForReply(client.Authentication.BeginAuthSessionViaCredentialsAsync(credentials),
                            "Steam credential request", cancellationToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        credentials.Password = null;
                        credentials.Username = null;
                    }

                    update("Steam accepted the sign-in request. Checking Steam Guard…");
                    return SteamLoginTicket.From(await auth.PollingWaitForResultAsync(cancellationToken).ConfigureAwait(false));
                }, cancellationToken, tcpServers).ConfigureAwait(false);
            }
            finally
            {
                credentials.Password = null;
                credentials.Username = null;
            }
        }

        internal static Task<SteamLobbySession?> RunWithSavedLoginAsync(
            Action<string> update, SteamLoginTicket ticket, CancellationToken cancellationToken,
            IReadOnlyList<ServerRecord> tcpServers)
        {
            return RunSessionAsync(update, _ => Task.FromResult<SteamLoginTicket?>(ticket), cancellationToken, tcpServers);
        }

        internal static async Task<T> WaitForReply<T>(Task<T> reply, string stage, CancellationToken token)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            var deadline = Task.Delay(TimeSpan.FromSeconds(25), wait.Token);
            if (await Task.WhenAny(reply, deadline).ConfigureAwait(false) != reply)
            {
                // Closing the Steam client also completes jobs still pending on that connection.
                _ = reply.ContinueWith(task => _ = task.Exception,
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                token.ThrowIfCancellationRequested();
                throw new ReplyTimeoutException(stage);
            }

            wait.Cancel();
            return await reply.ConfigureAwait(false);
        }

        internal sealed class ReplyTimeoutException : TimeoutException
        {
            internal ReplyTimeoutException(string stage) : base(stage + " timed out.") { }
        }

        internal sealed class SteamResultException : Exception
        {
            internal bool IsRejectedLogin => Result is EResult.Expired or EResult.Revoked
                or EResult.InvalidPassword or EResult.AccessDenied;

            private EResult Result { get; }

            internal SteamResultException(string stage, EResult result) : base($"{stage} returned {result}.")
            {
                Result = result;
            }
        }

        private static async Task<SteamLobbySession?> RunSessionAsync(
            Action<string> update,
            Func<SteamClient, Task<SteamLoginTicket?>> authenticate,
            CancellationToken cancellationToken,
            IReadOnlyList<ServerRecord>? tcpServers)
        {
            update("Connecting to Steam…");
            var client = await ConnectAsync(tcpServers, cancellationToken).ConfigureAwait(false);
            bool transferred = false;
            try
            {
                var user = client.GetHandler<SteamUser>()!;
                var result = await authenticate(client).ConfigureAwait(false);
                if (result == null)
                    return null;
                cancellationToken.ThrowIfCancellationRequested();

                update("Waiting for Steam login…");
                user.LogOn(new SteamUser.LogOnDetails
                {
                    Username = result.AccountName,
                    AccessToken = result.RefreshToken,
                    ShouldRememberPassword = true,
                });

                var login = await WaitForReply(WaitFor<SteamUser.LoggedOnCallback>(client, cancellationToken),
                    "Steam login response", cancellationToken).ConfigureAwait(false);
                if (login.Result != EResult.OK)
                    throw new SteamResultException("Steam login", login.Result);

                var session = new SteamLobbySession(client, result);
                try { session.RequestOfflineFriendMessages(); } catch { }
                // 登录成功先拉一遍好友在线状态并缓存（邀请面板用）
                try { _ = session.RefreshFriendStatesAsync(CancellationToken.None); } catch { }
                update("Signed in to Steam.");
                transferred = true;
                return session;
            }
            finally
            {
                if (!transferred)
                    client.Disconnect();
            }
        }

        private static async Task<SteamClient> ConnectAsync(
            IReadOnlyList<ServerRecord>? tcpServers, CancellationToken cancellationToken)
        {
            // 若 TLS 探针（SslStream Tls12）能成，就走 443 WebSocket
            var configuration = SteamConfiguration.Create(builder => builder
                .WithProtocolTypes(SteamServerDirectory.UseWebSocketLogin ? ProtocolTypes.WebSocket : ProtocolTypes.Tcp)
                .WithConnectionTimeout(TimeSpan.FromSeconds(8)));

            // 注意：千万不要在这里做 TCP 探活（connect 后立即 close）——
            // 实测 Steam CM 会把这种“连了就跑”的连接视为异常，后续连接直接回 0 字节（EOF），
            // 2.0.47 的登录失败就是被这个预筛坑的。

            int count = tcpServers?.Count ?? 1;
            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var client = new SteamClient(configuration);
#if MEADOW_STEAM_GAMEPLAY
                client.AddHandler(new SteamP2PSignaling());
                client.AddHandler(new SteamLobbyChat());
                var rpHandler = new SteamLobbySession.RichPresenceCaptureHandler();
                client.AddHandler(rpHandler);
                lock (SteamLobbySession.pendingRpHandlers) SteamLobbySession.pendingRpHandlers[client] = rpHandler;
#endif
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attempt.CancelAfter(TimeSpan.FromSeconds(6));
                try
                {
                    client.Connect(tcpServers?[i]);
                    await WaitFor<SteamClient.ConnectedCallback>(client, attempt.Token).ConfigureAwait(false);
                    return client;
                }
                catch (SteamConnectionClosedException)
                {
                    client.Disconnect();
                }
                catch (OperationCanceledException)
                {
                    client.Disconnect();
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            throw new InvalidOperationException("No Steam connection server completed the encrypted handshake.");
        }

        internal sealed class SteamConnectionClosedException : Exception
        {
        }

        private static void ValidateChallenge(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || uri.Host != "s.team"
                || !uri.AbsolutePath.StartsWith("/q/", StringComparison.Ordinal))
                throw new InvalidOperationException("Steam returned an unexpected QR challenge address.");
        }

        private static async Task<T> WaitFor<T>(SteamClient client, CancellationToken cancellationToken)
            where T : CallbackMsg
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // SteamKit 2.5 GetCallback() only peeks at the head of the queue.
                var callback = client.GetCallback(freeLast: true);
                if (callback is T expected)
                    return expected;
                if (callback is SteamClient.DisconnectedCallback)
                    throw new SteamConnectionClosedException();
                if (callback == null)
                    await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal sealed class SteamLoginTicket
    {
        internal string AccountName { get; }
        internal string RefreshToken { get; }

        internal SteamLoginTicket(string accountName, string refreshToken)
        {
            if (string.IsNullOrWhiteSpace(accountName) || string.IsNullOrWhiteSpace(refreshToken))
                throw new ArgumentException("Steam returned incomplete sign-in data.");

            AccountName = accountName;
            RefreshToken = refreshToken;
        }

        internal static SteamLoginTicket From(AuthPollResult result) => new(result.AccountName, result.RefreshToken);
    }

    internal sealed class SteamLobbySession : IDisposable
    {
        internal const uint RainWorldAppId = 312520;
        private readonly SteamClient client;
        private readonly SteamMatchmaking matchmaking;
        // 好友状态（自己维护，避免 SteamKit2 的 Presence 门控把在线擦成离线）
        private readonly SteamFriends? friends;
        private readonly Dictionary<ulong, PersonaSnapshot> persona = new Dictionary<ulong, PersonaSnapshot>();
        private readonly Dictionary<ulong, ulong> friendLobbyIds = new Dictionary<ulong, ulong>();
        private readonly Dictionary<ulong, int> friendLobbySeen = new Dictionary<ulong, int>();
        internal static readonly Dictionary<SteamClient, RichPresenceCaptureHandler> pendingRpHandlers = new Dictionary<SteamClient, RichPresenceCaptureHandler>();
        private int lastRichPresenceRequest;
        private readonly HashSet<ulong> everOnline = new HashSet<ulong>();
        private SteamLoginTicket? loginTicket;
        private int disposed;

        internal static SteamLobbySession? Latest;
        internal readonly DateTime CreatedUtc = DateTime.UtcNow;
        internal SteamLobbySession(SteamClient client, SteamLoginTicket? loginTicket = null)
        {
            this.client = client;
            matchmaking = client.GetHandler<SteamMatchmaking>()!;
            friends = client.GetHandler<SteamFriends>();
            try
            {
                lock (pendingRpHandlers)
                {
                    if (pendingRpHandlers.TryGetValue(client, out var rpHandler))
                    {
                        pendingRpHandlers.Remove(client);
                        rpHandler.Attach(this);
                    }
                }
            }
            catch { }
            try { friends?.SetPersonaState(EPersonaState.Online); } catch { }
            this.loginTicket = loginTicket;
            Latest = this;
#if MEADOW_STEAM_GAMEPLAY
            AnnouncePlaying();
#endif
        }

#if MEADOW_STEAM_GAMEPLAY
        private void AnnouncePlaying()
        {
            try
            {
                var message = new ClientMsgProtobuf<CMsgClientGamesPlayed>(EMsg.ClientGamesPlayedWithDataBlob);
                message.Body.games_played.Add(new CMsgClientGamesPlayed.GamePlayed { game_id = RainWorldAppId });
                client.Send(message);
            }
            catch (Exception exception)
            {
                RainMeadow.Warn($"Could not announce playing app: {exception.Message}");
            }
        }
#endif

        internal SteamLoginTicket? TakeLoginTicket() => Interlocked.Exchange(ref loginTicket, null);

        internal bool IsConnected => Volatile.Read(ref disposed) == 0 && client.IsConnected;
        internal ulong SteamAccountId => client.SteamID?.ConvertToUInt64() ?? 0;

        internal string FriendPersonaName(SteamID id)
        {
            try { return friends?.GetFriendPersonaName(id) ?? ""; } catch { return ""; }
        }
        internal async Task<SteamLobbySummary?> GetLobbyInfoAsync(ulong lobbyId, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (!IsConnected) return null;
                var job = matchmaking.GetLobbyData(RainWorldAppId, new SteamID(lobbyId));
                if (job == null) return null;
                var res = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby info", token).ConfigureAwait(false);
                var lobby = res.Lobby;
                if (lobby == null) return null;
                return new SteamLobbySummary(lobbyId, lobby.Metadata, lobby.NumMembers, lobby.MaxMembers, false,
                    lobby.OwnerSteamID is SteamID oid ? oid.ConvertToUInt64() : 0UL);
            }
            catch { return null; }
        }
        internal void RequestOfflineFriendMessages()
        {
            try { friends?.RequestOfflineMessages(); } catch { }
        }
        internal void RequestFriendMessageHistory(ulong steamId)
        {
            try { friends?.RequestMessageHistory(new SteamID(steamId)); } catch { }
        }
        internal bool SendFriendChat(ulong steamId, string text)
        {
            try
            {
                if (!IsConnected || friends == null) return false;
                friends.SendChatMessage(new SteamID(steamId), EChatEntryType.ChatMsg, text);
                return true;
            }
            catch { return false; }
        }
        internal bool AddFriend(ulong id)
        {
            try
            {
                if (!IsConnected || friends == null || id == 0) return false;
                friends.AddFriend(new SteamID(id));
                UnityEngine.Debug.Log("[AndroidExtras] add friend sent: " + id);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.Log("[AndroidExtras] add friend fail: " + e.GetType().Name);
                return false;
            }
        }
        internal bool IgnoreFriend(ulong id)
        {
            try
            {
                if (!IsConnected || friends == null || id == 0) return false;
                friends.IgnoreFriend(new SteamID(id), true);
                UnityEngine.Debug.Log("[AndroidExtras] ignore friend sent: " + id);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.Log("[AndroidExtras] ignore friend fail: " + e.GetType().Name);
                return false;
            }
        }
        internal EFriendRelationship RelationshipOf(ulong id)
        {
            try { return friends != null ? friends.GetFriendRelationship(new SteamID(id)) : EFriendRelationship.None; }
            catch { return EFriendRelationship.None; }
        }
#if MEADOW_STEAM_GAMEPLAY
        internal sealed class RichPresenceCaptureHandler : ClientMsgHandler
        {
            private SteamLobbySession? owner;
            internal RichPresenceCaptureHandler() { }
            internal void Attach(SteamLobbySession session) { owner = session; }
            public override void HandleMsg(IPacketMsg packet)
            {
                try
                {
                    var o = owner;
                    if (o == null || !packet.IsProto) return;
                    if (packet.MsgType == EMsg.ClientRichPresenceInfo)
                    {
                        var body = new ClientMsgProtobuf<CMsgClientRichPresenceInfo>(packet).Body;
                        foreach (var rp in body.rich_presence)
                            o.OnRichPresenceInfo(rp.steamid_user, rp.rich_presence_kv);
                    }
                    else if (packet.MsgType == EMsg.ClientPersonaState)
                    {
                        var body = new ClientMsgProtobuf<CMsgClientPersonaState>(packet).Body;
                        foreach (var f in body.friends) o.OnRawPersonaState(f);
                    }
                }
                catch { }
            }
        }
        private int rpLogCount;
        private void SetFriendLobby(ulong friendId, ulong lobby, string source)
        {
            if (friendId == 0) return;
            if (lobby != 0)
            {
                friendLobbyIds[friendId] = lobby;
                friendLobbySeen[friendId] = Environment.TickCount;
                if (rpLogCount++ < 30) UnityEngine.Debug.Log("[AndroidExtras] friend lobby " + source + " friend=" + friendId + " lobby=" + lobby);
            }
            else
            {
                bool had = friendLobbyIds.Remove(friendId);
                friendLobbySeen.Remove(friendId);
                if (had && rpLogCount++ < 60) UnityEngine.Debug.Log("[AndroidExtras] friend lobby clear friend=" + friendId + " source=" + source);
            }
        }
        internal void OnRawPersonaState(CMsgClientPersonaState.Friend f)
        {
            try
            {
                ulong fid = f.friendid;
                if (fid == 0) return;
                if (f.game_lobby_id != 0)
                {
                    SetFriendLobby(fid, f.game_lobby_id, "game_lobby_id");
                    return;
                }
                ulong fromKv = 0;
                foreach (var kv in f.rich_presence)
                {
                    if (kv != null && string.Equals(kv.key, "connect", StringComparison.OrdinalIgnoreCase)
                        && ulong.TryParse(kv.value, out ulong lid) && lid != 0)
                    {
                        fromKv = lid; break;
                    }
                }
                if (fromKv != 0) { SetFriendLobby(fid, fromKv, "rich_presence"); return; }
                if (f.game_data_blob != null && f.game_data_blob.Length > 0)
                {
                    ulong fromBlob = ParseConnectLobbyId(f.game_data_blob);
                    if (fromBlob != 0) { SetFriendLobby(fid, fromBlob, "game_data_blob"); return; }
                }
                // 不玩雨世界时立即清除；只有明确带有大厅字段(gie0)/富状态标记时才判定为已离开，避免部分状态包误清。
                if (f.game_played_app_id != 0 && f.game_played_app_id != RainWorldAppId)
                {
                    SetFriendLobby(fid, 0, "leave");
                    return;
                }
                bool explicitLobbyField = false;
                try { explicitLobbyField = f.ShouldSerializegame_lobby_id(); } catch { }
                bool richFlag = (f.persona_state_flags & 0x1000u) != 0; // EClientPersonaStateFlag.RichPresence
                if (explicitLobbyField)
                    SetFriendLobby(fid, 0, "leave");
            }
            catch { }
        }
        private void OnRichPresenceInfo(ulong friendId, byte[]? kvBytes)
        {
            try
            {
                if (friendId == 0) return;
                ulong lobby = ParseConnectLobbyId(kvBytes);
                SetFriendLobby(friendId, lobby, "richpresence_info");
            }
            catch { }
        }
        internal static ulong ParseConnectLobbyId(byte[]? blob)
        {
            if (blob == null || blob.Length == 0) return 0;
            try
            {
                var kv = new KeyValue();
                using (var ms = new MemoryStream(blob))
                {
                    if (!kv.TryReadAsBinary(ms)) return 0;
                }
                return FindConnectLobby(kv);
            }
            catch { return 0; }
        }
        private static ulong FindConnectLobby(KeyValue kv)
        {
            if (kv == null) return 0;
            try
            {
                if (!string.IsNullOrEmpty(kv.Name) && kv.Name.Equals("connect", StringComparison.OrdinalIgnoreCase)
                    && ulong.TryParse(kv.Value, out ulong id) && id != 0) return id;
                foreach (var child in kv.Children)
                {
                    ulong childLobby = FindConnectLobby(child);
                    if (childLobby != 0) return childLobby;
                }
            }
            catch { }
            return 0;
        }
        internal void RequestFriendRichPresenceIfDue()
        {
            try
            {
                if (!IsConnected || friends == null) return;
                int now = Environment.TickCount;
                if (unchecked(now - lastRichPresenceRequest) < 8000) return;
                lastRichPresenceRequest = now;
                var msg = new ClientMsgProtobuf<CMsgClientRichPresenceRequest>(EMsg.ClientRichPresenceRequest);
                try { msg.ProtoHeader.routing_appid = RainWorldAppId; } catch { }
                int count = friends.GetFriendCount();
                const EClientPersonaStateFlag flags =
                    EClientPersonaStateFlag.PlayerName | EClientPersonaStateFlag.Presence |
                    EClientPersonaStateFlag.GameExtraInfo | EClientPersonaStateFlag.GameDataBlob |
                    EClientPersonaStateFlag.RichPresence | EClientPersonaStateFlag.Status;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var id = friends.GetFriendByIndex(i);
                        if (id == null) continue;
                        ulong raw = id.ConvertToUInt64();
                        if (raw == 0) continue;
                        msg.Body.steamid_request.Add(raw);
                        friends.RequestFriendInfo(id, flags);
                    }
                    catch { }
                }
                if (msg.Body.steamid_request.Count > 0)
                {
                    client.Send(msg);
                    if (rpLogCount < 30) UnityEngine.Debug.Log("[AndroidExtras] richpresence request n=" + msg.Body.steamid_request.Count);
                }
            }
            catch { }
        }
        internal void CollectFriendLobbyIds(Dictionary<ulong, ulong> dest)
        {
            try
            {
                int now = Environment.TickCount;
                var stale = new List<ulong>();
                foreach (var kv in friendLobbyIds)
                {
                    int seen = 0; friendLobbySeen.TryGetValue(kv.Key, out seen);
                    if (seen == 0 || unchecked(now - seen) > 60000)
                    {
                        stale.Add(kv.Key);
                        if (rpLogCount++ < 60) UnityEngine.Debug.Log("[AndroidExtras] friend lobby expire friend=" + kv.Key);
                        continue;
                    }
                    dest[kv.Key] = kv.Value;
                }
                for (int i = 0; i < stale.Count; i++)
                {
                    friendLobbyIds.Remove(stale[i]);
                    friendLobbySeen.Remove(stale[i]);
                }
            }
            catch { }
        }
        internal void SetRichPresenceConnect(ulong lobbyId)
        {
            try
            {
                if (!IsConnected || friends == null) return;
                var root = new KeyValue("");
                if (lobbyId != 0) root["connect"] = new KeyValue(null, lobbyId.ToString());
                byte[] blob;
                using (var ms = new MemoryStream())
                {
                    root.SaveToStream(ms, true);
                    blob = ms.ToArray();
                }
                var msg = new ClientMsgProtobuf<CMsgClientRichPresenceUpload>(EMsg.ClientRichPresenceUpload);
                msg.Body.rich_presence_kv = blob;
                int count = friends.GetFriendCount();
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var fid = friends.GetFriendByIndex(i);
                        ulong raw = fid != null ? fid.ConvertToUInt64() : 0;
                        if (raw != 0 && raw != SteamAccountId) msg.Body.steamid_broadcast.Add(raw);
                    }
                    catch { }
                }
                client.Send(msg);
                UnityEngine.Debug.Log("[AndroidExtras] richpresence upload lobby=" + lobbyId);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] richpresence upload fail: " + e.GetType().Name + ": " + e.Message);
            }
        }
#endif
        internal void CollectFriendNames(System.Collections.Generic.ICollection<string> names)
        {
            try
            {
                if (!IsConnected || friends == null) return;
                int count = friends.GetFriendCount();
                for (int i = 0; i < count; i++)
                {
                    var id = friends.GetFriendByIndex(i);
                    if (friends.GetFriendRelationship(id) != EFriendRelationship.Friend) continue;
                    string n = friends.GetFriendPersonaName(id);
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
            }
            catch { }
        }
        internal void RequestFriendInfo(ulong id)
        {
            try { friends?.RequestFriendInfo(new SteamID(id)); } catch { }
        }
        internal byte[]? AvatarHashOf(ulong id)
        {
            try { return friends?.GetFriendAvatar(new SteamID(id)); } catch { return null; }
        }
        internal Task<SteamFriends.ProfileInfoCallback> RequestProfileInfoAsync(ulong id)
        {
            if (friends == null) throw new InvalidOperationException("Steam friends handler unavailable.");
            return friends.RequestProfileInfo(new SteamID(id)).ToTask();
        }

        internal void Pump()
        {
            ICallbackMsg? callback;
            while (Volatile.Read(ref disposed) == 0 && (callback = client.GetCallback(freeLast: true)) != null)
            {
                if (callback is SteamClient.DisconnectedCallback disc)
                {
                    UnityEngine.Debug.Log("[java-ws] session disconnected: userInitiated=" + disc.UserInitiated);
                    Dispose();
                }
                else if (callback is SteamUser.LoggedOffCallback off)
                {
                    UnityEngine.Debug.Log("[java-ws] session logged off: result=" + off.Result);
                    Dispose();
                }
                else if (callback is SteamFriends.PersonaStateCallback personaState)
                    OnPersonaState(personaState);
                else if (callback is SteamFriends.ChatInviteCallback chatInvite)
                    SteamInviteService.OnChatInvite(this, chatInvite);
                else if (callback is SteamFriends.FriendMsgCallback friendMsg)
                    FriendChatSteam.OnIncoming(this, friendMsg);
                else if (callback is SteamFriends.FriendMsgEchoCallback friendEcho)
                    FriendChatSteam.OnEcho(friendEcho);
                else if (callback is SteamFriends.FriendMsgHistoryCallback friendHist)
                    FriendChatSteam.OnHistory(this, friendHist);
                else if (callback is SteamFriends.FriendsListCallback friendsList)
                    OnFriendsList(friendsList);
                else if (callback is SteamFriends.FriendAddedCallback friendAdded)
                    OnFriendAdded(friendAdded);
            }
        }

        // ============ 好友列表 / 邀请 ============
        internal sealed class SteamFriendInfo
        {
            internal ulong Id;
            internal string Name = "";
            internal EPersonaState State;
            internal uint AppId;
        }

        private int personaLogged;
        private int personaAcceptedLogged;

        private sealed class PersonaSnapshot
        {
            internal string Name = "";
            internal uint State;
            internal uint AppId;
            internal bool HasStatus;
        }

        private void OnPersonaState(SteamFriends.PersonaStateCallback callback)
        {
            try
            {
                ulong id = callback.FriendID.ConvertToUInt64();
                if (id == 0) return;
                try { if (!string.IsNullOrEmpty(callback.Name)) FriendRequestStore.OnPersona(id, callback.Name); } catch { }
                try { SteamProfileStore.OnPersona(id, callback.Name, callback.AvatarHash, false); } catch { }
                try { MetPlayerStore.OnPersona(id, callback.Name); } catch { }
                if (!persona.TryGetValue(id, out var snap))
                {
                    snap = new PersonaSnapshot();
                    persona[id] = snap;
                }
                if (!string.IsNullOrEmpty(callback.Name)) snap.Name = callback.Name;
                // 只有带 Status 位的才是真实状态；登录时那批 flags=0 的空壳必须忽略，
                // 否则会把已知的 Online 擦成 Offline。
                // 有些响应里 flags 不带 Status 位但 state/app 是有效值（非离线），也接受
                bool hasStatus = (callback.StatusFlags & EClientPersonaStateFlag.Status) != 0
                                 || callback.State != EPersonaState.Offline
                                 || callback.GameAppID != 0;
                if (personaLogged < 20)
                {
                    personaLogged++;
                    UnityEngine.Debug.Log("[AndroidExtras] persona: " + callback.Name + " state=" + callback.State
                        + " app=" + callback.GameAppID + " flags=" + callback.StatusFlags + " accepted=" + hasStatus);
                }
                else if (hasStatus && personaAcceptedLogged < 10)
                {
                    personaAcceptedLogged++;
                    UnityEngine.Debug.Log("[AndroidExtras] persona ok: " + callback.Name + " state=" + callback.State
                        + " app=" + callback.GameAppID + " flags=" + callback.StatusFlags);
                }
                if (hasStatus)
                {
                    snap.State = (uint)callback.State;
                    snap.AppId = callback.GameAppID;
                    snap.HasStatus = true;
                }
                try
                {
                    if (callback.GameDataBlob != null && callback.GameDataBlob.Length > 0)
                    {
                        ulong rpLobby = ParseConnectLobbyId(callback.GameDataBlob);
                        if (rpLobby != 0) friendLobbyIds[id] = rpLobby;
                    }
                }
                catch { }
            }
            catch { }
        }

        private void OnFriendsList(SteamFriends.FriendsListCallback cb)
        {
            try { FriendRequestStore.SyncFromFriendsList(cb); } catch { }
            try
            {
                foreach (var req in FriendRequestStore.PendingNeedingName())
                {
                    friends?.RequestFriendInfo(new SteamID((ulong)req.SteamId));
                }
            }
            catch { }
        }

        private void OnFriendAdded(SteamFriends.FriendAddedCallback cb)
        {
            try
            {
                ulong id = cb.SteamID != null ? cb.SteamID.ConvertToUInt64() : 0;
                UnityEngine.Debug.Log("[AndroidExtras] friend added: id=" + id + " result=" + cb.Result + " name=" + cb.PersonaName);
                if (id == 0) return;
                SteamProfileStore.OnFriendAdded(id, cb.Result);
                if (cb.Result == EResult.OK)
                {
                    if (!string.IsNullOrEmpty(cb.PersonaName)) SteamProfileStore.CacheName(id, cb.PersonaName);
                    FriendRequestStore.Mark(id, 1);
                }
            }
            catch { }
        }

        internal void FriendSnapshot(ulong id, out EPersonaState state, out uint appId)
        {
            state = EPersonaState.Offline;
            appId = 0;
            try
            {
                if (persona.TryGetValue(id, out var snap))
                {
                    state = (EPersonaState)snap.State;
                    appId = snap.AppId;
                }
            }
            catch { }
        }

        /// <summary>逐个请求好友状态（150ms 间隔，批量请求 Steam 只回一部分）。</summary>
        internal async Task RefreshFriendStatesAsync(CancellationToken token, bool force = false, float totalSeconds = 0f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (!IsConnected || friends == null) return;
                const EClientPersonaStateFlag flags =
                    EClientPersonaStateFlag.PlayerName |
                    EClientPersonaStateFlag.Presence |
                    EClientPersonaStateFlag.GameExtraInfo |
                    EClientPersonaStateFlag.GameDataBlob |
                    EClientPersonaStateFlag.RichPresence |
                    EClientPersonaStateFlag.LastSeen;
                int count = friends.GetFriendCount();
                for (int i = 0; i < count && !token.IsCancellationRequested; i++)
                {
                    // 超出等待窗口就不再发新请求，剩下时间继续收包
                    if (totalSeconds > 0f && sw.Elapsed.TotalSeconds >= totalSeconds) break;
                    try
                    {
                        var id = friends.GetFriendByIndex(i);
                        bool known = !force && persona.TryGetValue(id.ConvertToUInt64(), out var snap) && snap.HasStatus;
                        if (!known) friends.RequestFriendInfo(id, flags);
                    }
                    catch { }
                    try { await Task.Delay(80, token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { break; }
                }
                // 把等待窗口填满：持续收包直到满 totalSeconds（而不是提前结束）
                if (totalSeconds > 0f)
                {
                    double remainMs = totalSeconds * 1000.0 - sw.Elapsed.TotalMilliseconds;
                    if (remainMs > 0)
                    {
                        try { await Task.Delay((int)remainMs, token).ConfigureAwait(false); }
                        catch (OperationCanceledException) { }
                    }
                }
                else
                {
                    try { await Task.Delay(1200).ConfigureAwait(false); } catch { }
                }
                int accepted = 0;
                foreach (var kv in persona) if (kv.Value.HasStatus) accepted++;
                UnityEngine.Debug.Log("[AndroidExtras] steam friends refreshed: " + GetOnlineFriends().Count + "/" + count
                                      + " online, persona=" + accepted + ", waited=" + (int)sw.ElapsedMilliseconds + "ms");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] steam friends refresh: " + e.Message);
            }
        }

        internal int FriendCount()
        {
            try { return friends?.GetFriendCount() ?? 0; } catch { return 0; }
        }

        /// <summary>取在线好友（离线的不返回）；正在玩雨世界的排最前。</summary>
        internal List<SteamFriendInfo> GetOnlineFriends() => GetFriendsListCore(false);
        /// <summary>初始 + 刷新得到的在线好友并集（之后离线的好友仍保留，State=Offline）。</summary>
        internal List<SteamFriendInfo> GetFriendsUnion() => GetFriendsListCore(true);
        private List<SteamFriendInfo> GetFriendsListCore(bool union)
        {
            var list = new List<SteamFriendInfo>();
            try
            {
                if (!IsConnected || friends == null) return list;
                int count = friends.GetFriendCount();
                for (int i = 0; i < count; i++)
                {
                    var id = friends.GetFriendByIndex(i);
                    ulong raw = id.ConvertToUInt64();
                    string name = "";
                    EPersonaState state = EPersonaState.Offline;
                    uint appId = 0;
                    try { name = friends.GetFriendPersonaName(id) ?? ""; } catch { }
                    try { state = friends.GetFriendPersonaState(id); } catch { }
                    try
                    {
                        var played = friends.GetFriendGamePlayed(id);
                        if (played != null) appId = played.AppID;
                    }
                    catch { }
                    if (persona.TryGetValue(raw, out var snap) && snap.HasStatus)
                    {
                        state = (EPersonaState)snap.State;
                        appId = snap.AppId;
                        if (!string.IsNullOrEmpty(snap.Name)) name = snap.Name;
                    }
                    if (state == EPersonaState.Offline)
                    {
                        if (!union || !everOnline.Contains(raw)) continue;
                    }
                    else everOnline.Add(raw);
                    if (string.IsNullOrEmpty(name)) name = raw.ToString();
                    list.Add(new SteamFriendInfo { Id = raw, Name = name, State = state, AppId = appId });
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] steam friends list: " + e.Message);
            }
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append("[AndroidExtras] steam friends: total=").Append(friends?.GetFriendCount() ?? 0)
                  .Append(" online=").Append(list.Count);
                int dumped = 0;
                int fcount = friends?.GetFriendCount() ?? 0;
                for (int i = 0; i < fcount && dumped < 5; i++)
                {
                    try
                    {
                        var fid = friends.GetFriendByIndex(i);
                        sb.Append(" | ").Append(friends.GetFriendPersonaName(fid))
                          .Append(':').Append(friends.GetFriendPersonaState(fid))
                          .Append(":app").Append(friends.GetFriendGamePlayed(fid)?.AppID ?? 0);
                        dumped++;
                    }
                    catch { }
                }
                UnityEngine.Debug.Log(sb.ToString());
            }
            catch { }
            list.Sort((a, b) =>
            {
                int ka = a.AppId == RainWorldAppId ? 0 : 1;
                int kb = b.AppId == RainWorldAppId ? 0 : 1;
                if (ka != kb) return ka - kb;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// <summary>把好友邀请到自己当前所在的 Steam 大厅（对方点提示即可直接加入）。</summary>
        internal bool InviteToLobby(ulong lobbyId, ulong targetSteamId)
        {
            try
            {
                if (!IsConnected || lobbyId == 0 || targetSteamId == 0) return false;
                matchmaking.InviteToLobby(RainWorldAppId, new SteamID(lobbyId), new SteamID(targetSteamId));
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] steam invite: " + e.Message);
                return false;
            }
        }

        internal Task<SteamNetworking.NetworkingCertificateCallback> RequestNetworkCertificateAsync(
            byte[] publicKey, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!IsConnected || client.GetHandler<SteamNetworking>() is not SteamNetworking networking)
                throw new SteamLobbyProbe.SteamConnectionClosedException();

            var job = networking.RequestNetworkingCertificate(RainWorldAppId, publicKey);
            return SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam networking certificate request", token);
        }

        internal async Task<SteamLobbySummary[]> GetRoomsAsync(string version, CancellationToken token,
            Func<ulong, bool>? isTrustedOwner = null)
        {
            token.ThrowIfCancellationRequested();
            if (!IsConnected)
                throw new SteamLobbyProbe.SteamConnectionClosedException();

            var filters = new List<SteamMatchmaking.Lobby.Filter>
            {
                new SteamMatchmaking.Lobby.DistanceFilter(ELobbyDistanceFilter.Worldwide),
                new SteamMatchmaking.Lobby.StringFilter("client", ELobbyComparison.Equal, "Meadow_" + version),
            };

            var job = matchmaking.GetLobbyList(RainWorldAppId, filters)
                ?? throw new SteamLobbyProbe.SteamConnectionClosedException();
            var list = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby query", token).ConfigureAwait(false);
            if (list.Result != EResult.OK)
                throw new SteamLobbyProbe.SteamResultException("Steam lobby query", list.Result);
            if (list.Lobbies == null) return Array.Empty<SteamLobbySummary>();

            using var pinLookup = CancellationTokenSource.CreateLinkedTokenSource(token);
            pinLookup.CancelAfter(TimeSpan.FromSeconds(5));
            using var pinLookupSlots = new SemaphoreSlim(8);
            var rooms = await Task.WhenAll(list.Lobbies.Select(room =>
                    SummarizeRoomAsync(room, isTrustedOwner, pinLookupSlots, pinLookup.Token)))
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return rooms;
        }

        private async Task<SteamLobbySummary> SummarizeRoomAsync(SteamMatchmaking.Lobby room, Func<ulong, bool>? isTrustedOwner,
            SemaphoreSlim pinLookupSlots, CancellationToken token)
        {
            ulong lobbyId = room.SteamID.ConvertToUInt64();
            var summary = new SteamLobbySummary(lobbyId, room.Metadata, room.NumMembers, room.MaxMembers, false,
                room.OwnerSteamID is SteamID roomOwner ? roomOwner.ConvertToUInt64() : 0UL);
            if (isTrustedOwner == null || !room.Metadata.TryGetValue(SteamLobbySummary.PinnedKey, out var pinValue)
                || !bool.TryParse(pinValue, out bool pinRequested) || !pinRequested) return summary;

            // Steam's list response can omit the owner or carry a cached owner. Confirm both fields.
            try
            {
                await pinLookupSlots.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var job = matchmaking.GetLobbyData(RainWorldAppId, room.SteamID);
                    if (job == null) return summary;
                    var details = (await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam pinned lobby lookup", token)
                        .ConfigureAwait(false)).Lobby;
                    if (details == null || details.SteamID.ConvertToUInt64() != lobbyId) return summary;
                    bool trustedOwner = details.OwnerSteamID is SteamID owner
                        && isTrustedOwner(owner.ConvertToUInt64());
                    ulong detailOwnerId = details.OwnerSteamID is SteamID detailOwner ? detailOwner.ConvertToUInt64() : 0UL;
                    return new SteamLobbySummary(lobbyId, details.Metadata, details.NumMembers, details.MaxMembers, trustedOwner, detailOwnerId);
                }
                finally
                {
                    pinLookupSlots.Release();
                }
            }
            catch (OperationCanceledException)
            {
                return summary;
            }
            catch (Exception)
            {
                return summary;
            }
        }

#if MEADOW_STEAM_GAMEPLAY
        internal SteamP2PSignaling Signaling => client.GetHandler<SteamP2PSignaling>()!;
        internal SteamLobbyChat Chat => client.GetHandler<SteamLobbyChat>()!;

        internal SteamMatchmaking.Lobby? CachedRoom(ulong roomId) =>
            matchmaking.GetLobby(RainWorldAppId, new SteamID(roomId));

        internal string? PersonaName => client.GetHandler<SteamFriends>()?.GetPersonaName();

        internal async Task<string> WaitForPersonaNameAsync(CancellationToken token)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                while (IsConnected)
                {
                    wait.Token.ThrowIfCancellationRequested();
                    if (PersonaName is string name && !string.IsNullOrWhiteSpace(name))
                        return name;

                    await Task.Delay(100, wait.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new InvalidOperationException("Steam did not return your profile name. Please try again.");
            }

            throw new SteamLobbyProbe.SteamConnectionClosedException();
        }

        internal async Task<SteamMatchmaking.Lobby> CreateRoomAsync(ELobbyType type, int maxPlayers,
            IReadOnlyDictionary<string, string> metadata, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!IsConnected)
                throw new SteamLobbyProbe.SteamConnectionClosedException();
            var job = matchmaking.CreateLobby(RainWorldAppId, type, maxPlayers, metadata: metadata)
                ?? throw new SteamLobbyProbe.SteamConnectionClosedException();
            SteamMatchmaking.CreateLobbyCallback created;
            try
            {
                created = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby creation", token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is OperationCanceledException or SteamLobbyProbe.ReplyTimeoutException)
            {
                // Closing the session also cleans up a lobby whose creation reply arrived late.
                Dispose();
                throw;
            }

            if (created.Result != EResult.OK)
                throw new SteamLobbyProbe.SteamResultException("Steam lobby creation", created.Result);
            if (created.LobbySteamID is not SteamID id || id.ConvertToUInt64() == 0)
            {
                Dispose();
                throw new InvalidOperationException("Steam did not return the new lobby ID.");
            }

            ulong room = id.ConvertToUInt64();
            var lobby = CachedRoom(room);
            if (!token.IsCancellationRequested && lobby?.OwnerSteamID is SteamID owner && owner.ConvertToUInt64() == SteamAccountId)
                return lobby;
            LeaveRoom(room);
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Steam did not confirm this account as the new lobby owner.");
        }

        internal async Task<SteamMatchmaking.Lobby> JoinRoomAsync(ulong roomId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var job = matchmaking.JoinLobby(RainWorldAppId, new SteamID(roomId))
                ?? throw new SteamLobbyProbe.SteamConnectionClosedException();
            try
            {
                var joined = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby join", token).ConfigureAwait(false);
                if (joined.ChatRoomEnterResponse != EChatRoomEnterResponse.Success || joined.Lobby == null)
                    throw new InvalidOperationException("Steam lobby join returned " + joined.ChatRoomEnterResponse + ".");
                return joined.Lobby;
            }
            catch (OperationCanceledException)
            {
                // The membership reply can arrive after a cancelled join.
                Dispose();
                throw;
            }
            catch (SteamLobbyProbe.ReplyTimeoutException)
            {
                Dispose();
                throw;
            }
        }

        internal async Task<T?> ReadTextFilterSettingAsync<TRequest, T>(string method, TRequest request,
            CancellationToken token) where TRequest : ProtoBuf.IExtensible, new() where T : class, ProtoBuf.IExtensible, new()
        {
            var messages = client.GetHandler<SteamUnifiedMessages>();
            if (!IsConnected || messages == null) return null;
            var job = messages.SendMessage(method, request);
            var reply = await SteamLobbyProbe.WaitForReply(job.ToTask(), method, token).ConfigureAwait(false);
            return reply.Result == EResult.OK ? reply.GetDeserializedResponse<T>() : null;
        }

        internal async Task UpdateRoomCampaignAsync(ulong roomId, string campaign, CancellationToken token)
        {
            var room = CachedRoom(roomId);
            if (!IsConnected || room?.OwnerSteamID?.ConvertToUInt64() != SteamAccountId) return;
            var metadata = room.Metadata.ToDictionary(entry => entry.Key, entry => entry.Value);
            if (metadata.TryGetValue(MatchmakingManager.CAMPAIGN_KEY, out var previous) && previous == campaign) return;
            metadata[MatchmakingManager.CAMPAIGN_KEY] = campaign;

            token.ThrowIfCancellationRequested();
            var job = matchmaking.SetLobbyData(RainWorldAppId, room.SteamID, room.LobbyType, room.MaxMembers, room.LobbyFlags, metadata);
            var result = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby campaign update", token).ConfigureAwait(false);
            if (result.Result != EResult.OK)
                throw new SteamLobbyProbe.SteamResultException("Steam lobby campaign update", result.Result);
        }

        internal void LeaveRoom(ulong roomId)
        {
            if (IsConnected)
                matchmaking.LeaveLobby(RainWorldAppId, new SteamID(roomId));
        }
#endif

#if !MEADOW_STEAM_GAMEPLAY
        internal async Task<SteamLobbyJoinResult> TestJoinAsync(ulong roomId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!IsConnected)
                throw new SteamLobbyProbe.SteamConnectionClosedException();

            var id = new SteamID(roomId);
            var job = matchmaking.JoinLobby(RainWorldAppId, id)
                ?? throw new SteamLobbyProbe.SteamConnectionClosedException();
            try
            {
                var joined = await SteamLobbyProbe.WaitForReply(job.ToTask(), "Steam lobby join", token).ConfigureAwait(false);
                var result = new SteamLobbyJoinResult(joined.ChatRoomEnterResponse, joined.Lobby?.NumMembers ?? 0);
                if (!result.Success)
                    return result;

                var leave = matchmaking.LeaveLobby(RainWorldAppId, id)
                    ?? throw new SteamLobbyProbe.SteamConnectionClosedException();
                var response = await SteamLobbyProbe.WaitForReply(leave.ToTask(), "Steam lobby leave", token).ConfigureAwait(false);
                if (response.Result != EResult.OK)
                    throw new SteamLobbyProbe.SteamResultException("Steam lobby leave", response.Result);
                return result;
            }
            catch
            {
                // A late successful join must not leave the test account occupying a room.
                Dispose();
                throw;
            }
        }

#endif

        public void Dispose()
        {
            if (ReferenceEquals(Latest, this)) Latest = null;
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                TakeLoginTicket();
                client.Disconnect();
            }
        }
    }

#if MEADOW_STEAM_GAMEPLAY
    internal sealed class SteamP2PSignaling : ClientMsgHandler
    {
        private readonly Queue<(ulong peer, byte[] data)> incoming = new();

        internal bool Next(out (ulong peer, byte[] data) signal)
        {
            lock (incoming)
            {
                if (incoming.Count == 0) { signal = default; return false; }
                signal = incoming.Dequeue();
                return true;
            }
        }

        internal void Reset()
        {
            lock (incoming) incoming.Clear();
        }

        internal void Send(ulong peer, byte[] rendezvous)
        {
            ulong self = Client.SteamID?.ConvertToUInt64() ?? 0;
            if (self == 0 || peer == 0 || self == peer) return;
            var message = new ClientMsgProtobuf<CMsgClientP2PConnectionInfo>(EMsg.ClientP2PConnectionInfo);
            message.Body.steam_id_src = self;
            message.Body.steam_id_dest = peer;
            message.Body.app_id = SteamLobbySession.RainWorldAppId;
            message.Body.rendezvous = rendezvous;
            Client.Send(message);
        }

        public override void HandleMsg(IPacketMsg packet)
        {
            if (packet.MsgType != EMsg.ClientP2PConnectionInfo || !packet.IsProto) return;
            var body = new ClientMsgProtobuf<CMsgClientP2PConnectionInfo>(packet).Body;
            ulong self = Client.SteamID?.ConvertToUInt64() ?? 0;
            if (RejectionReason(self, body) != null) return;
            lock (incoming)
            {
                if (incoming.Count < 128)
                    incoming.Enqueue((body.steam_id_src, body.rendezvous!));
            }
        }

        internal static string? RejectionReason(ulong self, CMsgClientP2PConnectionInfo body)
        {
            if (self == 0) return "no self id";
            if (body.steam_id_dest != 0 && body.steam_id_dest != self) return "not addressed to us";
            if (body.steam_id_src == 0) return "no source";
            if (body.steam_id_src == self) return "from self";
            if (body.app_id != SteamLobbySession.RainWorldAppId) return "wrong app id";
            if (body.rendezvous is not { Length: > 0 and <= 8192 }) return "bad rendezvous size";

            try
            {
                using var encoded = new MemoryStream(body.rendezvous, writable: false);
                var rendezvous = ProtoBuf.Serializer.Deserialize<RendezvousIdentities>(encoded);
                if (rendezvous.From != SteamIdentity(body.steam_id_src))
                    return "rendezvous source does not match Steam";
                if (!string.IsNullOrEmpty(rendezvous.To))
                    return rendezvous.To == SteamIdentity(self) ? null : "rendezvous targets another identity";

                // Steam CM can omit its recipient field when forwarding. If the peer also
                // omits the identity, only let Valve match an existing connection by ID.
                return body.steam_id_dest != 0 || rendezvous.ConnectionId != 0
                    ? null : "rendezvous has no recipient";
            }
            catch (Exception error) when (error is ProtoException or IOException or OverflowException)
            {
                return "malformed rendezvous";
            }
        }

        private static string SteamIdentity(ulong id) => "steamid:" + id.ToString(CultureInfo.InvariantCulture);

        [ProtoContract]
        private sealed class RendezvousIdentities
        {
            [ProtoMember(1, DataFormat = DataFormat.FixedSize)] public uint ConnectionId { get; set; }
            [ProtoMember(8)] public string? From { get; set; }
            [ProtoMember(10)] public string? To { get; set; }
        }
    }
#endif

#if !MEADOW_STEAM_GAMEPLAY
    internal readonly struct SteamLobbyJoinResult
    {
        internal readonly EChatRoomEnterResponse Response;
        internal readonly int Members;
        internal bool Success => Response == EChatRoomEnterResponse.Success;

        internal SteamLobbyJoinResult(EChatRoomEnterResponse response, int members)
        {
            Response = response;
            Members = members;
        }
    }

#endif

    internal readonly struct SteamLobbySummary
    {
        internal const string PinnedKey = "pinned";
        internal readonly ulong Id;
        internal readonly string Name;
        internal readonly string Mode;
        internal readonly int Players;
        internal readonly int Capacity;
        internal readonly bool HasPassword;
        internal readonly string RequiredMods;
        internal readonly string BannedMods;
        internal readonly string Campaign;
        internal readonly string WhitelistMods;
        internal readonly bool Pinned;
        internal readonly ulong OwnerSteamId;

        internal SteamLobbySummary(ulong id, IReadOnlyDictionary<string, string> metadata, int players, int capacity, bool trustedOwner = false, ulong ownerSteamId = 0)
        {
            Id = id;
            Name = ReadLabel(metadata, "name", "Unnamed lobby");
            Mode = ReadLabel(metadata, "mode", "Unknown mode");
            Players = players;
            Capacity = capacity;
            HasPassword = ReadBoolean(metadata, "password");
            RequiredMods = Read(metadata, "mods");
            BannedMods = Read(metadata, "banned_mods");
            Campaign = ReadLabel(metadata, "campaign", "");
            WhitelistMods = Read(metadata, "whitelistmods");
            Pinned = trustedOwner && ReadBoolean(metadata, PinnedKey);
            OwnerSteamId = ownerSteamId;
        }

        private static string Read(IReadOnlyDictionary<string, string> metadata, string key)
            => metadata.TryGetValue(key, out var value) ? value ?? "" : "";

        private static bool ReadBoolean(IReadOnlyDictionary<string, string> metadata, string key)
            => bool.TryParse(Read(metadata, key), out var value) && value;

        private static string ReadLabel(IReadOnlyDictionary<string, string> metadata, string key, string fallback)
        {
            var label = new string(Read(metadata, key).Where(character => !char.IsControl(character)
                && character != '\u2028' && character != '\u2029').Take(160).ToArray()).Trim();
            return label.Length == 0 ? fallback : label;
        }
    }
}
#endif

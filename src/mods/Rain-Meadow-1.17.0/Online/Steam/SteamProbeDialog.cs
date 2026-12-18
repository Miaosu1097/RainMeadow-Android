#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Logging;
using Menu.Remix.MixedUI;
using Menu;
using Newtonsoft.Json.Linq;
using QRCoder;
using SteamKit2.Authentication;
using SteamKit2.Discovery;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    internal sealed class SteamProbeDialog : Dialog
    {
        // 443 WebSocket CM：27017 的 TCP 在国内被干扰（能连上但收不到握手包）
        private const string DirectoryUrl =
            "https://api.steampowered.com/ISteamDirectory/GetCMListForConnect/v1/?cellid=0&cmtype=websockets&maxcount=8";
        // 目录接口时常超时/500；cm0~cm4 早就废了（403 / DNS 无解析），
        // 改用实测可用的 steamserver.net 主机名（这些主机的 443 都提供 wss://…/cmsocket/）
        private static readonly string[] FallbackHosts =
        {
            "cmp1-hkg1.steamserver.net",
            "cmp2-hkg1.steamserver.net",
            "cmp3-hkg1.steamserver.net",
            "cmp1-vie1.steamserver.net",
            "cmp2-vie1.steamserver.net",
            "cmp1-fra1.steamserver.net",
            "cmp2-fra1.steamserver.net",
            "cmp1-fra2.steamserver.net",
            "cmp1-tyo3.steamserver.net",
            "cmp2-tyo3.steamserver.net",
            "cmp1-ord1.steamserver.net",
            "cmp2-ord1.steamserver.net",
            "cmp1-atl3.steamserver.net",
            "cmp2-atl3.steamserver.net",
            "cmp1-sea1.steamserver.net",
            "cmp2-sea1.steamserver.net",
            "cmp2-seo1.steamserver.net",
        };
        private int lookupAttempts;

        private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("Rain Meadow Steam");

        // 诊断用：把 SteamKit2 内部的 WebSocket/握手日志转进 BepInEx，
        // 否则连接异常只会被它自己吞掉（我们只能拿到外层的 InvalidOperationException）。
        static SteamProbeDialog()
        {
            try
            {
                SteamKit2.DebugLog.Enabled = true;
                SteamKit2.DebugLog.AddListener((category, message) =>
                    Log.LogInfo("[SK] " + category + ": " + message));
                AndroidJavaSteamConn.Install();
            }
            catch { }
        }
        private readonly Action<SteamLobbySession> onSignedIn;
        private readonly SimpleButton? accountButton;
        private readonly SimpleButton? passwordButton;
        private readonly SimpleButton? signInButton;
        private readonly SimpleButton? guardButton;
        private readonly MenuLabel statusLabel;
        private readonly MenuLabel protocolLabel;
        private readonly SteamCredentialInput? credentialInput;
        private readonly CancellationTokenSource lifetime = new();
        private AuthSessionDetails? pendingCredentials;
        private SteamLoginTicket? pendingSavedLogin;
        private bool busy;
        // 双协议 / 重试相关
        private bool attemptUseWebSocket;
        private bool secondProtocolTried;
        private SteamLoginTicket? savedTicketForRetry;
        private AuthSessionDetails? credentialsForRetry;
        private bool autoRetryAvailable;
        private readonly string atlasName = "RainMeadowSteamQR_" + Guid.NewGuid().ToString("N");
        private readonly Vector2 qrCenter;
        private UnityWebRequest? directory;
        private UnityWebRequestAsyncOperation? lookup;
        private volatile string status = "";
        private volatile string? challenge;
        private string? displayedChallenge;
        private Texture2D? texture;
        private FSprite? qrSprite;
        private bool atlasLoaded;

        internal SteamProbeDialog(ProcessManager manager, bool useCredentials,
            Action<SteamLobbySession> onSignedIn, SteamLoginTicket? savedLogin = null)
            : base("", new Vector2(600f, 440f), manager)
        {
            this.onSignedIn = onSignedIn;
            attemptUseWebSocket = SteamServerDirectory.PreferredWebSocket;
            SteamServerDirectory.ProtocolOverride = attemptUseWebSocket;
            qrCenter = new Vector2(pos.x + size.x / 2f, pos.y + 198f);
            AddLabel(useCredentials ? "Steam sign-in" : "Steam QR sign-in", size.x / 2f, 395f, big: true);
            statusLabel = AddLabel("", size.x / 2f, useCredentials ? 135f : 355f);
            protocolLabel = AddLabel("", size.x / 2f, useCredentials ? 162f : 380f);

            var close = AddButton("Close", "CLOSE", useCredentials ? 430f : 240f, 26f, 120f);
            selectedObject = close;

            if (useCredentials)
            {
                credentialInput = new SteamCredentialInput(SetStatus, lifetime.Token);
                AddLabel("Steam account name", 132f, 317f);
                accountButton = AddButton("Enter account name", "ACCOUNT", 235f, 300f, 310f);
                AddLabel("Password", 132f, 250f);
                passwordButton = AddButton("Enter password", "PASSWORD", 235f, 233f, 310f);
                guardButton = AddButton("Enter Steam Guard code", "GUARD", 190f, 75f, 220f);
                signInButton = AddButton("Sign in", "SIGN_IN", 50f, 26f, 120f);
                signInButton.buttonBehav.greyedOut = true;
                guardButton.buttonBehav.greyedOut = true;
                selectedObject = accountButton;
                status = "Enter your account name and password to sign in.";
            }
            if (!useCredentials || savedLogin != null)
            {
                pendingSavedLogin = savedLogin;
                StartLookup();
            }
            statusLabel.text = AndroidTranslations.T(status);
            try
            {
                string tip = FunTips.Pick();
                if (!string.IsNullOrEmpty(tip))
                {
                    float tipY = useCredentials ? 364f : 70f;
                    var tipLabel = new MenuLabel(this, dialogPage, tip, pos + new Vector2(size.x / 2f, tipY), Vector2.zero, false);
                    tipLabel.label.alignment = FLabelAlignment.Center;
                    tipLabel.label.anchorX = 0.5f;
                    tipLabel.label.scale = useCredentials ? 1.0f : 0.88f;
                    tipLabel.label.color = new Color(0.72f, 0.72f, 0.78f);
                    dialogPage.subObjects.Add(tipLabel);
                }
            }
            catch { }
        }

        private MenuLabel AddLabel(string text, float x, float y, bool big = false)
        {
            var label = new MenuLabel(this, dialogPage, Translate(text),
                pos + new Vector2(x, y), Vector2.zero, big);
            dialogPage.subObjects.Add(label);
            return label;
        }

        private SimpleButton AddButton(string text, string signal, float x, float y, float width)
        {
            var button = new SimpleButton(this, dialogPage, Translate(text), signal,
                pos + new Vector2(x, y), new Vector2(width, 34f));
            dialogPage.subObjects.Add(button);
            dialogPage.selectables.Add(button);
            return button;
        }

        private void SetStatus(string text) => status = text;

        private void SetFailure(string text)
        {
            SetStatus(text);
            Log.LogWarning(text);
        }

        private void StartLookup()
        {
            busy = true;
            lifetime.CancelAfter(TimeSpan.FromMinutes(5));
            SetStatus(pendingSavedLogin != null
                ? "Restoring saved Steam sign-in…"
                : "Looking up Steam connection servers…");
            directory = UnityWebRequest.Get(SteamServerDirectory.UseWebSocketLogin ? DirectoryUrl : SteamServerDirectory.DirectoryUrlTcp);
            directory.timeout = 6;
            directory.redirectLimit = 0;
            lookup = directory.SendWebRequest();
        }

        public override void Update()
        {
            base.Update();

            if (lookup?.isDone == true)
                FinishLookup();

            var pendingChallenge = challenge;
            if (displayedChallenge != pendingChallenge)
            {
                ClearQr();
                displayedChallenge = pendingChallenge;
                if (displayedChallenge != null)
                {
                    try
                    {
                        DrawQr(displayedChallenge);
                    }
                    catch (Exception error)
                    {
                        SetFailure("Steam QR display failed (" + error.GetType().Name + ").");
                        ClearQr();
                    }
                }
            }

            if (credentialInput is SteamCredentialInput input)
            {
                input.Update();
                bool canEdit = !busy && !input.IsEditing && !lifetime.IsCancellationRequested;
                accountButton!.buttonBehav.greyedOut = !canEdit;
                passwordButton!.buttonBehav.greyedOut = !canEdit;
                if (autoRetryAvailable)
                {
                    // 自动登录（缓存 token）失败 → 按钮变为“重新尝试”并可直接点
                    signInButton!.buttonBehav.greyedOut = !canEdit;
                    var retryLabel = Translate("Retry");
                    if (signInButton.menuLabel.text != retryLabel) signInButton.menuLabel.text = retryLabel;
                }
                else
                {
                    signInButton!.buttonBehav.greyedOut = !canEdit || input.AccountName.Length == 0 || !input.HasPassword;
                    var signInLabel = Translate("Sign in");
                    if (signInButton.menuLabel.text != signInLabel) signInButton.menuLabel.text = signInLabel;
                }
                guardButton!.buttonBehav.greyedOut = !input.HasGuardRequest || input.IsEditing;
                var accountText = input.AccountName.Length == 0
                    ? Translate("Enter account name")
                    : LabelTest.TrimText(input.AccountName, 286f, false);
                var passwordText = input.HasPassword ? "********" : Translate("Enter password");
                if (accountButton.menuLabel.text != accountText)
                    accountButton.menuLabel.text = accountText;
                if (passwordButton.menuLabel.text != passwordText)
                    passwordButton.menuLabel.text = passwordText;
            }

                var protoText = Translate("Login protocol") + ": " + (attemptUseWebSocket ? "WebSocket (443)" : "TCP (27017)");
            if (protocolLabel.text != protoText) protocolLabel.text = protoText;
            if (statusLabel.text != AndroidTranslations.T(status))
                statusLabel.text = AndroidTranslations.T(status);
        }

        private void FinishLookup()
        {
            lookup = null;
            using var request = directory!;
            directory = null;
            bool ws = SteamServerDirectory.UseWebSocketLogin;
            var hosts = new List<string>();
            var tcpServers = new List<ServerRecord>();
            if (request.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    var available = JObject.Parse(request.downloadHandler.text)["response"]?["serverlist"] as JArray;
                    if (available != null)
                    {
                        foreach (var entry in available)
                        {
                            string? endpoint = (string?)entry["endpoint"];
                            if (string.IsNullOrEmpty(endpoint)) continue;
                            if (ws)
                            {
                                int colon = endpoint.LastIndexOf(':');
                                if (colon <= 0) continue;
                                string host = endpoint.Substring(0, colon);
                                if (!hosts.Contains(host)) hosts.Add(host);
                            }
                            else if (ServerRecord.TryCreateSocketServer(endpoint, out var rec) && rec != null)
                            {
                                tcpServers.Add(rec);
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    Log.LogWarning("Steam server lookup parse failed (" + error.GetType().Name + ").");
                }
            }
            else
            {
                Log.LogWarning("Steam server lookup failed (HTTP " + request.responseCode + "): " + request.error);
            }
            bool empty = ws ? hosts.Count == 0 : tcpServers.Count == 0;
            if (empty && lookupAttempts < 1)
            {
                lookupAttempts++;
                Log.LogWarning("Steam server lookup empty, retry " + lookupAttempts + "/2.");
                StartLookup();
                return;
            }
            try
            {
                if (ws)
                {
                    int before = hosts.Count;
                    foreach (var h in FallbackHosts) if (!hosts.Contains(h)) hosts.Add(h);
                    if (before == 0) Log.LogWarning("Steam server lookup empty, falling back to " + hosts.Count + " built-in hosts.");
                    var take = SteamServerDirectory.PreferNearby(hosts).Take(4).ToArray();
                    Log.LogInfo("Steam CM hosts (websocket/443): " + string.Join(", ", take));
                    RunSignIn(take.Select(ServerRecord.CreateWebSocketServer).ToArray(), lifetime.Token);
                }
                else
                {
                    if (tcpServers.Count == 0)
                    {
                        foreach (var ep in SteamServerDirectory.FallbackTcpEndpoints)
                            if (ServerRecord.TryCreateSocketServer(ep, out var rec) && rec != null) tcpServers.Add(rec);
                        Log.LogWarning("Steam server lookup empty, falling back to " + tcpServers.Count + " built-in TCP endpoints.");
                    }
                    var take = tcpServers.Take(4).ToArray();
                    Log.LogInfo("Steam CM endpoints (tcp): " + string.Join(", ", take.Select(s => s.EndPoint?.ToString() ?? "?").ToArray()));
                    RunSignIn(take, lifetime.Token);
                }
            }
            catch (Exception error)
            {
                FinishAttempt("Steam server lookup failed (" + error.GetType().Name + ").");
            }
        }

        // 诊断：Mono 的 TLS 到底能不能做 TLS1.2（UnityTls? 显式 SslProtocols.Tls12?）
        private static string ChainStr(Exception e)
        {
            var s = e.GetType().FullName + ": " + e.Message;
            for (var i = e.InnerException; i != null; i = i.InnerException)
                s += " || " + i.GetType().FullName + ": " + i.Message;
            return s;
        }

        private static async Task TlsProbeAsync(string[] hosts)
        {
            try
            {
                var fact = Type.GetType("Mono.Net.Security.MonoTlsProviderFactory, System");
                var gp = fact?.GetMethod("GetProvider", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                var prov = gp?.Invoke(null, null);
                var name = prov?.GetType().GetProperty("Name")?.GetValue(prov, null);
                var ut = Type.GetType("Mono.Unity.UnityTls, System");
                var sup = ut?.GetProperty("IsSupported", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null, null);
                Log.LogInfo("[TlsProbe] provider=" + (name ?? "?") + " unityTlsSupported=" + (sup ?? "?"));
            }
            catch (Exception e) { Log.LogWarning("[TlsProbe] provider info fail: " + ChainStr(e)); }

            foreach (var host in hosts.Take(2))
            {
                await Task.Run(() =>
                {
                    try
                    {
                        using var tcp = new System.Net.Sockets.TcpClient();
                        tcp.Connect(host, 443);
                        if (!tcp.Connected) { Log.LogWarning("[TlsProbe] tcp not connected " + host); return; }
                        using var ssl = new System.Net.Security.SslStream(tcp.GetStream(), false);
                        ssl.AuthenticateAsClient(host, null, System.Security.Authentication.SslProtocols.Tls12, false);
                        string info = "proto=" + ssl.SslProtocol + " cipher=" + ssl.CipherAlgorithm + "/" + ssl.CipherStrength;
                        Log.LogInfo("[TlsProbe] SslStream Tls12 OK " + host + " " + info);
                        try { ssl.Close(); } catch { }
                    }
                    catch (Exception e)
                    {
                        Log.LogWarning("[TlsProbe] SslStream Tls12 FAIL " + host + " :: " + ChainStr(e));
                    }
                }).ConfigureAwait(false);
            }
        }
        private static AuthSessionDetails CloneCredentials(AuthSessionDetails src) => new AuthSessionDetails
        {
            Username = src.Username,
            Password = src.Password,
            DeviceFriendlyName = src.DeviceFriendlyName,
            IsPersistentSession = src.IsPersistentSession,
            Authenticator = src.Authenticator,
        };

        // 双协议：首选协议失败后，如果开启“双协议登录”就换另一种协议再试一次
        private bool TrySwitchProtocol(bool wasSaved)
        {
            if (secondProtocolTried) return false;
            if (lifetime.IsCancellationRequested) return false;
            bool tryBoth;
            try { tryBoth = RainMeadow.rainMeadowOptions.PeSteamTryBothProtocols.Value; }
            catch { tryBoth = true; }
            if (!tryBoth) return false;
            secondProtocolTried = true;
            attemptUseWebSocket = !attemptUseWebSocket;
            SteamServerDirectory.ProtocolOverride = attemptUseWebSocket;
            lookupAttempts = 0;
            pendingSavedLogin = wasSaved ? savedTicketForRetry : null;
            pendingCredentials = wasSaved || credentialsForRetry == null ? null : CloneCredentials(credentialsForRetry);
            Log.LogInfo("steam login: switch protocol -> " + (attemptUseWebSocket ? "WebSocket(443)" : "TCP(27017)"));
            StartLookup();
            return true;
        }

        private async void RunSignIn(ServerRecord[] servers, CancellationToken token)
        {
            var savedLogin = pendingSavedLogin;
            pendingSavedLogin = null;
            if (savedLogin != null) savedTicketForRetry = savedLogin;
            bool success = false;
            try
            {
                SteamLobbySession? session;
                if (savedLogin != null)
                {
                    Log.LogInfo("java-ws: path=saved-token");
                    session = await SteamLobbyProbe.RunWithSavedLoginAsync(SetStatus, savedLogin, token, servers);
                }
                else if (pendingCredentials is AuthSessionDetails credentials)
                {
                    Log.LogInfo("java-ws: path=credentials");
                    pendingCredentials = null;
                    credentialsForRetry = CloneCredentials(credentials);
                    session = await SteamLobbyProbe.RunWithCredentialsAsync(SetStatus, CloneCredentials(credentialsForRetry), token, servers);
                }
                else
                {
                    session = await SteamLobbyProbe.RunAsync(SetStatus,
                        next =>
                        {
                            challenge = next;
                            if (next != null)
                                SetStatus("Scan this code with Steam Guard on another device.");
                        },
                        false, token, servers);
                }
                if (session == null)
                    return;
                if (token.IsCancellationRequested)
                {
                    session.Dispose();
                    return;
                }
                var ticket = session.TakeLoginTicket();
                bool saved = savedLogin != null || ticket != null && SteamSavedLogin.Save(ticket);
                success = true;
                autoRetryAvailable = false;
                savedTicketForRetry = null;
                credentialsForRetry = null;
                SteamServerDirectory.ProtocolOverride = null;
                manager.StopSideProcess(this);
                onSignedIn(session);
                if (!saved)
                {
                    manager.ShowDialog(new DialogNotify(Translate(
                        "Signed in to Steam. Could not save this sign-in."), new Vector2(560f, 180f), manager, null));
                }
            }
            catch (OperationCanceledException)
            {
                SetStatus(!token.IsCancellationRequested
                    ? "Steam ended the active request. Re-enter your password to retry."
                    : "Steam sign-in cancelled or timed out. Reopen the dialog to retry.");
            }
            catch (AuthenticationException error)
            {
                SetFailure($"Steam authentication returned {error.Result}. Re-enter your password to retry.");
            }
            catch (SteamLobbyProbe.ReplyTimeoutException error)
            {
                SetFailure(error.Message);
            }
            catch (SteamLobbyProbe.SteamResultException error)
            {
                if (savedLogin != null && error.IsRejectedLogin && !token.IsCancellationRequested)
                {
                    SteamSavedLogin.Clear();
                    SetFailure("Steam rejected the saved sign-in. Sign in again to continue.");
                }
                else
                {
                    SetFailure(error.Message);
                }
            }
            catch (Exception error)
            {
                Log.LogWarning("sign-in failed: " + error.ToString());
                SetFailure($"Steam sign-in failed during this step ({error.GetType().Name}).\n{status}");
            }
            finally
            {
                FinishAttempt();
                if (!success && !token.IsCancellationRequested)
                {
                    if (savedLogin != null) autoRetryAvailable = true;
                    TrySwitchProtocol(savedLogin != null);
                }
            }
        }

        private void FinishAttempt(string? message = null)
        {
            pendingSavedLogin = null;
            if (pendingCredentials != null)
            {
                pendingCredentials.Password = null;
                pendingCredentials.Username = null;
                pendingCredentials = null;
            }

            if (!lifetime.IsCancellationRequested)
                lifetime.CancelAfter(Timeout.Infinite);
            busy = false;
            if (message != null)
                SetFailure(message);
        }

        private void DrawQr(string url)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            int width = data.ModuleMatrix.Count;
            var colors = new Color32[width * width];
            for (int y = 0; y < width; y++)
            for (int x = 0; x < width; x++)
                colors[(width - y - 1) * width + x] = data.ModuleMatrix[y][x]
                    ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);

            texture = new Texture2D(width, width, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            texture.SetPixels32(colors);
            texture.Apply(false, true);
            Futile.atlasManager.LoadAtlasFromTexture(atlasName, texture, false);
            atlasLoaded = true;
            qrSprite = new FSprite(atlasName) { x = qrCenter.x, y = qrCenter.y, scale = 240f / width };
            container.AddChild(qrSprite);
        }

        private void ClearQr()
        {
            qrSprite?.RemoveFromContainer();
            qrSprite = null;
            if (atlasLoaded)
                Futile.atlasManager.UnloadAtlas(atlasName);
            atlasLoaded = false;
            if (texture != null)
                UnityEngine.Object.Destroy(texture);
            texture = null;
        }

        public override void Singal(MenuObject sender, string message)
        {
            switch (message)
            {
                case "ACCOUNT" when !busy:
                    credentialInput?.EditAccount();
                    break;
                case "PASSWORD" when !busy:
                    credentialInput?.EditPassword();
                    break;
                case "GUARD":
                    credentialInput?.EditGuardCode();
                    break;
                case "SIGN_IN" when !busy && autoRetryAvailable && !lifetime.IsCancellationRequested:
                    // 自动登录失败后的“重新尝试”：直接用保存的 token 重试（不用关窗重开）
                    autoRetryAvailable = false;
                    attemptUseWebSocket = SteamServerDirectory.PreferredWebSocket;
                    secondProtocolTried = false;
                    SteamServerDirectory.ProtocolOverride = attemptUseWebSocket;
                    pendingSavedLogin = savedTicketForRetry;
                    StartLookup();
                    break;
                case "SIGN_IN" when !busy && credentialInput is { HasPassword: true } input
                    && !input.IsEditing && input.AccountName.Length > 0 && !lifetime.IsCancellationRequested:
                    pendingCredentials = input.TakeCredentials();
                    StartLookup();
                    break;
                case "CLOSE":
                    try { manager.StopSideProcess(this); }
                    catch (Exception e) { Log.LogWarning("close failed: " + e); }
                    break;
            }
        }

        public override void ShutDownProcess()
        {
            // 注意：ProcessManager.StopSideProcess 是“先 ShutDownProcess() 成功才把 dialog 置空”。
            // 这里若任何一步抛异常，manager.dialog 就永远清不掉 → 对话框关不了、菜单卡死。
            // 所以全部包 try/catch，base.ShutDownProcess() 必调。
            try
            {
                lifetime.Cancel();
            }
            catch (Exception e) { Log.LogWarning("shutdown: cancel " + e.GetType().Name + ": " + e.Message); }
            try { credentialInput?.Close(); } catch { }
            try { FinishAttempt(); } catch { }
            try { lifetime.Dispose(); } catch { }
            try { directory?.Abort(); } catch { }
            try { directory?.Dispose(); } catch { }
            directory = null;
            lookup = null;
            try { SteamServerDirectory.ProtocolOverride = null; } catch { }
            try { ClearQr(); } catch (Exception e) { Log.LogWarning("shutdown: clearqr " + e.GetType().Name + ": " + e.Message); }
            base.ShutDownProcess();
        }
    }
}
#endif

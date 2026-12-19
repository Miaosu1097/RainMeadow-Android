using System.Collections.Generic;
using System.IO;
using System.Net;
#if MEADOW_STEAM_PROBE
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
#endif
using Menu;
using RainMeadow.UI.Components;
using RainMeadow.UI.Dialogs;
using RainMeadow.UI.Menus.Panels;
using Steamworks;
using UnityEngine;

namespace RainMeadow.UI.Menus;

public class LobbySelectMenu : SmartMenu
{
    internal static LobbySelectMenu? Instance;
    public LobbySelectMetadataPanel metadataPanel;
    public ProperlyAlignedMenuLabel statisticsLabel;
    /// <summary>左下角"当前手机雨甸版本号：X.X.X"（硬编码在 DLL 里，随包变化）。</summary>
    public ProperlyAlignedMenuLabel peVersionLabel;
    /// <summary>左下角最上面一行：游玩时长。</summary>
    public ProperlyAlignedMenuLabel playtimeLabel;
    public LobbyCardSelector lobbyCardSelector;
    public SimplerButton joinButton;
    private readonly SimplerButton createButton;
    private readonly LobbySelectNetworkPanel networkPanel;
    private Music.Song? androidLobbySong;
    private bool previousLobbySongLoop;
#if MEADOW_STEAM_PROBE
    private readonly CancellationTokenSource steamMenuLifetime = new();
    private SteamLobbySession? steamSession;
    private SteamLobbySession? steamListRequest;
#if !MEADOW_STEAM_GAMEPLAY
    private SteamLobbySession? steamJoinRequest;
    private SteamLobbySession? steamIdentityRequest;
#endif
    private bool restoreSteamSignIn = true;
    private bool steamReconnectPending;
    internal SteamLobbySession? SteamSession => steamSession;
    internal void Notify(string text) => manager.ShowDialog(new NotifyDialog(manager, Translate(text), UIUtils.DIALOG_SIZE));
#endif
    public SimplerSymbolButton moderationButton;
    public DialogAsyncWaitCancellable? joiningDialog;
    public LobbyInfo? lastSelectedLobbyInfo;

    private int joiningTimeoutCount = 0;
    private bool joinResolved = false;
    private LobbyInfo? lastJoinAttempt;
    private bool passwordRetryActive;
    private InputDialog? passwordRetryDialog;
    private NotifyDialog? wrongPasswordDialog;
    private const int FastTimeoutCount = 200;
    private int TimeoutTicks = RainMeadow.rainMeadowOptions.JoiningTimeout.Value * 40;
    private const string ERROR_Unexpected = "Something went wrong...";
    private const string ERROR_Cancelled = "Cancelled";
    public const string ALBUM_URL = "https://intik.us/music/rwmeadow";
    private string albumFile = $"meadow_album{UnityEngine.Random.Range(1, 3)}";
    // ── 唱片下方三个按钮（上一首 / 播放暂停 / 下一首）──
    private bool lobbyMusicPaused;
    private string? pendingLobbySong;
    private List<string>? lobbySongNames;
    private int lobbySongIndex = -1;

    private bool HasAlbum =>
        !string.IsNullOrEmpty(ALBUM_URL)
        && File.Exists(AssetManager.ResolveFilePath($"illustrations/{albumFile}.png"));

    public override MenuScene.SceneID GetScene =>
        ModManager.MMF ? manager.rainWorld.options.subBackground : MenuScene.SceneID.Landscape_SU;

    public LobbySelectMenu(ProcessManager manager)
        : base(manager, RainMeadow.Ext_ProcessID.LobbySelectMenu)
    {
        RainMeadow.DebugMe();
        Trace("LobbySelectMenu.ctor start");

        Instance = this;
        // 重进大厅时同步上次的暂停状态（否则会出现“唱片在转、无声音、按钮显示暂停”的假播放）
        try
        {
            lobbyMusicPaused = PeMusicPause.PausedSong != null && ReferenceEquals(PeMusicPause.PausedSong, manager.musicPlayer?.song);
            if (!lobbyMusicPaused && PeMusicPause.PausedSong != null) PeMusicPause.Clear();
        }
        catch { lobbyMusicPaused = false; }
        backTarget = ProcessManager.ProcessID.MainMenu;

        scene.AddIllustration(
            new MenuIllustration(
                this,
                scene,
                "illustrations/rainmeadowtitle",
                Utils.GetMeadowTitleFileName(true),
                new Vector2(-2.99f, 265.01f),
                true,
                false
            )
        );
        scene.AddIllustration(
            new MenuIllustration(
                this,
                scene,
                "illustrations/rainmeadowtitle",
                Utils.GetMeadowTitleFileName(false),
                new Vector2(-2.99f, 265.01f),
                true,
                false
            )
        );
        scene.flatIllustrations[scene.flatIllustrations.Count - 1].sprite.shader = manager
            .rainWorld
            .Shaders["MenuText"];

        SimplerButton creditsButton = new(
            this,
            mainPage,
            Translate("CREDITS"),
            new Vector2(200, 660),
            new Vector2(110, 30),
            Translate("View Rain Meadow credits")
        );
        creditsButton.OnClick += (btn) =>
            manager.RequestMainProcessSwitch(RainMeadow.Ext_ProcessID.MeadowCredits);
        // ── 反馈 bug ──
        // 位置紧贴"制作人员"右侧（200 + 110 + 10 = 320），尺寸与之一致。
        SimplerButton feedbackButton = new(
            this,
            mainPage,
            AndroidTranslations.IsChineseNow() ? "反馈 bug" : "Feedback",
            new Vector2(200, 624), // 移到“制作人员”正下方，避开 1.17 新增的 Moderation 按钮
            new Vector2(110, 30),
            AndroidTranslations.IsChineseNow()
                ? "把雨甸PE独有的问题反馈给我们"
                : "Report mobile-only Rain Meadow bugs to us"
        );
        feedbackButton.OnClick += (btn) => AndroidFeedback.Report(this, mainPage);
        // ── 公告 ──
        // 紧贴"返回"(200,50 / 110×30) 右侧，无视已读/永久忽略，重新拉取并强制弹出最新公告。
        SimplerButton noticeButton = new(
            this,
            mainPage,
            AndroidTranslations.IsChineseNow() ? "公告" : "Notice",
            new Vector2(320, 50),
            new Vector2(110, 30),
            AndroidTranslations.IsChineseNow()
                ? "重新查看最新公告"
                : "View the latest announcement again"
        );
        noticeButton.OnClick += (btn) => UpdateChecker.ForceShowNotice(this);

        statisticsLabel = new ProperlyAlignedMenuLabel(
            this,
            mainPage,
            $"{Translate("Online:")} 0 | {Translate("Lobbies:")} 0",
            new Vector2(
                (1366f - manager.rainWorld.screenSize.x) / 2f + 5f,
                manager.rainWorld.screenSize.y - 768f + 20f
            ),
            Vector2.zero,
            false
        );
        // 左下角第二行：当前手机雨甸版本号（源码常量，跟 DLL 走，便于排查"对面是哪一版"）
        peVersionLabel = new ProperlyAlignedMenuLabel(
            this,
            mainPage,
            (AndroidTranslations.IsChineseNow() ? "当前雨甸PE版本号：" : "Rain Meadow PE build: ")
                + AndroidBuildInfo.PeVersion,
            new Vector2(
                (1366f - manager.rainWorld.screenSize.x) / 2f + 5f,
                manager.rainWorld.screenSize.y - 768f + 40f
            ),
            Vector2.zero,
            false
        );

        ProperlyAlignedMenuLabel versionLabel = new(
            this,
            mainPage,
            $"{Translate("Rain Meadow Version:")} {RainMeadow.MeadowVersionStr}",
            new Vector2(
                (1366f - manager.rainWorld.screenSize.x) / 2f + 5f,
                manager.rainWorld.screenSize.y - 768f
            ),
            Vector2.zero,
            false
        );

        // 左下角最上面一行：游玩时长（雨甸加载后累计，持久化保存）
        // 用菜单自带的 Translate（走游戏翻译器 → 语言文件），这样任何语言都能正确显示；
        // 之前用 AndroidTranslations.T 只在"中文字典"里查，其他语言/字典没收录时会退回英文 key。
        playtimeLabel = new ProperlyAlignedMenuLabel(
            this,
            mainPage,
            Translate("Playtime:") + " " + PlaytimeTracker.FormattedHours,
            new Vector2(
                (1366f - manager.rainWorld.screenSize.x) / 2f + 5f,
                manager.rainWorld.screenSize.y - 768f + 60f
            ),
            Vector2.zero,
            false
        );
        lobbyCardSelector = new LobbyCardSelector(this, mainPage, new Vector2(225, 105));
        lobbyCardSelector.RefreshLobbies += RefreshLobbyList;
        lobbyCardSelector.OnLobbyCardsUpdated += () =>
        {
            metadataPanel?.ClearLobbyInfo();
            lastSelectedLobbyInfo = null;
        };
        lobbyCardSelector.OnLobbyCardClicked += (lobbyInfo) =>
        {
            if (lastSelectedLobbyInfo == lobbyInfo)
                JoinLobbyChecks(lobbyInfo);
            metadataPanel?.UpdateLobbyInfo(lobbyInfo);
            lastSelectedLobbyInfo = lobbyInfo;
        };

        joinButton = new SimplerButton(
            this,
            mainPage,
            Translate("JOIN"),
            new Vector2(1056, 50),
            new Vector2(110, 30),
            Translate("Join selected lobby")
        );
        joinButton.buttonBehav.greyedOut = true;
        // button can't be clicked if SelectedLobby is null (see Update())
        joinButton.OnClick += (btn) =>
        {
            if (UpdateChecker.MandatoryUpdatePending())
            {
                UpdateChecker.ShowMandatoryBlockDialog(this);
                return;
            }
            JoinLobbyChecks(lobbyCardSelector.SelectedLobby!);
        };

#if MEADOW_STEAM_PROBE
        SimplerButton refreshLoginButton = new(
            this,
            mainPage,
            Translate("Refresh sign-in"),
            new Vector2(768, 50),
            new Vector2(156, 30),
            Translate("Refresh sign-in")
        );
        refreshLoginButton.OnClick += (btn) =>
        {
            try
            {
                // 与网络选项卡里的「Sign in to Steam」完全一致：直接打开自动登录对话框
                networkPanel.OpenSteamSignInEntry();
            }
            catch (Exception e)
            {
                RainMeadow.Warn("refresh sign-in entry failed: " + e.GetType().Name);
            }
        };
        mainPage.subObjects.Add(refreshLoginButton);
#endif

        createButton = new(
            this,
            mainPage,
            Translate("CREATE!"),
            new Vector2(936, 50),
            new Vector2(110, 30),
            Translate("Create a new lobby")
        );
        createButton.OnClick += (btn) =>
        {
            if (UpdateChecker.MandatoryUpdatePending())
            {
                UpdateChecker.ShowMandatoryBlockDialog(this);
                return;
            }
#if MEADOW_STEAM_PROBE
            if (networkPanel.IsManagedSteamSelected)
            {
#if MEADOW_STEAM_GAMEPLAY
                if (steamSession is SteamLobbySession { IsConnected: true } session)
                {
                    ManagedSteamGameplay.Activate(session);
                    // The managed matchmaker keeps the login while the creation menu opens.
                    steamSession = null;
                }
                else
                {
                    // 未登录或 Steam 掉线：不卡住，直接回退到局域网创建（原版行为）
                    try { networkPanel.DisableManagedSteam(); } catch { }
                }
#else
                return;
#endif
            }
#endif
            manager.RequestMainProcessSwitch(RainMeadow.Ext_ProcessID.LobbyCreateMenu);
            PlaySound(SoundID.MENU_Switch_Page_In);
        };

        moderationButton = new(
            this,
            mainPage,
            "Meadow_Menu_Moderation",
            "",
            new Vector2(320, 663),
            Translate("View Moderation tools")
        );
        moderationButton.buttonBehav.greyedOut = false; // PE：强制可点击，无视当前匹配域
        moderationButton.OnClick += (btn) =>
            manager.ShowDialog(new ModerationDialog(manager));

        TabContainer tabContainer = new(
            this,
            mainPage,
            new Vector2(830, 110),
            new Vector2(300, 500),
            true
        );

        TabContainer.Tab metadataTab = new(this, tabContainer);
        metadataPanel = new LobbySelectMetadataPanel(
            this,
            metadataTab,
            Vector2.zero,
            HasAlbum ? albumFile : null
        );
        metadataPanel.OnAlbumClicked += ShowAlbumLinkDialog;
        metadataPanel.OnAlbumPrev += () => StepLobbySong(-1);
        metadataPanel.OnAlbumNext += () => StepLobbySong(1);
        metadataPanel.OnAlbumPlayPause += ToggleLobbyMusic;
        metadataPanel.SetTip(FunTips.Pick());
        metadataTab.AddObjects(metadataPanel);
        tabContainer.AddTab(metadataTab, Translate("Selected Lobby"));

        TabContainer.Tab filterTab = new(this, tabContainer);
        LobbySelectFiltersPanel filtersPanel = new(this, filterTab, Vector2.zero);
        filtersPanel.OnFilterUpdated += lobbyCardSelector.UpdateFilters;
        filtersPanel.OnFilterChange();
        filterTab.AddObjects(filtersPanel);
        tabContainer.AddTab(filterTab, Translate("Filters"));

        TabContainer.Tab networkTab = new(this, tabContainer);
        networkPanel = new(this, networkTab, Vector2.zero);
#if MEADOW_STEAM_PROBE
        networkPanel.OnSteamSignedIn += UseSteamSession;
        networkPanel.OnSteamSignedOut += SignOutSteam;
#if !MEADOW_STEAM_GAMEPLAY
        networkPanel.OnSteamIdentityCheck += CheckSteamIdentity;
#endif
#endif
        networkPanel.OnDirectConnectButtonClick += () =>
        {
            DirectConnectionDialog directConnectionDialog = new(manager, UIUtils.DIALOG_SIZE);
            directConnectionDialog.OnDirectConnectConfirm += DirectConnect;
            manager.ShowDialog(directConnectionDialog);
        };
        networkPanel.OnDomainChanged += () =>
        {
            lobbyCardSelector.UpdateLobbyInfos(System.Array.Empty<LobbyInfo>());
            UpdateStats();
            RefreshLobbyList();
        };
        networkTab.AddObjects(networkPanel);
        tabContainer.AddTab(networkTab, Translate("Network"));
#if MEADOW_STEAM_PROBE
        TabContainer.Tab inviteTab = new(this, tabContainer);
        SimplerButton invitesButton = new(this, inviteTab, Translate("View received invites"),
            new Vector2(16f, 420f), new Vector2(260f, 34f), Translate("Show all Steam invites received this session"));
        invitesButton.OnClick += (_) => manager.ShowDialog(new SteamInviteHistoryDialog(manager));
        inviteTab.AddObjects(invitesButton);
        SimplerButton friendMsgButton = new(this, inviteTab, Translate("Friend messages"),
            new Vector2(16f, 380f), new Vector2(260f, 34f), Translate("Steam friend messages"));
        friendMsgButton.OnClick += (_) => manager.ShowDialog(new FriendListDialog(manager));
        inviteTab.AddObjects(friendMsgButton);
        SimplerButton exportLogButton = new(this, inviteTab, Translate("Export log files"),
            new Vector2(16f, 340f), new Vector2(260f, 34f), Translate("Export all logs (mod log, crash log, device and network info) to Download/RainMeadowPE/log.zip and open the file manager"));
        exportLogButton.OnClick += (_) => PeLogExport.Export(this);
        inviteTab.AddObjects(exportLogButton);
        tabContainer.AddTab(inviteTab, "雨甸PE");
#endif

        mainPage.subObjects.AddRange([
            creditsButton,
            feedbackButton,
            noticeButton,
            playtimeLabel,
            peVersionLabel,
            moderationButton,
            statisticsLabel,
            versionLabel,
            joinButton,
            createButton,
            lobbyCardSelector,
            tabContainer,
        ]);

        bool hasLobbySong = false;
        if (
            RainMeadow.rainMeadowOptions.GetLobbyMusic(out string song)
            && !string.IsNullOrEmpty(song)
            && manager.musicPlayer is Music.MusicPlayer musicPlayer
        )
        {
            hasLobbySong = true;
            if (!lobbyMusicPaused)
            {
                // 先按正常流程排队（主菜单音乐可平滑过渡、不会停顿）；
                // 若因探险等残留 BGM 的优先级/同名判断导致没排上，则强制淡出旧歌，交给 Tick 统一请求。
                musicPlayer.MenuRequestsSong(song, 1, 0);
                bool queued = (musicPlayer.song != null && musicPlayer.song.name == song)
                    || (musicPlayer.nextSong != null && musicPlayer.nextSong.name == song);
                if (!queued)
                {
                    pendingLobbySong = song;
                    if (musicPlayer.song != null || musicPlayer.nextSong != null)
                        musicPlayer.FadeOutAllSongs(0f);
                }
                else if (Application.platform == RuntimePlatform.Android)
                {
                    Music.Song menuSong = musicPlayer.song != null && musicPlayer.song.name == song
                        ? musicPlayer.song : musicPlayer.nextSong;
                    if (menuSong != null && menuSong.context == Music.MusicPlayer.MusicContext.Menu)
                    {
                        androidLobbySong = menuSong;
                        previousLobbySongLoop = menuSong.Loop;
                        menuSong.Loop = true;
                    }
                }
            }
        }

        metadataPanel.SetAlbumPlaying(!lobbyMusicPaused && hasLobbySong);

        // Lobby machine go!
        MatchmakingManager.OnLobbyListReceived += OnLobbyListReceived;
        MatchmakingManager.OnLobbyJoined += OnLobbyJoined;
        MatchmakingManager.OnWrongPassword += OnWrongPassword;

        if (
            MatchmakingManager.supported_matchmakers.Contains(
                MatchmakingManager.MatchMakingDomain.Steam
            )
        )
            SteamNetworkingUtils.InitRelayNetworkAccess();
        RefreshLobbyList();

        if (MatchmakingManager.ConsumePendingJoinCode(out var joinCode))
        {
            if (MatchmakingManager.TryParseJoinCode(joinCode, out _, out var pendingLobbyInfo, out var joinPassword)
                && pendingLobbyInfo != null)
                RequestJoinLobby(pendingLobbyInfo, joinPassword);
            else
                RainMeadow.Error($"Failed to resolve pending join code: {joinCode}");
        }

        if (!string.IsNullOrEmpty(RainMeadow.NewVersionAvailable))
            manager.ShowDialog(new UpdateDialog(manager));
        Trace("LobbySelectMenu.ctor end");
    }

    private void RefreshLobbyList()
    {
#if MEADOW_STEAM_PROBE
        if (networkPanel.IsManagedSteamSelected && steamSession is SteamLobbySession session)
        {
            RefreshSteamRooms(session);
            return;
        }
#endif
        MatchmakingManager.currentInstance.RequestLobbyList();
    }

#if MEADOW_STEAM_PROBE
    private void UseSteamSession(SteamLobbySession session)
    {
        Trace("UseSteamSession enter");
        if (steamMenuLifetime.IsCancellationRequested)
        {
            session.Dispose();
            return;
        }

#if MEADOW_STEAM_GAMEPLAY
        if (!ReferenceEquals(steamSession, session)) ManagedSteamGameplay.CloseSession(steamSession);
#else
        steamSession?.Dispose();
#endif
        steamSession = session;
        SteamBrowserSession.Current = session;
        try { AndroidOngoingNotice.Show("雨甸 PE", "Steam 已连接 · 后台运行中"); } catch { }
        try
        {
            if (RainMeadow.rainMeadowOptions.PeKeepAliveAudio.Value) AndroidKeepAliveAudio.Start();
            else AndroidKeepAliveAudio.Stop();
        }
        catch { }
        Trace("UseSteamSession pre-enable");
        networkPanel.EnableManagedSteam();
        Trace("UseSteamSession post-enable");
        RefreshSteamRooms(session);
        Trace("UseSteamSession exit");
    }

    private void SignOutSteam()
    {
        restoreSteamSignIn = false;
        var session = steamSession;
        steamSession = null;
        SteamBrowserSession.Current = null;
        try { AndroidOngoingNotice.Hide(); } catch { }
        try { AndroidKeepAliveAudio.Stop(); } catch { }
#if MEADOW_STEAM_GAMEPLAY
        ManagedSteamGameplay.CloseSession(session);
#else
        session?.Dispose();
#endif
        networkPanel.DisableManagedSteam();
    }

    private bool IsCurrentSteamView(SteamLobbySession session)
        => !steamMenuLifetime.IsCancellationRequested && ReferenceEquals(steamSession, session)
            && networkPanel.IsManagedSteamSelected;

    private void TrySilentSteamRestore(string reason)
    {
        if (steamReconnectPending || steamMenuLifetime.IsCancellationRequested) return;
        if (!SteamSilentSignIn.HasSavedLogin) return;
        if (manager.dialog != null) return; // 已经有别的弹窗（含登录窗）在显示
        steamReconnectPending = true;
        try { networkPanel.RestoreSteamSignIn(); } catch { }
        steamReconnectPending = false;
    }

    private async Task SilentSteamRestoreAsync(string reason)
    {
        try
        {
            var session = await SteamSilentSignIn.TryAsync(reason);
            if (session == null) return;
            if (steamMenuLifetime.IsCancellationRequested)
            {
                session.Dispose();
                return;
            }
            UseSteamSession(session);
        }
        catch (Exception e)
        {
            RainMeadow.Warn("silent steam restore failed: " + e.GetType().Name + ": " + e.Message);
        }
        finally { steamReconnectPending = false; }
    }

    private async void RefreshSteamRooms(SteamLobbySession session)
    {
        if (ReferenceEquals(steamListRequest, session))
            return;
        steamListRequest = session;
        Trace("RefreshSteamRooms start");
        statisticsLabel.text = Translate("Requesting Steam lobbies...");
        try
        {
            var rooms = await session.GetRoomsAsync(RainMeadow.MeadowVersionStr, steamMenuLifetime.Token,
                SteamMatchmakingManager.IsTrustedSteamAccount);
            Trace("RefreshSteamRooms rooms=" + (rooms == null ? -1 : rooms.Length));
            if (!IsCurrentSteamView(session))
                return;
            LobbyInfo[] lobbies = rooms.Select(room => (LobbyInfo)new ManagedSteamLobbyInfo(room)).ToArray();
            Trace("RefreshSteamRooms update cards n=" + lobbies.Length);
            lobbyCardSelector.UpdateLobbyInfos(lobbies);
            Trace("RefreshSteamRooms cards done");
            UpdateStats();
            if (rooms.Length == 0)
                statisticsLabel.text = Translate("No matching Steam rooms") + " | " + RainMeadow.MeadowVersionStr;
        }
        catch (Exception error)
        {
            Trace("RefreshSteamRooms EX " + error.GetType().Name);
            if (IsCurrentSteamView(session))
                statisticsLabel.text = SteamRequestError(error);
        }
        finally
        {
            if (ReferenceEquals(steamListRequest, session))
                steamListRequest = null;
        }
    }

#if !MEADOW_STEAM_GAMEPLAY
    private async void CheckSteamIdentity()
    {
        var session = steamSession;
        if (session == null || !IsCurrentSteamView(session) || ReferenceEquals(steamIdentityRequest, session))
            return;

        steamIdentityRequest = session;
        networkPanel.SteamIdentityCheckPending = true;
        string report;
        try
        {
            report = await SteamNetworkIdentityCheck.RunAsync(session, steamMenuLifetime.Token);
            RainMeadow.Info(report);
        }
        catch (Exception error)
        {
            report = SteamRequestError(error);
            RainMeadow.Warn(report);
        }
        finally
        {
            if (ReferenceEquals(steamIdentityRequest, session))
            {
                steamIdentityRequest = null;
                networkPanel.SteamIdentityCheckPending = false;
            }
        }

        if (IsCurrentSteamView(session))
            manager.ShowDialog(new NotifyDialog(manager, report, new Vector2(760f, 200f)));
    }

    private async void TestSteamJoin(ManagedSteamLobbyInfo lobby)
    {
        var session = steamSession;
        if (session == null || !IsCurrentSteamView(session) || ReferenceEquals(steamJoinRequest, session))
            return;

        steamJoinRequest = session;
        string report;
        try
        {
            var result = await session.TestJoinAsync(lobby.LobbyId, steamMenuLifetime.Token);
            if (result.Success)
            {
                report = $"Steam accepted the lobby join. Members at join: {result.Members}.<LINE>" +
                    "The test left the Steam lobby after checking membership.<LINE>" +
                    "Rain Meadow game transport over Steam is pending.";
            }
            else
            {
                report = $"Steam lobby join returned {result.Response}.";
            }
            RainMeadow.Info(report.Replace("<LINE>", " "));
        }
        catch (Exception error)
        {
            report = SteamRequestError(error);
            RainMeadow.Warn(report);
        }
        finally
        {
            if (ReferenceEquals(steamJoinRequest, session))
                steamJoinRequest = null;
        }

        if (IsCurrentSteamView(session))
            manager.ShowDialog(new NotifyDialog(manager, report, new Vector2(740f, 320f)));
    }

#endif

    private static string SteamRequestError(Exception error)
        => error switch
        {
            SteamLobbyProbe.ReplyTimeoutException or SteamLobbyProbe.SteamResultException => error.Message,
            SteamLobbyProbe.SteamConnectionClosedException or OperationCanceledException => "Steam session closed. Sign in again.",
            _ => "Steam request failed (" + error.GetType().Name + ").",
        };
#endif


    public void ShowAlbumLinkDialog()
    {
        manager.ShowDialog(
            new ScrollableConfirmDialog(
                manager,
                Translate("Open link?"),
                [
                    new(Translate("This will open the following page in your browser:"), true),
                    new(ALBUM_URL),
                ],
                UIUtils.DIALOG_SIZE,
                () => Utils.OpenWebPage(ALBUM_URL),
                null,
                true
            )
        );
    }

    public void UpdateStats()
    {
        int playerCount = 0;
        foreach (LobbyInfo lobbyInfo in lobbyCardSelector.lobbyInfos)
            playerCount += lobbyInfo.playerCount;
        statisticsLabel.text =
            $"{Translate("Online:")} {playerCount} | {Translate("Lobbies:")} {lobbyCardSelector.lobbyInfos.Length}";
    }

    public void JoinLobbyChecks(LobbyInfo lobbyInfo)
    {
#if MEADOW_STEAM_PROBE && !MEADOW_STEAM_GAMEPLAY
        if (lobbyInfo is ManagedSteamLobbyInfo steamLobby)
        {
            TestSteamJoin(steamLobby);
            return;
        }
#endif
        if (!EnsureSteamSessionForJoin(lobbyInfo))
            return;
        MatchmakingManager.MAX_LOBBY = lobbyInfo.maxPlayerCount;
        if (lobbyInfo.maxPlayerCount <= lobbyInfo.playerCount)
        {
            manager.ShowDialog(
                new NotifyDialog(
                    manager,
                    "Failed to join lobby.<LINE>Lobby is full",
                    UIUtils.DIALOG_SIZE
                )
            );
            return;
        }

        if (lobbyInfo.hasPassword)
        {
            InputDialog passwordDialog = new(manager, "Password Required", UIUtils.DIALOG_SIZE);
            passwordDialog.OnConfirm += (password) => StartJoiningLobby(lobbyInfo, password);
            manager.ShowDialog(passwordDialog);
        }
        else
            StartJoiningLobby(lobbyInfo);
    }

    // ManagedSteamLobbyInfo resolves its join code through MatchmakingManager.instances,
    // so the Steam manager must be registered before StartJoiningLobby asks for it.
    private bool EnsureSteamSessionForJoin(LobbyInfo lobbyInfo)
    {
#if MEADOW_STEAM_GAMEPLAY
        if (lobbyInfo is ManagedSteamLobbyInfo)
        {
            if (steamSession is not SteamLobbySession session || !session.IsConnected)
            {
                manager.ShowDialog(new NotifyDialog(manager, Translate("Sign in to Steam before joining."), UIUtils.DIALOG_SIZE));
                return false;
            }
            ManagedSteamGameplay.Activate(session);
        }
#endif
        return true;
    }

    public void StartJoiningLobby(LobbyInfo lobbyInfo, string? password = null)
    {
        RainMeadowModManager.CheckMods(
            lobbyInfo.requiredMods.Split('\n'),
            lobbyInfo.bannedMods.Split('\n'),
            () => RequestJoinLobby(lobbyInfo, password),
            false,
            lobbyInfo.GetLobbyJoinCode(password),
            lobbyInfo.WhitelistModArray
        );
    }

    public void RequestJoinLobby(LobbyInfo lobbyInfo, string? password)
    {
        if (!EnsureSteamSessionForJoin(lobbyInfo))
            return;
        manager.ShowDialog(
            joiningDialog = new DialogAsyncWaitCancellable(
                this,
                Translate("Joining lobby..."),
                UIUtils.DIALOG_SIZE,
                (_) => MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Cancelled)
            )
        );
        joiningTimeoutCount = 0;
        joinResolved = false;
        lastJoinAttempt = lobbyInfo;
        MatchmakingManager.lastJoinFailWasWrongPassword = false;
        MatchmakingManager.currentInstance.RequestJoinLobby(lobbyInfo, password);
    }

    public void DirectConnect(string ip, string? password)
    {
        IPEndPoint? endpoint = UDPPeerManager.GetEndPointByName(ip);
        if (endpoint == null)
        {
            manager.ShowDialog(
                new NotifyDialog(
                    manager,
                    "Invalid Address, IP Address format should be xxx.xxx.xxx.xxx:port",
                    UIUtils.DIALOG_SIZE
                )
            );
            return;
        }

        LANMatchmakingManager.LANLobbyInfo fakeLobbyInfo = new(
            endpoint,
            "Direct Connection",
            "Meadow",
            0,
            true,
            2
        );

        if (UDPPeerManager.isEndpointLocal(endpoint))
        {
            RequestJoinLobby(fakeLobbyInfo, password);
            return;
        }

        NotLocalDialog notLocalDialog = new(manager);
        notLocalDialog.OnConfirm += () => RequestJoinLobby(fakeLobbyInfo, password);
        manager.ShowDialog(notLocalDialog);
    }

    public void OnLobbyListReceived(bool ok, LobbyInfo[] lobbies)
    {
#if MEADOW_STEAM_PROBE
        if (networkPanel.IsManagedSteamSelected)
            return;
#endif
        if (!ok)
        {
            RainMeadow.Warn("Lobby IO failure");
            return;
        }

        lobbyCardSelector.UpdateLobbyInfos(lobbies);
        UpdateStats();
    }

    private void OnWrongPassword()
    {
        try
        {
            joinResolved = true;
            passwordRetryActive = true;
            if (joiningDialog != null)
            {
                try { manager.StopSideProcess(joiningDialog); } catch { }
                joiningDialog = null;
            }
            try { OnlineManager.currentlyJoiningLobby = default!; } catch { }
            var retryLobby = lastJoinAttempt;
            ClosePasswordRetryDialogs();
            wrongPasswordDialog = new NotifyDialog(manager, "Wrong password!", UIUtils.DIALOG_SIZE, false, () => ShowPasswordRetryInput(retryLobby));
            manager.ShowDialog(wrongPasswordDialog);
        }
        catch (Exception e) { RainMeadow.Warn("wrong password dialog failed: " + e.GetType().Name); }
    }
    private void ShowPasswordRetryInput(LobbyInfo? lobbyInfo)
    {
        wrongPasswordDialog = null;
        if (lobbyInfo == null || !passwordRetryActive) return;
        try
        {
            passwordRetryDialog = new InputDialog(manager, "Password Required", UIUtils.DIALOG_SIZE);
            passwordRetryDialog.SetCanceled(CancelPasswordRetry);
            passwordRetryDialog.OnConfirm += (password) => RetryJoinWithNewPassword(lobbyInfo, password);
            manager.ShowDialog(passwordRetryDialog);
        }
        catch { }
    }
    private void ClosePasswordRetryDialogs()
    {
        try
        {
            if (passwordRetryDialog != null && ReferenceEquals(manager.dialog, passwordRetryDialog))
                manager.StopSideProcess(passwordRetryDialog);
        }
        catch { }
        passwordRetryDialog = null;
        try
        {
            if (wrongPasswordDialog != null && ReferenceEquals(manager.dialog, wrongPasswordDialog))
                manager.StopSideProcess(wrongPasswordDialog);
        }
        catch { }
        wrongPasswordDialog = null;
    }
    private void CancelPasswordRetry()
    {
        passwordRetryDialog = null;
        wrongPasswordDialog = null;
        if (!passwordRetryActive) return;
        passwordRetryActive = false;
        try { MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Cancelled); } catch { }
    }
    private void RetryJoinWithNewPassword(LobbyInfo lobbyInfo, string? password)
    {
        passwordRetryDialog = null;
        if (!passwordRetryActive
            || OnlineManager.lobby is not Lobby oldLobby
            || !oldLobby.pePasswordRetryPending
            || !MatchmakingManager.currentInstance.keepLobbyOpenOnWrongPassword)
        {
            // 原房间已经不存在/被销毁：不要再用旧密码重试，直接关闭状态并提示房间不存在。
            passwordRetryActive = false;
            ClosePasswordRetryDialogs();
            try { if (OnlineManager.lobby != null) MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Cancelled); } catch { }
            try { manager.ShowDialog(new NotifyDialog(manager, "That room no longer exists.", UIUtils.DIALOG_SIZE)); } catch { }
            return;
        }
        try
        {
            if (true)
            {
                manager.ShowDialog(
                    joiningDialog = new DialogAsyncWaitCancellable(
                        this,
                        Translate("Joining lobby..."),
                        UIUtils.DIALOG_SIZE,
                        (_) => MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Cancelled)
                    )
                );
                joiningTimeoutCount = 0;
                joinResolved = false;
                lastJoinAttempt = lobbyInfo;
                MatchmakingManager.lastJoinFailWasWrongPassword = false;
                oldLobby.enteredPassword = password;
                oldLobby.RequestLobby(password);
                return;
            }
        }
        catch (Exception e) { RainMeadow.Warn("password retry on existing lobby failed: " + e.GetType().Name); }
        try { MatchmakingManager.currentInstance.LeaveLobby(); } catch { }
        RequestJoinLobby(lobbyInfo, password);
    }
    public void OnLobbyJoined(bool ok, string error)
    {
        joinResolved = true;
        bool wasPasswordRetry = passwordRetryActive;
        passwordRetryActive = false;
        if (wasPasswordRetry) ClosePasswordRetryDialogs();

        if (joiningDialog != null)
            manager.StopSideProcess(joiningDialog);

        if (ok)
            return;

        string localizedError = error;
        try { localizedError = Utils.Translate(error); } catch { }
        if (string.IsNullOrEmpty(localizedError)) localizedError = error;
        string errorMessage = Translate("Failed to join lobby:") + "<LINE>" + localizedError;
        RainMeadow.Error(errorMessage);

        if (MatchmakingManager.lastJoinFailWasWrongPassword && lastJoinAttempt is LobbyInfo retryLobby)
        {
            MatchmakingManager.lastJoinFailWasWrongPassword = false;
            InputDialog passwordDialog = new(manager, "Password Required", UIUtils.DIALOG_SIZE);
            passwordDialog.OnConfirm += (password) =>
            {
                try { MatchmakingManager.currentInstance.LeaveLobby(); } catch { }
                RequestJoinLobby(retryLobby, password);
            };
            manager.ShowDialog(passwordDialog);
        }
        else if (error != ERROR_Cancelled)
        {
            manager.ShowDialog(new NotifyDialog(manager, errorMessage, UIUtils.DIALOG_SIZE));
            // 进房失败（常见：列表是缓存的，那个房间已经关了）→ 自动刷新列表，避免玩家再点同一个死房间
            try { RefreshLobbyList(); } catch { }
        }

        // Stop any process/menu switch when an error occur 
        if (OnlineManager.instance.manager._processSwitchQueue.Count > 0)
        {
            RainMeadow.Warn("Found process(es) in queue, clearing it!");
            OnlineManager.instance.manager._processSwitchQueue.Clear();
        }
    }

    // ── 唱片控制 ─────────────────────────────────────────────
    private List<string> LobbySongs => lobbySongNames ??= RainMeadowOptions.GetLobbySongNames();
    private static readonly string[] PeAlbumFiles = { "meadow_album1", "meadow_album2" };

    private void StepLobbySong(int dir)
    {
        try
        {
            List<string> list = LobbySongs;
            if (list == null || list.Count == 0) return;
            int idx = lobbySongIndex;
            if (idx < 0)
            {
                string cur = manager.musicPlayer?.song?.name ?? "";
                idx = list.IndexOf(cur);
                if (idx < 0) idx = 0;
            }
            idx = ((idx + dir) % list.Count + list.Count) % list.Count;
            lobbySongIndex = idx;
            PeMusicPause.Clear();
            lobbyMusicPaused = false;
            pendingLobbySong = list[idx];
            RainMeadow.rainMeadowOptions.SetLobbyMusic(pendingLobbySong);
            // 唱片封面立即换到“另一张”（保证第 1 次点击一定变化）
            string nextAlbum = albumFile == PeAlbumFiles[1] ? PeAlbumFiles[0] : PeAlbumFiles[1];
            Trace("step song idx=" + idx + " song=" + pendingLobbySong + " album=" + albumFile + " -> " + nextAlbum
                + " panel=" + (metadataPanel != null) + " btn=" + (metadataPanel?.albumButton != null));
            albumFile = nextAlbum;
            metadataPanel?.SetAlbumFile(albumFile);
            // 曲名/状态立即同步显示（与封面同帧更新）
            metadataPanel?.SetNowPlaying(pendingLobbySong, false);
            manager.musicPlayer?.FadeOutAllSongs(0f);
        }
        catch (Exception e) { RainMeadow.Warn("lobby music step failed: " + e.GetType().Name); }
    }

    private void ToggleLobbyMusic()
    {
        try
        {
            var mp = manager.musicPlayer;
            if (mp == null) return;
            if (lobbyMusicPaused && PeMusicPause.PausedSong != null)
            {
                PeMusicPause.UnPause();
                lobbyMusicPaused = false;
                return;
            }
            if (!lobbyMusicPaused && mp.song != null)
            {
                if (PeMusicPause.Pause(mp.song))
                {
                    lobbyMusicPaused = true;
                    return;
                }
            }
            string target = null;
            List<string> list = LobbySongs;
            if (list != null && lobbySongIndex >= 0 && lobbySongIndex < list.Count) target = list[lobbySongIndex];
            if (string.IsNullOrEmpty(target))
            {
                RainMeadow.rainMeadowOptions.GetLobbyMusic(out target);
                if (string.IsNullOrEmpty(target) && list != null && list.Count > 0) target = list[0];
            }
            if (string.IsNullOrEmpty(target)) return;
            lobbyMusicPaused = false;
            pendingLobbySong = target;
            mp.FadeOutAllSongs(0f);
        }
        catch (Exception e) { RainMeadow.Warn("lobby music toggle failed: " + e.GetType().Name); }
    }

    private void TickLobbyMusic()
    {
        try
        {
            var mp = manager.musicPlayer;
            if (mp == null) { metadataPanel?.SetAlbumPlaying(false); return; }
            if (!string.IsNullOrEmpty(pendingLobbySong) && mp.song == null && mp.nextSong == null)
            {
                string name = pendingLobbySong;
                pendingLobbySong = null;
                mp.MenuRequestsSong(name, 1f, 0f);
                if (Application.platform == RuntimePlatform.Android
                    && mp.song is Music.Song ms
                    && ms.context == Music.MusicPlayer.MusicContext.Menu)
                {
                    androidLobbySong = ms;
                    previousLobbySongLoop = ms.Loop;
                    ms.Loop = true;
                }
            }
            if (lobbyMusicPaused && !ReferenceEquals(PeMusicPause.PausedSong, mp.song))
            {
                lobbyMusicPaused = false;
                PeMusicPause.Clear();
            }
            bool playing = !lobbyMusicPaused && (mp.song != null || mp.nextSong != null || !string.IsNullOrEmpty(pendingLobbySong));
            metadataPanel?.SetAlbumPlaying(playing);
            string current = !string.IsNullOrEmpty(pendingLobbySong) ? pendingLobbySong
                : (mp.song != null ? mp.song.name : (mp.nextSong != null ? mp.nextSong.name : ""));
            metadataPanel?.SetNowPlaying(current, lobbyMusicPaused);
        }
        catch { }
    }
    internal static void Trace(string msg)
    {
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(Application.persistentDataPath, "pe_trace.log"),
                System.DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\n");
        }
        catch { }
    }

    public override void Update()
    {
        base.Update();
        TickLobbyMusic();
        if (UnityEngine.Time.frameCount % 180 == 0)
            Trace("tick f=" + UnityEngine.Time.frameCount + " song=" + (manager.musicPlayer?.song?.name ?? "-")
                + " connected=" + (steamSession?.IsConnected));
#if MEADOW_STEAM_PROBE
        if (restoreSteamSignIn && manager.dialog == null && manager.upcomingProcess == null && !StartupSilentLogin.InProgress)
        {
            restoreSteamSignIn = false;
            UnityEngine.Debug.Log("[SteamAuto] restore-block: saved=" + SteamSilentSignIn.HasSavedLogin + " canTry=" + SteamSilentSignIn.CanTry + " tick=" + Environment.TickCount);
#if MEADOW_STEAM_GAMEPLAY
            if (SteamBrowserSession.Current is SteamLobbySession { IsConnected: true } reused)
            {
                // 持久登录：上次会话仍在（退出大厅时没关），直接复用 → 秒开
                UnityEngine.Debug.Log("[SteamAuto] reuse browser session");
                UseSteamSession(reused);
            }
            else if (ManagedSteamGameplay.BrowserSession is SteamLobbySession { IsConnected: true } previous)
            {
                UseSteamSession(previous);
            }
            else
#endif
            if (SteamSilentSignIn.HasSavedLogin)
            {
                // 需要重新登录：弹回原来的登录悬浮窗（有进度显示）
                networkPanel.RestoreSteamSignIn();
            }
        }

        if (steamSession is SteamLobbySession session)
        {
            session.Pump();
            if (!session.IsConnected
#if MEADOW_STEAM_GAMEPLAY
                && !ManagedSteamGameplay.Owns(session)
#else
                && !ReferenceEquals(steamJoinRequest, session)
#endif
            )
            {
                steamSession = null;
#if MEADOW_STEAM_GAMEPLAY
                ManagedSteamGameplay.CloseSession(session);
#else
                session.Dispose();
#endif
                networkPanel.DisableManagedSteam();
                if (ReferenceEquals(SteamBrowserSession.Current, session)) SteamBrowserSession.Current = null;
                // 连接掉了（例如切后台被 Steam 断掉）：弹回登录悬浮窗自动重登（有进度可看）
                TrySilentSteamRestore("disconnected");
            }
        }
        bool managedSteam = networkPanel.IsManagedSteamSelected;
#if MEADOW_STEAM_GAMEPLAY
        // 允许在未登录/Steam 掉线时点击创建：点击时会自动回退到局域网房间
        createButton.buttonBehav.greyedOut = false;
#else
        createButton.buttonBehav.greyedOut = managedSteam;
#endif
#if MEADOW_STEAM_GAMEPLAY
        bool joiningSteam = managedSteam && joiningDialog != null && manager.dialog == joiningDialog;
        var joinText = Translate(joiningSteam ? "JOINING..." : "JOIN");
#else
        bool joiningSteam = managedSteam && steamJoinRequest != null && ReferenceEquals(steamJoinRequest, steamSession);
        var joinText = Translate(joiningSteam ? "TESTING..." : managedSteam ? "TEST JOIN" : "JOIN");
#endif
        if (joinButton.menuLabel.text != joinText)
            joinButton.menuLabel.text = joinText;
#endif
        joinButton.buttonBehav.greyedOut =
#if MEADOW_STEAM_PROBE
            joiningSteam ||
#endif
            lobbyCardSelector.SelectedLobby == null;
        moderationButton.buttonBehav.greyedOut = false; // PE：强制可点击，无视当前匹配域

        if (joinResolved)
        {
            if (joiningDialog is not null && manager.dialog == joiningDialog)
            {
                RainMeadow.Warn("Joining dialog was shown after the join resolved, closing it");
                manager.StopSideProcess(joiningDialog);
            }
        }
        else if (joiningDialog is not null && OnlineManager.lobby == null
            && OnlineManager.currentlyJoiningLobby is LANMatchmakingManager.LANLobbyInfo)
        {
            if (TimeoutTicks > 0 && ++joiningTimeoutCount >= TimeoutTicks)
                MatchmakingManager.currentInstance.JoinLobby(false, "LAN host did not answer.");
        }
        else if (joiningDialog is not null && OnlineManager.lobby is not null)
        {
            if (RainMeadow.rainMeadowOptions.JoiningExtraInfo.Value)
            {
                int attempts = OnlineManager.lobby.enumsChecked
                    ? OnlineManager.lobby.joiningAttempts
                    : OnlineManager.lobby.enumSyncAttempts;
                int step = !OnlineManager.lobby.enumsChecked
                    ? 0
                    : OnlineManager.lobby.isRequesting
                        ? 1
                        : 2;

                string text = Translate("Joining lobby...") + $" {step}/2";
                if (attempts > 2) text += "\n" + Translate("(Attempt <NUM>)").Replace("<NUM>", attempts.ToString());
                joiningDialog.SetText(text);
            }

            if (TimeoutTicks > 0)
            {
                if (OnlineManager.lobby.enumsChecked
                && !OnlineManager.lobby.isRequesting
                && TimeoutTicks - joiningTimeoutCount > FastTimeoutCount) // Something went wrong, you should've joined by now
                {
                    joiningTimeoutCount = TimeoutTicks - FastTimeoutCount; // Making the timeout shorter
                }

                if (++joiningTimeoutCount >= TimeoutTicks)
                {
                    if (OnlineManager.lobby.joiningEvent is not null)
                    {
                        RainMeadow.Warn("Joining process it taking too long, timing it out!");
                        OnlineManager.lobby.joiningEvent.Abort(); // safely timeout
                    }
                    else
                    {
                        RainMeadow.Error($"No process running? What's happening? Timing it out! (enumChecked <{OnlineManager.lobby.enumsChecked}>, isRequesting <{OnlineManager.lobby.isRequesting}>, isAvailable <{OnlineManager.lobby.isAvailable}>)");
                        MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Unexpected);
                    }
                }
            }
        }
    }

    public override void ShutDownProcess()
    {
        RainMeadow.DebugMe();
        if (passwordRetryActive)
        {
            passwordRetryActive = false;
            try { MatchmakingManager.currentInstance.JoinLobby(false, ERROR_Cancelled); } catch { }
        }
        if (androidLobbySong != null && manager.musicPlayer is Music.MusicPlayer player
            && (player.song == androidLobbySong || player.nextSong == androidLobbySong))
        {
            androidLobbySong.Loop = previousLobbySongLoop;
        }

        MatchmakingManager.OnLobbyListReceived -= OnLobbyListReceived;
        MatchmakingManager.OnLobbyJoined -= OnLobbyJoined;
        MatchmakingManager.OnWrongPassword -= OnWrongPassword;
#if MEADOW_STEAM_PROBE
        networkPanel.OnSteamSignedIn -= UseSteamSession;
        networkPanel.OnSteamSignedOut -= SignOutSteam;
#if !MEADOW_STEAM_GAMEPLAY
        networkPanel.OnSteamIdentityCheck -= CheckSteamIdentity;
#endif
        steamMenuLifetime.Cancel();
#if MEADOW_STEAM_GAMEPLAY
        // 持久登录：菜单切换（退出大厅 / 进房间）都不主动断开会话。
        // 注意：绝不能在 Owns（正在进房/在房）时关会话 —— 否则 ArenaOnlineLobbyMenu 拿不到 lobby 会每帧抛异常卡死。
        if (steamSession is SteamLobbySession s && !ManagedSteamGameplay.Owns(s) && !SteamSilentSignIn.HasSavedLogin)
            ManagedSteamGameplay.CloseSession(s);
#else
        steamSession?.Dispose();
#endif
        steamSession = null;
        steamMenuLifetime.Dispose();
#endif
        if (ReferenceEquals(Instance, this)) Instance = null;
        base.ShutDownProcess();
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Menu.Remix.MixedUI;
using RWCustom;
using UnityEngine;

namespace RainMeadow;

public class RainMeadowOptions : OptionInterface
{
    // Remix only marks a config as changed when a bound UIconfig changes its value.
    // Our text values are edited through AndroidTextEditor, so keep hidden proxies to drive
    // Remix's dirty tracking / Apply button while still allowing non-ASCII text.
    private sealed class HiddenTextConfigProxy : UIconfig
    {
        public HiddenTextConfigProxy(ConfigurableBase cfg, string? initial)
            : base(cfg, new Vector2(0f, 0f), new Vector2(1f, 1f))
        {
            Hidden = true;
            greyedOut = true;
            if (initial != null && initial != _value) value = initial;
        }
        public override bool CurrentlyFocusableMouse => false;
        public override bool CurrentlyFocusableNonMouse => false;
        public override void Update() { }
        public override void GrafUpdate(float timeStacker) { }
    }
    public readonly Configurable<KeyCode> FriendsListKey;
    public readonly Configurable<bool> ShowFriends;
    public readonly Configurable<bool> MinimalistSlugIcon;
        /// <summary>PE 独有：是否把雨甸各界面顶部标题换成中文美术标题（默认关闭）。</summary>
        public readonly Configurable<bool> PeChineseTitle;
        // ── 屏幕聊天按钮（PE 独有）──
        public readonly Configurable<int> ChatButtonXPct;          // 水平位置 0~100（50 = 居中）
        public readonly Configurable<int> ChatButtonYPct;          // 垂直位置 0~100（0 = 屏幕最下方）
        public readonly Configurable<int> ChatButtonScalePct;      // 大小 20~250（默认 100 = 当前大小）
        public readonly Configurable<int> ChatButtonAlphaPct;      // 透明度 0~100（默认 100 = 当前值）
        public readonly Configurable<KeyCode> ChatButtonToggleKey; // 隐藏/显示按钮的热键
        public readonly Configurable<int> NameButtonXPct;
        public readonly Configurable<int> NameButtonYPct;
        public readonly Configurable<int> NameButtonScalePct;
        public readonly Configurable<int> NameButtonAlphaPct;
        public readonly Configurable<KeyCode> NameButtonToggleKey;
        public readonly Configurable<int> SpecButtonXPct;
        public readonly Configurable<int> SpecButtonYPct;
        public readonly Configurable<int> SpecButtonScalePct;
        public readonly Configurable<int> SpecButtonAlphaPct;
        public readonly Configurable<KeyCode> SpecButtonToggleKey;
        public readonly Configurable<bool> InviteGameNotify;
        public readonly Configurable<bool> InvitePopup;
        public readonly Configurable<bool> FriendChatEnabled;
        public readonly Configurable<bool> FriendChatPopup;
        public readonly Configurable<bool> FriendChatGameNotify;
        public readonly Configurable<bool> FriendChatHistory;
        public readonly Configurable<KeyCode> FriendChatKey;
        public readonly Configurable<bool> FriendChatCache;
        public readonly Configurable<bool> RecordMetPlayers;
        public readonly Configurable<bool> DownloadPlayerAvatars;
        public readonly Configurable<bool> ShowFunTips;
        public readonly Configurable<bool> AutoTranslateEnabled;
        public readonly Configurable<string> AutoTranslateReceiveLanguage;
        public readonly Configurable<bool> AutoTranslateReflect;
        public readonly Configurable<string> AutoTranslateTargetLanguage;
        public readonly Configurable<string> AutoTranslateStyle;
        public readonly Configurable<string> TranslationApiUrl;
        public readonly Configurable<string> TranslationApiKey;
        public readonly Configurable<string> TranslationApiModel;
    public readonly Configurable<bool> AutoTranslateShowDelay;
    public readonly Configurable<bool> AutoTranslateShowMarker;
    public readonly Configurable<string> AutoTranslateMarker;
    public readonly Configurable<string> AutoTranslateCustomFormat;
    public readonly Configurable<bool> AutoTranslateAggressive;
    public readonly Configurable<int> AutoTranslateTimeoutSeconds;
    public readonly Configurable<bool> StartupSilentLoginEnabled;
    public readonly Configurable<float> StartupSilentLoginDelaySeconds;
    public readonly Configurable<bool> ChatPrefixEnabled;
    public readonly Configurable<string> ChatPrefixText;
        private OpLabel? translateTestLabel;
    private string translateTestShown = "";
    private OpLabel? markerValueLabel;
    private OpLabel? customFormatValueLabel;
    private string markerValueShown = "";
    private string customFormatValueShown = "";
    private AndroidTextEditor? optionEditor;
    private OpLabel? chatPrefixValueLabel;
    private string chatPrefixValueShown = "";
    private HiddenTextConfigProxy? chatPrefixProxy;
    private HiddenTextConfigProxy? markerProxy;
    private HiddenTextConfigProxy? customFormatProxy;
    public readonly Configurable<int> FriendButtonXPct;
        public readonly Configurable<int> FriendButtonYPct;
        public readonly Configurable<int> FriendButtonScalePct;
        public readonly Configurable<int> FriendButtonAlphaPct;
        public readonly Configurable<KeyCode> FriendButtonToggleKey;
        public readonly Configurable<bool> ChatButtonEnabled;
        public readonly Configurable<bool> NameButtonEnabled;
        public readonly Configurable<bool> SpecButtonEnabled;
        public readonly Configurable<bool> FriendButtonEnabled;
        public readonly Configurable<bool> ChatButtonPassThrough;
        public readonly Configurable<bool> NameButtonPassThrough;
        public readonly Configurable<bool> SpecButtonPassThrough;
        public readonly Configurable<bool> FriendButtonPassThrough;
        public readonly Configurable<bool> ButtonFlickerOnPress;
        /// <summary>邀请好友面板：刷新好友列表的等待秒数（2~30，默认 5）。</summary>
        public readonly Configurable<int> InviteRefreshSeconds;
        /// <summary>PE 独有：Steam 登录走 WebSocket(443)。关（默认）= 原版旧协议 TCP 27017。</summary>
        public readonly Configurable<bool> PeSteamWebSocketLogin;
        /// <summary>PE 独有：后台静音音频保活（默认开）。</summary>
        public readonly Configurable<bool> PeKeepAliveAudio;
        /// <summary>PE 独有：双协议登录（首选协议失败后自动换另一种，默认开）。</summary>
        public readonly Configurable<bool> PeSteamTryBothProtocols;
    public readonly Configurable<bool> ReduceScreenDistortion;
    public readonly Configurable<bool> SlugcatCustomToggle;
    public readonly Configurable<bool> ReadyToContinueToggle;
    public readonly Configurable<bool> FriendViewClickToActivate;
    public readonly Configurable<Color> BodyColor;
    public readonly Configurable<Color> EyeColor;
    public readonly Configurable<KeyCode> SpectatorKey;
    public readonly Configurable<KeyCode> PointingKey;
    public readonly Configurable<KeyCode> ArenaToggleShowScoreKey;
    public readonly Configurable<bool> ArenaShowScore;
    public readonly Configurable<KeyCode> ChatLogKey;
    public readonly Configurable<KeyCode> ChatButtonKey;
    public readonly Configurable<bool> ChatLogOnOff, ChatPing, ChatSound;
    public readonly Configurable<int> ArenaCountDownTimer;
    public readonly Configurable<int> ArenaSaintAscendanceTimer;
    public readonly Configurable<int> ArenaWatcherCamoTimer;
    public readonly Configurable<int> ArenaNightcatPoisonDuration;
    public readonly Configurable<int> ArenaNightcatPoisonRadius;
    public readonly Configurable<int> ArenaNightcatBombCooldown;
    public readonly Configurable<bool> ArenaNightcatChanges;

    public readonly Configurable<bool> ProfanityFilter;

    public readonly Configurable<bool> ArenaSAINOT;
    public readonly Configurable<bool> PainCatThrows;
    public readonly Configurable<bool> PainCatEgg;
    public readonly Configurable<bool> PainCatLizard;
    public readonly Configurable<bool> WeaverWatcher;
    public readonly Configurable<bool> VoidMaster;
    public readonly Configurable<float> VoidSpawnLethalityFactor;

    public readonly Configurable<int> AmoebaDuration;
    public readonly Configurable<bool> AmoebaControl;
    public readonly Configurable<bool> FriendlyFire;


    public readonly Configurable<float> ArtificerParryDistanceMult;
    public readonly Configurable<float> ArtificerStunDistanceMult;
    public readonly Configurable<bool> ArtificerParryLeniency;
    public readonly Configurable<bool> BlockMaul;
    public readonly Configurable<bool> ArenaAllowMidJoin;
    public readonly Configurable<bool> SlugpupHellBackground;
    public readonly Configurable<bool> StoryItemSteal;
    public readonly Configurable<bool> ArenaItemSteal;
    public readonly Configurable<bool> ArenaMonkShield;
    public readonly Configurable<bool> WeaponCollisionFix;

    public readonly Configurable<bool> GourmandLethalRoll;
    public readonly Configurable<bool> GourmandLethalImpact;

    public readonly Configurable<bool> EnableBombs;
    public readonly Configurable<bool> EnableCorpseGrab;
    public readonly Configurable<bool> EnableBees;
    public readonly Configurable<bool> EnableOverseer;

    public readonly Configurable<bool> EnablePiggyBack;
    public readonly Configurable<StreamMode> StreamerMode;
    public readonly Configurable<int> ArenaWatcherRippleLevel;
    public readonly Configurable<bool> ArenaWatcherFullInvisibleInRippleSpace;

    public readonly Configurable<Color> MartyrTeamColor, OutlawsTeamColor, DragonSlayersTeamColor, ChieftainTeamColor;
    public readonly Configurable<string> MartyrTeamName;
    public readonly Configurable<string> OutlawsTeamName;
    public readonly Configurable<string> DragonSlayersTeamName;
    public readonly Configurable<string> ChieftainTeamName;
    public readonly Configurable<float> TeamColorLerp;
    public readonly Configurable<bool> ShowTeamScoreTotals;

    public readonly Configurable<float> ScrollSpeed, ChatBgOpacity, ChatInactivityOpacity;
    public readonly Configurable<bool> ShowPing, ArenaScoreAutoScroll;
    public readonly Configurable<int> ShowPingLocation, ChatInactivityTimer;

    public readonly Configurable<string> LanUserName;
    public readonly Configurable<int> UdpTimeout;
    public readonly Configurable<int> UdpHeartbeat;
    public readonly Configurable<bool> DisableMeadowPauseAnimation;
    public readonly Configurable<bool> StopMovementWhileSpectateOverlayActive;

    public readonly Configurable<bool> DevNightskySkin;
    public readonly Configurable<bool> EnableAchievementsOnline;

    public readonly Configurable<IntroRoll> PickedIntroRoll;
    private readonly Configurable<string> LobbyMusic;
    public readonly Configurable<int> MeadowCoins;

    public readonly Configurable<bool> boughtGoldenSkin;
    public readonly Configurable<bool> boughtRainbowCape;
    public readonly Configurable<bool> boughtSantaHat;
    public readonly Configurable<string> currentlyActiveCosmetic;
    public readonly Configurable<string> currentlyActiveCosmeticSkin;
    public readonly Configurable<Color> currentlyActiveCustomCosmeticColor;
    public readonly Configurable<int> ChallengeID;

    public readonly Configurable<int> CountdownSafetyCatchTimer;


    public readonly Configurable<int> ArenaSurvivalScore;
    public readonly Configurable<int> ArenaKillScore;
    public readonly Configurable<int> ArenaEmptyDeathScore;
    public readonly Configurable<int> ArenaSpearHitScore;
    public readonly Configurable<int> ArenaFoodScore;

    public readonly Configurable<int> ArenaDenScore;

    public readonly Configurable<bool> ChallengeDenEjection;

    public readonly Configurable<ArenaSetup.GameTypeSetup.DenEntryRule> ArenaDenType;
    public Configurable<RainMeadow.LogLevel> CurrentLogLevel;
    public readonly Configurable<bool> ArenaUnhandledOptimizations;
    public readonly Configurable<int> JoiningTimeout;
    public readonly Configurable<bool> JoiningExtraInfo;

    public readonly Configurable<bool> GlobalMute;

    public readonly Configurable<int> ArenaFlairActive;

    public readonly Configurable<bool> EnableMeadowCosmetics;


    // DROWN
    public readonly Configurable<int> DrownMaxCreatureCount;
    public readonly Configurable<int> DrownPointsForSpear;
    public readonly Configurable<int> DrownPointsForExplSpear;
    public readonly Configurable<int> DrownPointsForBomb;
    public readonly Configurable<int> DrownPointsForElectricSpear;
    public readonly Configurable<int> DrownPointsForBoomerang;

    public readonly Configurable<int> DrownPointsForRespawn;
    public readonly Configurable<int> DrownPointsForDenOpen;
    public readonly Configurable<int> DrownCreatureCleanup;
    public readonly Configurable<int> DrownPointsForRock;
    public readonly Configurable<KeyCode> DrownStoreKey;


    public readonly Configurable<KeyCode> StoreItem1;
    public readonly Configurable<KeyCode> StoreItem2;
    public readonly Configurable<KeyCode> StoreItem3;
    public readonly Configurable<KeyCode> StoreItem4;
    public readonly Configurable<KeyCode> StoreItem5;
    public readonly Configurable<KeyCode> StoreItem6;
    public readonly Configurable<KeyCode> StoreItem7;
    public readonly Configurable<KeyCode> StoreItem8;

    // CHAT
    public readonly Configurable<bool> EnableChatArenaDeathNotification;
    public readonly Configurable<bool> EnableChatArenaJoinNotification;
    public readonly Configurable<bool> EnableChatStoryDeathNotification;
    public readonly Configurable<bool> EnableChatStoryJoinNotification;
    public readonly Configurable<bool> EnableChatRoundNotification;
    public readonly Configurable<bool> EnableChatSessionNotification;
    public readonly Configurable<bool> EnableChatLogErrorToggle;
    public readonly Configurable<ChatClear> ClearChatEveryRound;
    public readonly Configurable<bool> UseCustomChatUsernameColor;
    public readonly Configurable<bool> ChatTextDownscroll;
    public readonly Configurable<string> CurrentlyActiveChatUsernameColor;


    public enum IntroRoll
    {
        Meadow,
        Vanilla,
        Downpour,
        Watcher
    }
    public enum ChatClear
    {
        None,
        Death,
        System,
        All
    }



    public enum StreamMode
    {
        None,
        Me,
        Everyone
    }


    private UIelement[] OnlineMeadowSettings;
    private UIelement[] GeneralUIArrPlayerOptions;
    private UIelement[] OnlineArenaSettings;
    private UIelement[] OnlineStorySettings;
    private UIelement[] OnlineLANSettings;
    private UIelement[] OnlineChatSettings;
    // private UIelement[] OnlineAdvancedSettings;
    private UIelement[] OnlineGameplay;



    public RainMeadowOptions(global::RainMeadow.RainMeadow instance)
    {
        FriendsListKey = config.Bind("OpenMenuKey", KeyCode.J);
        ShowFriends = config.Bind("ShowFriends", false);
        MinimalistSlugIcon = config.Bind("MinimalistSlugIcon", false);
        PeChineseTitle = config.Bind("PEChineseTitle", false);
        ChatButtonXPct = config.Bind("ChatButtonXPct", 50, new ConfigAcceptableRange<int>(0, 100));
        ChatButtonYPct = config.Bind("ChatButtonYPct", 0, new ConfigAcceptableRange<int>(0, 100));
        ChatButtonScalePct = config.Bind("ChatButtonScalePct", 100, new ConfigAcceptableRange<int>(20, 250));
        ChatButtonAlphaPct = config.Bind("ChatButtonAlphaPct", 100, new ConfigAcceptableRange<int>(0, 100));
        ChatButtonToggleKey = config.Bind("ChatButtonToggleKey", KeyCode.F8);
        NameButtonXPct = config.Bind("NameButtonXPct", 50, new ConfigAcceptableRange<int>(0, 100));
        NameButtonYPct = config.Bind("NameButtonYPct", 100, new ConfigAcceptableRange<int>(0, 100));
        NameButtonScalePct = config.Bind("NameButtonScalePct", 100, new ConfigAcceptableRange<int>(20, 250));
        NameButtonAlphaPct = config.Bind("NameButtonAlphaPct", 100, new ConfigAcceptableRange<int>(0, 100));
        NameButtonToggleKey = config.Bind("NameButtonToggleKey", KeyCode.F7);
        SpecButtonXPct = config.Bind("SpecButtonXPct", 8, new ConfigAcceptableRange<int>(0, 100));
        SpecButtonYPct = config.Bind("SpecButtonYPct", 100, new ConfigAcceptableRange<int>(0, 100));
        SpecButtonScalePct = config.Bind("SpecButtonScalePct", 100, new ConfigAcceptableRange<int>(20, 250));
        SpecButtonAlphaPct = config.Bind("SpecButtonAlphaPct", 100, new ConfigAcceptableRange<int>(0, 100));
        SpecButtonToggleKey = config.Bind("SpecButtonToggleKey", KeyCode.F6);
        InviteGameNotify = config.Bind("InviteGameNotify", true);
        InvitePopup = config.Bind("InvitePopup", true);
        FriendChatEnabled = config.Bind("FriendChatEnabled", true);
        FriendChatPopup = config.Bind("FriendChatPopup", true);
        FriendChatGameNotify = config.Bind("FriendChatGameNotify", true);
        FriendChatHistory = config.Bind("FriendChatHistory", true);
        FriendChatKey = config.Bind("FriendChatKey", KeyCode.F10);
        FriendChatCache = config.Bind("FriendChatCache", true);
        RecordMetPlayers = config.Bind("RecordMetPlayers", true);
        DownloadPlayerAvatars = config.Bind("DownloadPlayerAvatars", true);
        ShowFunTips = config.Bind("ShowFunTips", true);
        AutoTranslateEnabled = config.Bind("AutoTranslateEnabled", false);
        AutoTranslateReceiveLanguage = config.Bind("AutoTranslateReceiveLanguage", "follow");
        AutoTranslateReflect = config.Bind("AutoTranslateReflect", false);
        AutoTranslateTargetLanguage = config.Bind("AutoTranslateTargetLanguage", "eng");
        AutoTranslateStyle = config.Bind("AutoTranslateStyle", "bracket");
        TranslationApiUrl = config.Bind("TranslationApiUrl", "");
        TranslationApiKey = config.Bind("TranslationApiKey", "");
        TranslationApiModel = config.Bind("TranslationApiModel", "");
        AutoTranslateShowDelay = config.Bind("AutoTranslateShowDelay", false);
        AutoTranslateShowMarker = config.Bind("AutoTranslateShowMarker", false);
        AutoTranslateMarker = config.Bind("AutoTranslateMarker", "[翻译]");
        AutoTranslateCustomFormat = config.Bind("AutoTranslateCustomFormat", "%a %b");
        AutoTranslateAggressive = config.Bind("AutoTranslateAggressive", false);
        AutoTranslateTimeoutSeconds = config.Bind("AutoTranslateTimeoutSeconds", 6);
        StartupSilentLoginEnabled = config.Bind("StartupSilentLoginEnabled", true);
        StartupSilentLoginDelaySeconds = config.Bind("StartupSilentLoginDelaySeconds", 1.5f);
        ChatPrefixEnabled = config.Bind("ChatPrefixEnabled", false);
        ChatPrefixText = config.Bind("ChatPrefixText", "[PE]");
        FriendButtonXPct = config.Bind("FriendButtonXPct", 92, new ConfigAcceptableRange<int>(0, 100));
        FriendButtonYPct = config.Bind("FriendButtonYPct", 100, new ConfigAcceptableRange<int>(0, 100));
        FriendButtonScalePct = config.Bind("FriendButtonScalePct", 100, new ConfigAcceptableRange<int>(20, 300));
        FriendButtonAlphaPct = config.Bind("FriendButtonAlphaPct", 100, new ConfigAcceptableRange<int>(10, 100));
        FriendButtonToggleKey = config.Bind("FriendButtonToggleKey", KeyCode.F5);
        ChatButtonEnabled = config.Bind("ChatButtonEnabled", true);
        NameButtonEnabled = config.Bind("NameButtonEnabled", true);
        SpecButtonEnabled = config.Bind("SpecButtonEnabled", true);
        FriendButtonEnabled = config.Bind("FriendButtonEnabled", true);
        ChatButtonPassThrough = config.Bind("ChatButtonPassThrough", true);
        NameButtonPassThrough = config.Bind("NameButtonPassThrough", true);
        SpecButtonPassThrough = config.Bind("SpecButtonPassThrough", true);
        FriendButtonPassThrough = config.Bind("FriendButtonPassThrough", true);
        ButtonFlickerOnPress = config.Bind("ButtonFlickerOnPress", true);
        InviteRefreshSeconds = config.Bind("InviteRefreshSeconds", 5, new ConfigAcceptableRange<int>(2, 30));
        PeSteamWebSocketLogin = config.Bind("PeSteamWebSocketLogin", true);
        PeKeepAliveAudio = config.Bind("PeKeepAliveAudio", true);
        PeSteamTryBothProtocols = config.Bind("PeSteamTryBothProtocols", true);
        ReduceScreenDistortion = config.Bind("ReduceScreenDistortion", false);
        SlugcatCustomToggle = config.Bind("SlugToggle", false);
        ReadyToContinueToggle = config.Bind("ContinueToggle", false);
        FriendViewClickToActivate = config.Bind("FriendViewHoldOrToggle", false);
        BodyColor = config.Bind("BodyColor", Color.white);
        EyeColor = config.Bind("EyeColor", Color.black);
        SpectatorKey = config.Bind("SpectatorKey", KeyCode.Tab);
        PointingKey = config.Bind("PointingKey", KeyCode.Mouse0);
        ArenaToggleShowScoreKey = config.Bind("ArenaToggleShowScoreKey", KeyCode.T);
        ArenaShowScore = config.Bind("ArenaShowScore", true);
        ArenaCountDownTimer = config.Bind("ArenaCountDownTimer", 5);
        ArenaScoreAutoScroll = config.Bind("ArenaScoreAutoScroll", true);

        ArenaSaintAscendanceTimer = config.Bind("ArenaSaintAscendanceTimer", 3);
        ArenaWatcherCamoTimer = config.Bind("ArenaWatcherCamoTimer", 12);
        ArenaNightcatPoisonDuration = config.Bind("ArenaNightcatPoisonDuration", 10);
        ArenaNightcatPoisonRadius = config.Bind("ArenaNightcatPoisonRadius", 100);
        ArenaNightcatBombCooldown = config.Bind("ArenaNightcatBombCooldown", 20);
        ArenaNightcatChanges = config.Bind("ArenaNightcatChanges", true);

        ArenaSAINOT = config.Bind("ArenaSAINOT", false);
        ArenaAllowMidJoin = config.Bind("ArenaAllowMidJoin", true);

        PainCatThrows = config.Bind("PainCatThrows", false);
        PainCatEgg = config.Bind("PainCatEgg", true);
        PainCatLizard = config.Bind("PainCatLizard", true);
        ArtificerParryDistanceMult = config.Bind("ArtificerParryDistanceMult", 0.3f);
        ArtificerStunDistanceMult = config.Bind("ArtificerStunDistanceMult", 0.5f);
        ArtificerParryLeniency = config.Bind("ArtificerParryLeniency", true);
        ArenaMonkShield = config.Bind("ArenaMonkShield", true);
        BlockMaul = config.Bind("BlockMaul", false);
        WeaverWatcher = config.Bind("WeaverWatcher", false);
        VoidMaster = config.Bind("VoidMaster", false);
        VoidSpawnLethalityFactor = config.Bind("VoidSpawnLethalityFactor", 3f);
        AmoebaDuration = config.Bind("AmoebaDuration", 7);
        AmoebaControl = config.Bind("AmoebaControl", false);
        FriendlyFire = config.Bind("FriendlyFire", false);

        GourmandLethalRoll = config.Bind("GourmandLethalRoll", true);
        GourmandLethalImpact = config.Bind("GourmandLethalImpact", true);

        ArenaWatcherRippleLevel = config.Bind("ArenaWatcherRippleLevel", 1);
        ArenaWatcherFullInvisibleInRippleSpace = config.Bind("ArenaWatcherFullInvisibleInRippleSpace", false);

        MartyrTeamColor = config.Bind("MartyrTeamColor", new Color(1, 0.49f, 0.49f));
        OutlawsTeamColor = config.Bind("OutlawsTeamColor", new Color(1, 1, 0.49f));
        DragonSlayersTeamColor = config.Bind("DragonSlayersTeamColor", new Color(0.49f, 1, 0.49f));
        ChieftainTeamColor = config.Bind("ChieftainTeamColor", new Color(0.49f, 0.49f, 1));

        MartyrTeamName = config.Bind("MartyrTeamName", "Martyrs");
        OutlawsTeamName = config.Bind("OutlawsTeamName", "Outlaws");
        DragonSlayersTeamName = config.Bind("DragonSlayersTeamName", "Dragonslayers");
        ChieftainTeamName = config.Bind("ChieftainTeamName", "Chieftains");
        TeamColorLerp = config.Bind("TeamColorLerp", 1f);
        ShowTeamScoreTotals = config.Bind("ShowTeamScoreTotals", false);


        SlugpupHellBackground = config.Bind("SlugpupHellBackground", false);

        WeaponCollisionFix = config.Bind("WeaponCollisionFix", true);
        EnableBees = config.Bind("EnableBees", true);
        EnableBombs = config.Bind("EnableBombs", true);
        EnableCorpseGrab = config.Bind("EnableCorpseGrab", true);
        EnableOverseer = config.Bind("EnableOverseer", false);

        ShowPing = config.Bind("ShowPing", false);
        ShowPingLocation = config.Bind("ShowPingLocation", 0);
        ScrollSpeed = config.Bind("ScrollSpeed", 10f);

        StoryItemSteal = config.Bind("StoryItemSteal", false);
        ArenaItemSteal = config.Bind("ArenaItemSteal", false);
        EnablePiggyBack = config.Bind("EnablePiggyBack", true);

        CountdownSafetyCatchTimer = config.Bind("CountdownSafetyCatchTimer", 300);
        JoiningTimeout = config.Bind("JoiningTimeout", 60);
        JoiningExtraInfo = config.Bind("JoiningExtraInfo", false);

        PickedIntroRoll = config.Bind("PickedIntroRoll", IntroRoll.Meadow);
        LobbyMusic = config.Bind("MeadowLobbyMusic", "default"); // Happy Two Year, Meadow

        LanUserName = config.Bind("LanUserName", "");
        UdpTimeout = config.Bind("UdpTimeout", UDPPeerManager.DefaultTimeoutMs);
        UdpHeartbeat = config.Bind("UdpHeartbeat", UDPPeerManager.DefaultHeartbeatMs);

        DisableMeadowPauseAnimation = config.Bind("DisableMeadowPauseAnimation", false);
        StopMovementWhileSpectateOverlayActive = config.Bind("StopMovementWhileSpectateOverlayActive", false);

        DevNightskySkin = config.Bind("DevNightskySkin", false);
        EnableAchievementsOnline = config.Bind("EnableAchievementsOnline", false);
        MeadowCoins = config.Bind("MeadowCoins", 0);

        boughtGoldenSkin = config.Bind("BoughtGoldenSkin", false);
        boughtRainbowCape = config.Bind("BoughtRainbowCape", false);
        boughtSantaHat = config.Bind("BoughtSantaHat", false);
        currentlyActiveCosmetic = config.Bind("CurrentlyActiveCosmetic", "none");
        currentlyActiveCosmeticSkin = config.Bind("CurrentlyActiveCosmeticSkin", "solid");
        currentlyActiveCustomCosmeticColor = config.Bind("currentlyActiveCustomCosmeticColor", Color.red);

        ArenaSurvivalScore = config.Bind("ArenaAliveScore", 1);
        ArenaKillScore = config.Bind("ArenaKillScore", 1);
        ArenaEmptyDeathScore = config.Bind("ArenaEmptyKillTagScore", 1);
        ArenaSpearHitScore = config.Bind("ArenaSpearHitScore", 1);
        ArenaFoodScore = config.Bind("ArenaFoodScore", 1);

        ArenaDenScore = config.Bind("ArenaDenScore", 0);
        ArenaDenType = config.Bind("ArenaDenType", ArenaSetup.GameTypeSetup.DenEntryRule.Standard);
        ChallengeID = config.Bind("ChallengeID", 1);
        CurrentLogLevel = config.Bind("logLevelSetting", RainMeadow.LogLevel.Info);
        ArenaUnhandledOptimizations = config.Bind("ArenaUnhandledOptimizations", false);
        ChallengeDenEjection = config.Bind("ChallengeDenEjection", true);
        GlobalMute = config.Bind("GlobalMute", false);
        ArenaFlairActive = config.Bind("ArenaFlairActive", 0);
        EnableMeadowCosmetics = config.Bind("EnableMeadowCosmetics", true);

        //DROWN
        DrownMaxCreatureCount = config.Bind("DrownMaxCreatures", 10);
        DrownPointsForSpear = config.Bind("DrownPointsForSpear", 1);
        DrownPointsForExplSpear = config.Bind("DrownPointsForExplSpear", 10);
        DrownPointsForBomb = config.Bind("DrownPointsForBomb", 10);
        DrownPointsForElectricSpear = config.Bind("PointsForElectricSpear", 12);

        DrownPointsForBoomerang = config.Bind("PointsForBoomerang", 15);

        DrownPointsForRespawn = config.Bind("DrownPointsForRespawn", 25);
        DrownPointsForDenOpen = config.Bind("DrownPointsForDenOpen", 100);
        DrownCreatureCleanup = config.Bind("DrownCreatureCleanup", 3);
        DrownPointsForRock = config.Bind("PointsForRock", 0);
        DrownStoreKey = config.Bind("DrownStoreKey", KeyCode.B);


        StoreItem1 = config.Bind("DrownStoreItem1", KeyCode.Alpha1);
        StoreItem2 = config.Bind("DrownStoreItem2", KeyCode.Alpha2);
        StoreItem3 = config.Bind("DrownStoreItem3", KeyCode.Alpha3);
        StoreItem4 = config.Bind("DrownStoreItem4", KeyCode.Alpha4);
        StoreItem5 = config.Bind("DrownStoreItem5", KeyCode.Alpha5);
        StoreItem6 = config.Bind("DrownStoreItem6", KeyCode.Alpha6);
        StoreItem7 = config.Bind("DrownStoreItem7", KeyCode.Alpha7);
        StoreItem8 = config.Bind("DrownStoreItem8", KeyCode.Alpha8);

        // Chat
        ChatLogKey = config.Bind("ChatLogKey", KeyCode.Comma);
        ChatButtonKey = config.Bind("ChatButtonKey", KeyCode.Return);
        ChatLogOnOff = config.Bind("ChatLogOnOff", true);
        ChatPing = config.Bind("ChatPing", true);
        ChatSound = config.Bind("ChatSound", false);

        ProfanityFilter = config.Bind("ProfanityFilter", true);

        ChatBgOpacity = config.Bind("ChatBgOpacity", 0.2f);
        ChatInactivityOpacity = config.Bind("ChatInactivityOpacity", 0.35f);
        ChatInactivityTimer = config.Bind("ChatInactivityTimer", 30);
        StreamerMode = config.Bind("StreamerMode", StreamMode.None);

        EnableChatStoryDeathNotification = config.Bind("EnableChatStoryDeathNotification", true);
        EnableChatStoryJoinNotification = config.Bind("EnableChatStoryJoinNotification", true);

        EnableChatArenaDeathNotification = config.Bind("EnableChatArenaDeathNotification", true);
        EnableChatArenaJoinNotification = config.Bind("EnableChatArenaJoinNotification", true);

        EnableChatLogErrorToggle = config.Bind("EnableChatLogErrorToggle", false);
        EnableChatRoundNotification = config.Bind("EnableChatRoundNotification", false);
        EnableChatSessionNotification = config.Bind("EnableChatSessionNotification", false);
        ClearChatEveryRound = config.Bind("ClearChatEveryRoundEnum", ChatClear.None);

        UseCustomChatUsernameColor = config.Bind("UseCustomChatUsernameColor", false);
        ChatTextDownscroll = config.Bind("ChatTextDownscroll", false);
        CurrentlyActiveChatUsernameColor = config.Bind("CurrentlyActiveChatUsernameColor", "FFFFFF");
    }

    List<ListItem> arenaFlairList = new List<ListItem>
    {
        new ListItem("0", "Default"),
        new ListItem("1", "Greedy"),
    };

    private List<ListItem> TranslationLanguageList(bool includeFollow)
    {
        var list = new List<ListItem>();
        if (includeFollow) list.Add(new ListItem("follow", Translate("Follow game language")));
        list.Add(new ListItem("chi", Translate("Chinese")));
        list.Add(new ListItem("eng", Translate("English")));
        list.Add(new ListItem("jap", Translate("Japanese")));
        list.Add(new ListItem("kor", Translate("Korean")));
        list.Add(new ListItem("rus", Translate("Russian")));
        list.Add(new ListItem("spa", Translate("Spanish")));
        list.Add(new ListItem("fre", Translate("French")));
        list.Add(new ListItem("por", Translate("Portuguese")));
        return list;
    }

    private void OpenMeadowConfigFile(string fileName)
    {
        string path = null;
        try { path = AssetManager.ResolveFilePath(fileName); } catch { }
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            try { path = Path.Combine(Custom.RootFolderDirectory(), fileName); } catch { }
        }
        Menu.Menu? menu = null;
        try { menu = RWCustom.Custom.rainWorld?.processManager?.currentMainLoop as Menu.Menu; } catch { }
        AndroidFileOpen.TryOpen(menu, path);
    }

    private void OpenOptionEditor(string title, string initial, int limit, Action<string?> onDone)
    {
        try { optionEditor?.Dispose(); } catch { }
        optionEditor = null;
        try
        {
            optionEditor = AndroidTextEditor.TryOpen(title, initial ?? "", false, TouchScreenKeyboardType.Default, limit, text =>
            {
                optionEditor = null;
                try { onDone(text); } catch { }
            });
            if (optionEditor == null)
            {
                try { UnityEngine.Debug.LogWarning("[AndroidExtras] option editor unavailable"); } catch { }
            }
        }
        catch (Exception e)
        {
            try { UnityEngine.Debug.LogWarning("[AndroidExtras] option editor failed: " + e.GetType().Name); } catch { }
        }
    }

    public override void Initialize()
    {
        try
        {
            OpTab opTab = new OpTab(this, Translate("General"));
            OpTab meadowTab = new OpTab(this, Translate("Meadow"));
            OpTab arenaTab = new OpTab(this, Translate("Arena"));
            OpTab storyTab = new OpTab(this, Translate("Story"));
            OpTab lanTab = new OpTab(this, Translate("LAN"));
            OpTab onlineTab = new OpTab(this, Translate("Gameplay"));
            OpTab chatTab = new OpTab(this, Translate("Chat"));
            OpTab peTab = new OpTab(this, Translate("PE settings"));
            OpTab keyTab = new OpTab(this, Translate("Keys"));
            OpTab msgTab = new OpTab(this, Translate("Messages"));
            OpTab translateTab = new OpTab(this, Translate("Translation"));
            msgTab.AddItems(new UIelement[] { new OpCheckBox(InviteGameNotify, new Vector2(10f, 570f)), new OpLabel(45f, 575f, Translate("InviteGameNotifyLabel")), new OpCheckBox(InvitePopup, new Vector2(10f, 520f)), new OpLabel(45f, 525f, Translate("InvitePopupLabel")),
                new OpCheckBox(FriendChatEnabled, new Vector2(10f, 470f)), new OpLabel(45f, 475f, Translate("FriendChatEnabledLabel")),
                new OpCheckBox(FriendChatPopup, new Vector2(10f, 420f)), new OpLabel(45f, 425f, Translate("FriendChatPopupLabel")),
                new OpCheckBox(FriendChatGameNotify, new Vector2(10f, 370f)), new OpLabel(45f, 375f, Translate("FriendChatGameNotifyLabel")),
                new OpCheckBox(FriendChatHistory, new Vector2(10f, 320f)), new OpLabel(45f, 325f, Translate("FriendChatHistoryLabel")),
                new OpKeyBinder(FriendChatKey, new Vector2(10f, 255f), new Vector2(150f, 30f)), new OpLabel(175f, 265f, Translate("FriendChatKeyLabel")),
                new OpCheckBox(FriendChatCache, new Vector2(10f, 200f)), new OpLabel(45f, 205f, Translate("FriendChatCacheLabel")),
                new OpCheckBox(RecordMetPlayers, new Vector2(10f, 150f)) { description = Translate("Record players you meet in rooms; shows encounter count on their profile.") }, new OpLabel(45f, 155f, Translate("RecordMetPlayersLabel")),
                new OpCheckBox(DownloadPlayerAvatars, new Vector2(10f, 102f)) { description = Translate("Download a player's Steam avatar and keep it locally (only when you open their profile).") }, new OpLabel(45f, 107f, Translate("DownloadPlayerAvatarsLabel")) });

            Tabs = new OpTab[] { opTab, meadowTab, arenaTab, storyTab, lanTab, onlineTab, chatTab, peTab, msgTab, translateTab, keyTab };


            // Gameplay Tab
            List<UIelement> meadowCheats;
            OpTextBox meadowCheatBox;
            OpSimpleButton cheatEmote;
            OpSimpleButton cheatSkin;
            OpSimpleButton cheatCharacter;
            OpSimpleButton cheatReset;
            float cheaty = 130f;
            OnlineGameplay = new UIelement[]
            {
                new OpLabel(10f, 550f, Translate("Gameplay"), bigText: true),
                new OpLabel(10f, 530f, Translate("Note: These inputs are not used in Meadow mode"), bigText: false),

                new OpLabel(10, 490f, Translate("Show usernames")),
                new OpKeyBinder(FriendsListKey, new Vector2(10f, 460f), new Vector2(150f, 30f)),

                new OpLabel(10, 430f, Translate("Pointing Key")),
                new OpKeyBinder(PointingKey, new Vector2(10f, 400f), new Vector2(150f, 30f)),

                new OpLabel(10, 370f, Translate("Key used for toggling spectator mode")),
                new OpKeyBinder(SpectatorKey, new Vector2(10f, 340f), new Vector2(150f, 30f)),

                new OpLabel(10f, 310, Translate("Player Menu Scroll Speed for Spectate, Story menu, Arena results. Default: <SCROLLSPEED>").Replace("<SCROLLSPEED>", ScrollSpeed.Value.ToString()), bigText: false),
                new OpTextBox(ScrollSpeed, new Vector2(10, 280), 160f)
                {
                    accept = OpTextBox.Accept.Float
                },

                new OpLabel(10f, 250f, Translate("Reduce visual distortions")),
                new OpCheckBox(ReduceScreenDistortion, new Vector2(10f, 225f)),

                new OpLabel(310f, 490f, Translate("Replace holding with toggling"), bigText: false),
                new OpCheckBox(FriendViewClickToActivate, new Vector2(310f, 465f)),

                new OpLabel(310, 435f, Translate("Stop Inputs While Spectating")),
                new OpCheckBox(StopMovementWhileSpectateOverlayActive, new Vector2(310f, 410)),

                new OpLabel(310, 380f, Translate("Use simpler slugcat indicator icons above usernames")),
                new OpCheckBox(MinimalistSlugIcon, 310, 355),
            };
            onlineTab.AddItems(OnlineGameplay);


            // Meadow Tab
            OnlineMeadowSettings = new UIelement[]
            {
                new OpLabel(10f, 550f, Translate("Meadow"), bigText: true),

                new OpLabel(10f, 505f, Translate("Disable Pause Menu Animation"), bigText: false),
                new OpCheckBox(DisableMeadowPauseAnimation, new Vector2(10f, 480f)),
                new OpLabel(40f, 480f, RWCustom.Custom.ReplaceLineDelimeters(Translate("If selected, disables the sway animation in the pause menu"))),

                meadowCheatBox = new OpTextBox(config.Bind("",""), new Vector2(10f, cheaty), 80f),
                new OpLabel(110f, cheaty, Translate("Input “cheats” to access cheats")),
                new OpLabel(110f, cheaty - 24f, Translate("Just make sure not to ruin the fun for yourself...")),
                new OpLabel(110f, cheaty - 48f, Translate("Emote and skin unlocks will affect the currently selected character")),

                cheatEmote = new OpSimpleButton(new Vector2(10f, cheaty - 80f), new Vector2(110f, 30f), Translate("Unlock Emote")) { greyedOut = MeadowProgression.NextUnlockableEmote() == null},
                cheatSkin = new OpSimpleButton(new Vector2(130f, cheaty - 80f), new Vector2(110f, 30f), Translate("Unlock Skin")) { greyedOut = MeadowProgression.NextUnlockableSkin() == null},
                cheatCharacter = new OpSimpleButton(new Vector2(250f, cheaty - 80f), new Vector2(110f, 30f), Translate("Unlock Character")) { greyedOut = MeadowProgression.NextUnlockableCharacter() == null},
                cheatReset = new OpSimpleButton(new Vector2(10f, cheaty - 120f), new Vector2(230f, 30f), Translate("Reset all progression")),
            };
            meadowCheats = OnlineMeadowSettings.Skip(OnlineMeadowSettings.IndexOf(meadowCheatBox) + 2).ToList();
            meadowCheats.ForEach(cheat => cheat.Hidden = true);
            meadowCheatBox.OnValueChanged += (UIconfig config, string value, string oldValue) => { if (value == "cheats") meadowCheats.ForEach(cheat => cheat.Show()); else meadowCheats.ForEach(cheat => cheat.Hide()); };
            cheatEmote.OnClick += (UIfocusable trigger) => { trigger.Menu.PlaySound(SoundID.HUD_Game_Over_Prompt); if (MeadowProgression.NextUnlockableEmote() != null) while (MeadowProgression.EmoteProgress() == null) ; (trigger as OpSimpleButton).greyedOut = MeadowProgression.NextUnlockableEmote() == null; };
            cheatSkin.OnClick += (UIfocusable trigger) => { trigger.Menu.PlaySound(SoundID.HUD_Game_Over_Prompt); if (MeadowProgression.NextUnlockableSkin() != null) while (MeadowProgression.SkinProgress() == null) ; (trigger as OpSimpleButton).greyedOut = MeadowProgression.NextUnlockableSkin() == null; };
            cheatCharacter.OnClick += (UIfocusable trigger) => { trigger.Menu.PlaySound(SoundID.HUD_Game_Over_Prompt); if (MeadowProgression.NextUnlockableCharacter() != null) while (MeadowProgression.CharacterProgress() == null) ; (trigger as OpSimpleButton).greyedOut = MeadowProgression.NextUnlockableCharacter() == null; };
            cheatReset.OnClick += (UIfocusable trigger) => { trigger.Menu.PlaySound(SoundID.HUD_Karma_Reinforce_Flicker); MeadowProgression.progressionData = null; MeadowProgression.LoadDefaultProgression(); cheatEmote.greyedOut = cheatSkin.greyedOut = cheatCharacter.greyedOut = false; };

            meadowTab.AddItems(OnlineMeadowSettings);


            // General Tab
            OpComboBox2 introroll;
            OpColorPicker cosmeticColor;
            OpComboBox2 currentlyActiveCosmeticbox;
            OpComboBox2 currentlyActiveCosmeticSkinbox;
            OpCheckBox rainbowCape;
            OpLabel rainbowCapeLabel;
            OpComboBox2 arenaFlair;


            OpComboBox2 music;
            OpLabel downpourWarning;
            OpLabel watcherWarning;

            OpSimpleButton editSyncRequiredModsButton;
            OpSimpleButton editBannedModsButton;
            OpSimpleButton editWhitelistModsButton;

            OpLabel devOptions;

            GeneralUIArrPlayerOptions = new UIelement[]
            {
                new OpLabel(10f, 550f, Translate("General"), bigText: true),
                devOptions = new OpLabel(410f, 560f, Translate("Dev options")),
                new OpCheckBox(DevNightskySkin, new Vector2(410f, 535f)),
                new OpLabel(440f, 535f, Translate("Nightsky Skin")),


                new OpLabel(10f, 490f, RWCustom.Custom.ReplaceLineDelimeters(Translate("Control which mods are permitted on clients by editing the files below.<LINE>Instructions included within. A non-empty whitelist replaces the banned list."))),
                editSyncRequiredModsButton = new OpSimpleButton(new Vector2(10f, 450f), new Vector2(150f, 30f), Translate("Edit High-Impact Mods")) { description = Translate("Open meadow-highimpactmods.txt for editing.") },
                editBannedModsButton = new OpSimpleButton(new Vector2(185f, 450f), new Vector2(150f, 30f), Translate("Edit Banned Mods")) { description = Translate("Open meadow-bannedmods.txt for editing.") },
                editWhitelistModsButton = new OpSimpleButton(new Vector2(360f, 450f), new Vector2(150f, 30f), Translate("Edit Whitelist")) { description = Translate("Open meadow-whitelistmods.txt for editing.") },


                new OpLabel(10, 370, Translate("Introroll")),
                introroll = new OpComboBox2(PickedIntroRoll, new Vector2(10, 340f), 160f, OpResourceSelector.GetEnumNames(null, typeof(IntroRoll)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()) { colorEdge = Menu.MenuColorEffect.rgbWhite },
                downpourWarning = new OpLabel(introroll.pos.x + 170, 340, Translate("Downpour DLC is not activated, vanilla intro will be used instead")),
                watcherWarning = new OpLabel(introroll.pos.x + 170, 340, Translate("Watcher DLC is not activated, vanilla intro will be used instead")),

                new OpLabel(10, 250, Translate("Lobby Music")),
                music = new OpComboBox2(LobbyMusic, new Vector2(10, 220f), 160f, SongsItemList()) { colorEdge = Menu.MenuColorEffect.rgbWhite },

                new OpLabel(10f, 190f, Translate("Cosmetic")),
                new OpLabel(210f, 190f, Translate("Cosmetic Skin")),
                currentlyActiveCosmeticbox = new OpComboBox2(currentlyActiveCosmetic, new Vector2(10f, 160f), 160f, CosmeticItemList()) { colorEdge = Menu.MenuColorEffect.rgbWhite },
                currentlyActiveCosmeticSkinbox = new OpComboBox2(currentlyActiveCosmeticSkin, new Vector2(210f, 160f), 160f, CosmeticSkinItemList()) { colorEdge = Menu.MenuColorEffect.rgbWhite },
                new OpLabel(410f, 250f, Translate("Cosmetic Color")),

                cosmeticColor = new OpColorPicker(currentlyActiveCustomCosmeticColor, new Vector2(410f, 90f)),

                new OpLabel(10f, 50f, Translate("Log Level")),
                new OpComboBox2(
                CurrentLogLevel,
                new Vector2(10f, 20f),
                160f,
                OpResourceSelector.GetEnumNames(null, typeof(RainMeadow.LogLevel)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()
                )
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite
                },

                new OpLabel(210f, 50f, Translate($"Lobby Joining Timeout (seconds)")),
                new OpTextBox(JoiningTimeout, new Vector2(210, 20f), 160f)
                {
                    accept = OpTextBox.Accept.Int
                },

                new OpLabel(410, 50, Translate("Lobby Joining Extra Info")),
                new OpCheckBox(JoiningExtraInfo, new Vector2(410, 20)),
            };
            if (!MatchmakingManager.instances.Values.OfType<MatchmakingManager>().Any(x => x.IsDev(OnlineManager.mePlayer.id)))
            {
                GeneralUIArrPlayerOptions.Skip(GeneralUIArrPlayerOptions.IndexOf(devOptions)).Take(3).Do(e => e.Hidden = true);
            }
            introroll.OnValueChanged += (UIconfig config, string value, string oldValue) =>
            {
                if (value == "Downpour" && !ModManager.MSC)
                {
                    downpourWarning.Show();
                }
                else downpourWarning.Hide();
                if (value == "Watcher" && !ModManager.Watcher)
                {
                    watcherWarning.Show();
                }

                else watcherWarning.Hide();
            };
            currentlyActiveCosmeticbox.OnChanged += () =>
            {
                currentlyActiveCosmeticSkinbox.bumpBehav.greyedOut = currentlyActiveCosmeticbox.value != "none";
                cosmeticColor.bumpBehav.greyedOut = currentlyActiveCosmeticbox.value != "none";
            };

            downpourWarning.Hidden = true;
            watcherWarning.Hidden = true;
            if (!ModManager.MSC && introroll.value == "Downpour")
            {
                downpourWarning.Hidden = false;
            }
            else if (!ModManager.Watcher && introroll.value == "Watcher")
            {
                watcherWarning.Hidden = false;
            }
            editSyncRequiredModsButton.OnClick += _ =>
            {
                try
                {
                    RainMeadowModManager.GetRequiredMods();
                    OpenMeadowConfigFile(RainMeadowModManager.SyncRequiredModsFileName);
                }
                catch (Exception e) { RainMeadow.Error(e); }
            };
            editBannedModsButton.OnClick += _ =>
            {
                try
                {
                    RainMeadowModManager.GetBannedMods();
                    OpenMeadowConfigFile(RainMeadowModManager.BannedOnlineModsFileName);
                }
                catch (Exception e) { RainMeadow.Error(e); }
            };
            editWhitelistModsButton.OnClick += _ =>
            {
                try
                {
                    RainMeadowModManager.GetWhitelistedMods();
                    OpenMeadowConfigFile(RainMeadowModManager.WhitelistedModsFileName);
                }
                catch (Exception e) { RainMeadow.Error(e); }
            };
            opTab.AddItems(GeneralUIArrPlayerOptions);


            // Story Tab
            OnlineStorySettings =
            [   new OpLabel(10f, 550f, Translate("Story"), bigText: true),

                new OpLabel(10f, 500, Translate("Ready to shelter/gate"), bigText: false),

                new OpCheckBox(ReadyToContinueToggle, new Vector2(10f, 470)),
                new OpLabel(40f, 470, RWCustom.Custom.ReplaceLineDelimeters(Translate("If selected, usernames and icons will allways appear onscreen for slugcats in a gate or shelter.")))
                {
                    verticalAlignment = OpLabel.LabelVAlignment.Center
                },

                new OpLabel(10f, 400, Translate("[Experimental Features]"), bigText: true),
                new OpLabel(10f, 380, Translate("WARNING: Experimental features may cause data corruption, back up your saves"), bigText: false),

                new OpLabel(10f, 350, Translate("Custom Story Slugcat:"), bigText: false),

                new OpCheckBox(SlugcatCustomToggle, new Vector2(160f, 350)),

                new OpLabel(40f, 320, RWCustom.Custom.ReplaceLineDelimeters(Translate("If selected, hosts can choose slugcat campaigns that are unstable.")))
                {
                    verticalAlignment = OpLabel.LabelVAlignment.Center
                },

                new OpCheckBox(StoryItemSteal, new Vector2(10, 260)),

                new OpLabel(40f, 260, RWCustom.Custom.ReplaceLineDelimeters(Translate("Steal items from other players in Story mode")))
                {
                    verticalAlignment = OpLabel.LabelVAlignment.Center
                },

                new OpLabel(new Vector2(40, 170), new(25, 25), Custom.ReplaceLineDelimeters(Translate("Gain achievements online")), FLabelAlignment.Left),
                new OpCheckBox(EnableAchievementsOnline, new Vector2(10, 170)),
            ];
            storyTab.AddItems(OnlineStorySettings);


            // Arena Tab
            OpLabel arenaSpoilerLabel, slugpupHellBackgroundLabel;
            OpHoldButton arenaSpoilerButton;
            OpCheckBox slugpupHellBackgroundCheckbox;

            OnlineArenaSettings =
            [
                new OpLabel(10f, 550f, Translate("Arena"), bigText: true),
                new OpLabel(10f, 520, Custom.ReplaceLineDelimeters(Translate("Match settings have been relocated to the arena lobby menu.<LINE>The remaining options just enable easter eggs."))),
                arenaSpoilerLabel = new OpLabel(10f, 480, Translate("The following option may contain spoilers for Saint's campaign."), bigText: false)
                {
                    color = new Color(0.85f, 0.35f, 0.4f)
                },
                arenaSpoilerButton = new OpHoldButton(new Vector2(10f, 445f), new Vector2(110, 30), Translate("OKIE DOKIE"))
                {
                    colorEdge = new Color(0.85f, 0.35f, 0.4f),
                },
                slugpupHellBackgroundLabel = new OpLabel(10f, 480, Translate("Slugpup: Rubicon background in select menu"), bigText: false),
                slugpupHellBackgroundCheckbox = new OpCheckBox(SlugpupHellBackground, new Vector2(10f, 455)),

                new OpLabel(10f, 400, Translate("Flair")),

                arenaFlair = new OpComboBox2(
                    ArenaFlairActive,
                    new Vector2(10f, 370),
                    160f,
                    arenaFlairList.Where(i =>
                        (i.displayName == "Default") ||
                        (i.displayName == "Greedy" && ArenaUnhandledOptimizations.Value)
                    ).ToList()
                )
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite
                },

                new OpLabel(10f, 340, Translate("Toggle Show Score")),
                new OpKeyBinder(ArenaToggleShowScoreKey, new Vector2(10f, 310f), new Vector2(150f, 30f), false),

                new OpLabel(10f, 280, Translate("Countdown Safety Time (ticks)")),
                new OpTextBox(CountdownSafetyCatchTimer, new Vector2(10f, 250), 160f)
                {
                    accept = OpTextBox.Accept.Int,
                    description = Translate("How long the countdown will wait for everyone to join. Default : 300 ticks (7.5s)")
                },

                new OpLabel(210f, 280, Translate("Arena Score Auto-Scroll")),
                new OpCheckBox(ArenaScoreAutoScroll, new Vector2(210f, 250)),
            ];
            UIelement[] arenaPotentialSpoilerSettings = [slugpupHellBackgroundLabel, slugpupHellBackgroundCheckbox];
            for (int i = 0; i < arenaPotentialSpoilerSettings.Length; i++) arenaPotentialSpoilerSettings[i].Hide();
            arenaTab.AddItems(OnlineArenaSettings);

            arenaSpoilerButton.OnPressDone += btn =>
            {
                OpTab.DestroyItems([arenaSpoilerButton, arenaSpoilerLabel]);
                for (int i = 0; i < arenaPotentialSpoilerSettings.Length; i++) arenaPotentialSpoilerSettings[i].Show();
            };
            arenaFlair.OnValueChanged += (UIconfig config, string value, string oldValue) =>
            {
                if (!int.TryParse(value, out int result))
                {
                    RainMeadow.Error("Error converting ArenaFlair to integer");
                    return;
                }
                ArenaFlairActive.Value = result;
                RainMeadow.Info($"Converted ArenaFlair to integer: {result}");
            };


            // LAN Tab
            OnlineLANSettings = new UIelement[7]
            {
                new OpLabel(10f, 550f, Translate("LAN"), bigText: true),
                new OpLabel(10f, 505, Translate("Username"), bigText: false),
                new OpTextBox(LanUserName, new Vector2(10f, 480), 160f)
                {
                    accept = OpTextBox.Accept.StringASCII
                },
                new OpLabel(10f, 455, Translate("UDP timeout (ms)"), bigText: false),
                new OpTextBox(UdpTimeout, new Vector2(10f, 420), 160f)
                {
                    accept = OpTextBox.Accept.Int
                },
                new OpLabel(10f, 395, Translate("UDP heartbeat (ms)"), bigText: false),
                new OpTextBox(UdpHeartbeat, new Vector2(10f, 370), 160f)
                {
                    accept = OpTextBox.Accept.Int
                }

            };
            lanTab.AddItems(OnlineLANSettings);

            // Chat Tab
            OpCheckBox useCustomChatColor;
            OpTextBox chatColor;
            OpRect chatColorPreview;

            OpTextBox chatBgOpacity;
            OpTextBox chatInactivityOpacity;
            OpTextBox chatInactivityTimer;

            OnlineChatSettings = [
                new OpLabel(10f, 550f, Translate("Chat"), bigText: true),

                new OpLabel(10f, 520f, Translate("Custom Chat Username Color")),
                useCustomChatColor = new OpCheckBox(UseCustomChatUsernameColor, new Vector2(10, 490)),
                chatColor = new OpTextBox(CurrentlyActiveChatUsernameColor, new Vector2(50, 490), 130f)
                {
                    greyedOut = !UseCustomChatUsernameColor.Value,
                    accept = OpTextBox.Accept.StringASCII
                },
                chatColorPreview = new OpRect(new Vector2(184, 490), new Vector2(24f, 24f), 1f),

                new OpLabel(10, 460, Translate("Streamer Mode")),
                new OpComboBox2(StreamerMode, new Vector2(10f, 430), 160f, OpResourceSelector.GetEnumNames(null, typeof(StreamMode)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()) { colorEdge = Menu.MenuColorEffect.rgbWhite },

                new OpLabel(210, 460, Translate("Chat Log Toggle")),
                new OpKeyBinder(ChatLogKey, new Vector2(210, 430), new Vector2(150f, 30f)),

                new OpLabel(410, 460, Translate("Chat Talk Button")),
                new OpKeyBinder(ChatButtonKey, new Vector2(410, 430), new Vector2(150f, 30f)),


                new OpLabel(10, 400, Translate("Chat Background Opacity")),
                chatBgOpacity = new OpTextBox(ChatBgOpacity, new Vector2(10, 373f), 90),

                new OpLabel(210, 400, Translate("Chat Inactivity Opacity")),
                chatInactivityOpacity = new OpTextBox(ChatInactivityOpacity, new Vector2(210, 373f), 90),

                new OpLabel(410, 400, Translate("Chat Inactivity Timer")),
                chatInactivityTimer = new OpTextBox(ChatInactivityTimer, new Vector2(410f, 373f), 90),


                new OpLabel(10, 330, Translate("Chat Log On/Off")),
                new OpCheckBox(ChatLogOnOff, new Vector2(10, 300)),

                new OpLabel(10, 270, Translate("Show Ping")),
                new OpCheckBox(ShowPing, new Vector2(10, 240)),


                new OpLabel(210, 330, Translate("Profanity Filter")),
                new OpCheckBox(ProfanityFilter, new Vector2(210, 300)),

                new OpLabel(210, 270, Translate("Global Mute")),
                new OpCheckBox(GlobalMute, new Vector2(210, 240)),


                new OpLabel(410, 330, Translate("Sound on Mention")),
                new OpCheckBox(ChatPing, new Vector2(410, 300)),

                new OpLabel(410, 270, Translate("Sound On New Message")),
                new OpCheckBox(ChatSound, new Vector2(410, 240)),


                new OpLabel(10, 200, Translate("Story") + " " + Translate("Death Notification")),
                new OpCheckBox(EnableChatStoryDeathNotification, new Vector2(10f, 170)),

                new OpLabel(10, 140, Translate("Story") + " " + Translate("Join Notification")),
                new OpCheckBox(EnableChatStoryJoinNotification, new Vector2(10, 110)),


                new OpLabel(210, 200, Translate("Arena") + " " + Translate("Death Notification")),
                new OpCheckBox(EnableChatArenaDeathNotification, new Vector2(210f, 170)),

                new OpLabel(210, 140, Translate("Arena") + " " + Translate("Join Notification")),
                new OpCheckBox(EnableChatArenaJoinNotification, new Vector2(210, 110)),


                new OpLabel(410, 200, Translate("Arena") + " " + Translate("Round Notification")),
                new OpCheckBox(EnableChatRoundNotification, new Vector2(410, 170)),

                new OpLabel(410, 140, Translate("Arena") + " " + Translate("Session Notification")),
                new OpCheckBox(EnableChatSessionNotification, new Vector2(410, 110)),


                new OpLabel(10, 70, Translate("Enable Chat Logging Toggle")),
                new OpCheckBox(EnableChatLogErrorToggle, new Vector2(10, 40)){ description = Translate("Enable chat logging toggle (enabled by SHIFT + [CHAT KEY]) to display incoming errors in the chat.") },

                new OpLabel(210, 70, Translate("Text Downscroll")),
                new OpCheckBox(ChatTextDownscroll, new Vector2(210, 40)),

                new OpLabel(410, 70, Translate("Clear On New Session")),
                new OpComboBox2(
                    ClearChatEveryRound,
                    new Vector2(410, 40),
                    160f,
                    OpResourceSelector.GetEnumNames(null, typeof(ChatClear)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()
                )
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite
                },
            ];
            useCustomChatColor.OnValueUpdate += (UIconfig config, string value, string oldValue) =>
            {
                chatColor.greyedOut = !bool.Parse(value);
            };
            chatColor.OnValueChanged += (UIconfig config, string value, string oldValue) =>
            {
                if (value.Length > 6)
                {
                    chatColor.value = value.Remove(6, value.Length - 6);
                }
                else if (value.Length < 6 && value.Length > 0)
                {
                    chatColor.value = oldValue;
                }
                if (value != "" && value.Any(c => !"0123456789abcdefABCDEF".Contains(c)))
                {
                    chatColor.value = oldValue;
                }
                CurrentlyActiveChatUsernameColor.Value = chatColor.value;
                chatColorPreview.colorFill = Utils.SafeHexToColor(chatColor.value);
            };
            chatColor.OnValueUpdate += (UIconfig config, string value, string oldValue) =>
            {
                if (value.Length == 6 && !value.Any(c => !"0123456789abcdefABCDEF".Contains(c)))
                {
                    chatColorPreview.colorFill = Utils.SafeHexToColor(value);
                }
                else
                {
                    chatColorPreview.colorFill = Utils.SafeHexToColor(CurrentlyActiveChatUsernameColor.Value);
                }
            };
            chatTab.AddItems(OnlineChatSettings);

            // ── PE 设置（安卓移植版独有）──
            var chatPrefixEditButton = new OpSimpleButton(new Vector2(168f, 40f), new Vector2(80f, 28f), Translate("Edit")) { description = Translate("Prefix every chat message you send with the text below (default [PE]).") };
            var chatPrefixProxyLocal = new HiddenTextConfigProxy(ChatPrefixText, ChatPrefixText.Value ?? "");
            chatPrefixProxy = chatPrefixProxyLocal;
            chatPrefixEditButton.OnClick += (_) => OpenOptionEditor(Translate("Chat prefix text"), chatPrefixProxyLocal.value ?? "", 32, value => { if (value != null) chatPrefixProxyLocal.value = value; });
            UIelement[] OnlinePESettings =
            [
                new OpLabel(10f, 580f, Translate("PE settings"), true),
                new OpLabel(10f, 552f, Translate("Chinese-style titles")),
                new OpCheckBox(PeChineseTitle, 10f, 526f) { description = Translate("When enabled, the top titles of Rain Meadow UI screens are drawn in Chinese style.") },
                new OpLabel(40f, 530f, Translate("When enabled, the top titles of Rain Meadow UI screens are drawn in Chinese style.")),

                // ── 邀请好友面板：刷新等待秒数 ──
                new OpLabel(10f, 470f, Translate("Invite refresh timeout (seconds)")),
                new OpTextBox(InviteRefreshSeconds, new Vector2(10f, 440f), 120f)
                {
                    accept = OpTextBox.Accept.Int,
                    description = Translate("How long to wait for friend presence when refreshing the invite list (2-30 seconds, default 5).")
                },
                // ── 后台静音音频保活 ──
                new OpLabel(10f, 380f, Translate("Play silent background audio (keep-alive)")),
                new OpCheckBox(PeKeepAliveAudio, 10f, 352f)
                {
                    description = Translate("Keeps the app considered as playing audio so Android is less likely to freeze or kill it in the background. Does not take audio focus.")
                },
                // ── 悬浮窗趣味小提示 ──
                new OpLabel(10f, 300f, Translate("Show fun tips")),
                new OpCheckBox(ShowFunTips, 10f, 272f) { description = Translate("Show or hide random fun tips in waiting and profile windows.") },
                // ── 启动时静默登录 ──
                new OpLabel(10f, 225f, Translate("Enable startup silent login")),
                new OpCheckBox(StartupSilentLoginEnabled, 10f, 197f) { description = Translate("Try silent Steam sign-in when the game menu appears. Failure is silent; the lobby will show the normal sign-in dialog if needed.") },
                new OpLabel(10f, 150f, Translate("Startup silent login delay (seconds)")),
                new OpTextBox(StartupSilentLoginDelaySeconds, new Vector2(10f, 118f), 120f)
                {
                    accept = OpTextBox.Accept.Float,
                    maxLength = 4,
                    description = Translate("Delay in seconds after the menu appears before trying silent login (default 1.5).")
                },
                // ── 发言前缀 ──
                new OpLabel(10f, 70f, Translate("Chat prefix")),
                new OpCheckBox(ChatPrefixEnabled, 10f, 42f) { description = Translate("Prefix every chat message you send with the text below (default [PE]).") },
                chatPrefixValueLabel = new OpLabel(new Vector2(52f, 46f), new Vector2(108f, 24f), "", FLabelAlignment.Left),
                chatPrefixEditButton,
                chatPrefixProxyLocal,
            ];
            peTab.AddItems(OnlinePESettings);

            // ── 自动翻译（游戏内聊天）──
            var translateTestButton = new OpSimpleButton(new Vector2(260f, 270f), new Vector2(180f, 30f), Translate("Test translation")) { description = Translate("Send a test message to the translation API and show the result.") };
            translateTestButton.OnClick += (_) => ChatTranslationService.RunTest();
            translateTestLabel = new OpLabel(260f, 238f, "");
            var markerEditButton = new OpSimpleButton(new Vector2(500f, 165f), new Vector2(80f, 28f), Translate("Edit")) { description = Translate("Text used as the translation marker (default [翻译]).") };
            var markerProxyLocal = new HiddenTextConfigProxy(AutoTranslateMarker, AutoTranslateMarker.Value ?? "");
            markerProxy = markerProxyLocal;
            markerEditButton.OnClick += (_) => OpenOptionEditor(Translate("Translation marker text"), markerProxyLocal.value ?? "", 64, value => { if (value != null) markerProxyLocal.value = value; });
            markerValueLabel = new OpLabel(260f, 172f, "");
            var customFormatEditButton = new OpSimpleButton(new Vector2(500f, 100f), new Vector2(80f, 28f), Translate("Edit")) { description = Translate("Used when style is Custom. %a = original, %b = translated text (with marker/delay).") };
            var customFormatProxyLocal = new HiddenTextConfigProxy(AutoTranslateCustomFormat, AutoTranslateCustomFormat.Value ?? "%a %b");
            customFormatProxy = customFormatProxyLocal;
            customFormatEditButton.OnClick += (_) => OpenOptionEditor(Translate("Custom format (%a = original, %b = translation)"), customFormatProxyLocal.value ?? "%a %b", 100, value => { if (value != null) customFormatProxyLocal.value = value; });
            customFormatValueLabel = new OpLabel(260f, 107f, "");
            UIelement[] TranslationSettings =
            [
                new OpLabel(10f, 580f, Translate("Translation"), true),

                new OpLabel(10f, 545f, Translate("Enable automatic translation")),
                new OpCheckBox(AutoTranslateEnabled, new Vector2(10f, 515f)) { description = Translate("Enable automatic translation for in-game chat.") },

                new OpLabel(10f, 475f, Translate("Receive translation target language")),
                new OpComboBox2(AutoTranslateReceiveLanguage, new Vector2(10f, 440f), 210f, TranslationLanguageList(true))
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite,
                    description = Translate("Language for translating received chat messages. Follow game language uses the game's language.")
                },

                new OpLabel(10f, 400f, Translate("Translate my outgoing messages")),
                new OpCheckBox(AutoTranslateReflect, new Vector2(10f, 370f)) { description = Translate("Also translate the messages you send (using the outgoing target language below).") },

                new OpLabel(10f, 330f, Translate("Outgoing translation target language")),
                new OpComboBox2(AutoTranslateTargetLanguage, new Vector2(10f, 295f), 210f, TranslationLanguageList(false))
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite,
                    description = Translate("Language that your outgoing chat messages are translated into.")
                },

                new OpLabel(10f, 255f, Translate("Translation display style")),
                new OpComboBox2(AutoTranslateStyle, new Vector2(10f, 220f), 210f, new List<ListItem>
                {
                    new ListItem("bracket", Translate("Brackets")),
                    new ListItem("splice", Translate("Splice")),
                    new ListItem("custom", Translate("Custom format")),
                    new ListItem("double", Translate("Double send")),
                    new ListItem("replace", Translate("Strong replace")),
                })
                {
                    colorEdge = Menu.MenuColorEffect.rgbWhite,
                    description = Translate("How translated messages are displayed or sent.")
                },

                // 左列新增控件
                new OpLabel(10f, 170f, Translate("Show translation latency")),
                new OpCheckBox(AutoTranslateShowDelay, new Vector2(10f, 142f)) { description = Translate("Append the translation latency like (516ms) after translated text.") },

                new OpLabel(10f, 105f, Translate("Show translation marker")),
                new OpCheckBox(AutoTranslateShowMarker, new Vector2(10f, 77f)) { description = Translate("Put a marker before translated text.") },

                new OpLabel(10f, 42f, Translate("Aggressive mode")),
                new OpCheckBox(AutoTranslateAggressive, new Vector2(10f, 15f)) { description = Translate("Translate short slang and abbreviations by meaning (e.g. afk).") },

                // 右列新增控件（中文/特殊符号输入用系统输入框，避免 Remix OpTextBox 只允许 ASCII）
                new OpLabel(260f, 200f, Translate("Translation marker text")),
                markerValueLabel,
                markerEditButton,
                new OpLabel(260f, 135f, Translate("Custom format (%a = original, %b = translation)")),
                customFormatValueLabel,
                customFormatEditButton,
                new OpLabel(260f, 68f, Translate("Translation timeout (seconds)")),
                new OpTextBox(AutoTranslateTimeoutSeconds, new Vector2(260f, 36f), 100f)
                {
                    accept = OpTextBox.Accept.Int,
                    maxLength = 2,
                    description = Translate("Discard a translation if it takes longer than this many seconds.")
                },

                new OpLabel(260f, 545f, Translate("Translation API URL")),
                new OpTextBox(TranslationApiUrl, new Vector2(260f, 505f), 320f)
                {
                    maxLength = 300,
                    description = Translate("OpenAI-compatible API URL (base URL or full endpoint)")
                },
                new OpLabel(260f, 465f, Translate("Translation API key")),
                new OpTextBox(TranslationApiKey, new Vector2(260f, 425f), 320f)
                {
                    maxLength = 300,
                    description = Translate("API key for translation service")
                },
                new OpLabel(260f, 385f, Translate("Translation model")),
                new OpTextBox(TranslationApiModel, new Vector2(260f, 345f), 320f)
                {
                    maxLength = 120,
                    description = Translate("Model name used for translation (e.g. deepseek-chat, gpt-4o-mini)")
                },
                translateTestButton,
                translateTestLabel,
                markerProxyLocal,
                customFormatProxyLocal,
            ];
            translateTab.AddItems(TranslationSettings);
            UIelement[] KeySettings =
            [
                new OpLabel(10.0f, 560f, Translate("Chat Button")),
                new OpLabel(10.0f, 524f, Translate("Position X")),
                new OpSlider(ChatButtonXPct, new Vector2(10.0f, 496f), 130),
                new OpLabel(10.0f, 456f, Translate("Position Y")),
                new OpSlider(ChatButtonYPct, new Vector2(10.0f, 428f), 130),
                new OpLabel(10.0f, 388f, Translate("Size")),
                new OpSlider(ChatButtonScalePct, new Vector2(10.0f, 360f), 130),
                new OpLabel(10.0f, 320f, Translate("Opacity")),
                new OpSlider(ChatButtonAlphaPct, new Vector2(10.0f, 292f), 130),
                new OpLabel(10.0f, 250f, Translate("Toggle Key")),
                new OpKeyBinder(ChatButtonToggleKey, new Vector2(10.0f, 222f), new Vector2(120f, 28f)),
                new OpCheckBox(ChatButtonEnabled, new Vector2(10.0f, 170f)),
                new OpLabel(42.0f, 178f, Translate("Enable virtual button")),
                new OpCheckBox(ChatButtonPassThrough, new Vector2(10.0f, 125f)),
                new OpLabel(42.0f, 133f, Translate("Pass through to game")),
                new OpLabel(160.0f, 560f, Translate("Name Button")),
                new OpLabel(160.0f, 524f, Translate("Position X")),
                new OpSlider(NameButtonXPct, new Vector2(160.0f, 496f), 130),
                new OpLabel(160.0f, 456f, Translate("Position Y")),
                new OpSlider(NameButtonYPct, new Vector2(160.0f, 428f), 130),
                new OpLabel(160.0f, 388f, Translate("Size")),
                new OpSlider(NameButtonScalePct, new Vector2(160.0f, 360f), 130),
                new OpLabel(160.0f, 320f, Translate("Opacity")),
                new OpSlider(NameButtonAlphaPct, new Vector2(160.0f, 292f), 130),
                new OpLabel(160.0f, 250f, Translate("Toggle Key")),
                new OpKeyBinder(NameButtonToggleKey, new Vector2(160.0f, 222f), new Vector2(120f, 28f)),
                new OpCheckBox(NameButtonEnabled, new Vector2(160.0f, 170f)),
                new OpLabel(192.0f, 178f, Translate("Enable virtual button")),
                new OpCheckBox(NameButtonPassThrough, new Vector2(160.0f, 125f)),
                new OpLabel(192.0f, 133f, Translate("Pass through to game")),
                new OpLabel(310.0f, 560f, Translate("Spectate Button")),
                new OpLabel(310.0f, 524f, Translate("Position X")),
                new OpSlider(SpecButtonXPct, new Vector2(310.0f, 496f), 130),
                new OpLabel(310.0f, 456f, Translate("Position Y")),
                new OpSlider(SpecButtonYPct, new Vector2(310.0f, 428f), 130),
                new OpLabel(310.0f, 388f, Translate("Size")),
                new OpSlider(SpecButtonScalePct, new Vector2(310.0f, 360f), 130),
                new OpLabel(310.0f, 320f, Translate("Opacity")),
                new OpSlider(SpecButtonAlphaPct, new Vector2(310.0f, 292f), 130),
                new OpLabel(310.0f, 250f, Translate("Toggle Key")),
                new OpKeyBinder(SpecButtonToggleKey, new Vector2(310.0f, 222f), new Vector2(120f, 28f)),
                new OpCheckBox(SpecButtonEnabled, new Vector2(310.0f, 170f)),
                new OpLabel(342.0f, 178f, Translate("Enable virtual button")),
                new OpCheckBox(SpecButtonPassThrough, new Vector2(310.0f, 125f)),
                new OpLabel(342.0f, 133f, Translate("Pass through to game")),
                new OpLabel(460.0f, 560f, Translate("Friend Button")),
                new OpLabel(460.0f, 524f, Translate("Position X")),
                new OpSlider(FriendButtonXPct, new Vector2(460.0f, 496f), 130),
                new OpLabel(460.0f, 456f, Translate("Position Y")),
                new OpSlider(FriendButtonYPct, new Vector2(460.0f, 428f), 130),
                new OpLabel(460.0f, 388f, Translate("Size")),
                new OpSlider(FriendButtonScalePct, new Vector2(460.0f, 360f), 130),
                new OpLabel(460.0f, 320f, Translate("Opacity")),
                new OpSlider(FriendButtonAlphaPct, new Vector2(460.0f, 292f), 130),
                new OpLabel(460.0f, 250f, Translate("Toggle Key")),
                new OpKeyBinder(FriendButtonToggleKey, new Vector2(460.0f, 222f), new Vector2(120f, 28f)),
                new OpCheckBox(FriendButtonEnabled, new Vector2(460.0f, 170f)),
                new OpLabel(492.0f, 178f, Translate("Enable virtual button")),
                new OpCheckBox(FriendButtonPassThrough, new Vector2(460.0f, 125f)),
                new OpLabel(492.0f, 133f, Translate("Pass through to game")),
            ];
            keyTab.AddItems(KeySettings);
            var uiSliders = KeySettings.OfType<OpSlider>().ToArray();
            var uiBinders = KeySettings.OfType<OpKeyBinder>().ToArray();
            var reset0 = new OpSimpleButton(new Vector2(10.0f, 70f), new Vector2(130f, 28f), Translate("Reset")) { description = Translate("Reset this virtual button's position, size, opacity and hotkey to defaults.") };
            reset0.OnClick += _ =>
            {
                if (uiSliders.Length > 0) uiSliders[0].value = "50";
                if (uiSliders.Length > 1) uiSliders[1].value = "0";
                if (uiSliders.Length > 2) uiSliders[2].value = "100";
                if (uiSliders.Length > 3) uiSliders[3].value = "100";
                if (uiBinders.Length > 0) uiBinders[0].value = "F8";
            };
            keyTab.AddItems(reset0);
            var reset1 = new OpSimpleButton(new Vector2(160.0f, 70f), new Vector2(130f, 28f), Translate("Reset")) { description = Translate("Reset this virtual button's position, size, opacity and hotkey to defaults.") };
            reset1.OnClick += _ =>
            {
                if (uiSliders.Length > 4) uiSliders[4].value = "50";
                if (uiSliders.Length > 5) uiSliders[5].value = "100";
                if (uiSliders.Length > 6) uiSliders[6].value = "100";
                if (uiSliders.Length > 7) uiSliders[7].value = "100";
                if (uiBinders.Length > 1) uiBinders[1].value = "F7";
            };
            keyTab.AddItems(reset1);
            var reset2 = new OpSimpleButton(new Vector2(310.0f, 70f), new Vector2(130f, 28f), Translate("Reset")) { description = Translate("Reset this virtual button's position, size, opacity and hotkey to defaults.") };
            reset2.OnClick += _ =>
            {
                if (uiSliders.Length > 8) uiSliders[8].value = "8";
                if (uiSliders.Length > 9) uiSliders[9].value = "100";
                if (uiSliders.Length > 10) uiSliders[10].value = "100";
                if (uiSliders.Length > 11) uiSliders[11].value = "100";
                if (uiBinders.Length > 2) uiBinders[2].value = "F6";
            };
            keyTab.AddItems(reset2);
            var reset3 = new OpSimpleButton(new Vector2(460.0f, 70f), new Vector2(130f, 28f), Translate("Reset")) { description = Translate("Reset this virtual button's position, size, opacity and hotkey to defaults.") };
            reset3.OnClick += _ =>
            {
                if (uiSliders.Length > 12) uiSliders[12].value = "92";
                if (uiSliders.Length > 13) uiSliders[13].value = "100";
                if (uiSliders.Length > 14) uiSliders[14].value = "100";
                if (uiSliders.Length > 15) uiSliders[15].value = "100";
                if (uiBinders.Length > 3) uiBinders[3].value = "F5";
            };
            keyTab.AddItems(reset3);
            keyTab.AddItems(new OpCheckBox(ButtonFlickerOnPress, new Vector2(10f, 22f)) { description = Translate("Flicker (hide) the virtual button while it is pressed (applies to all buttons).") });
            keyTab.AddItems(new OpLabel(42f, 30f, Translate("Flicker buttons on press")));
        }

        catch (Exception ex)
        {
            RainMeadow.Error("Error opening RainMeadow Options Menu" + ex);
        }
    }

    public override void Update()
    {
        try
        {
            if (optionEditor != null) optionEditor.Update();
            if (markerValueLabel != null)
            {
                string mv = (markerProxy != null ? markerProxy.value : AutoTranslateMarker.Value) ?? "";
                string shown = string.IsNullOrEmpty(mv) ? "—" : mv;
                if (shown.Length > 16) shown = shown.Substring(0, 16) + "…";
                if (markerValueLabel.text != shown) { markerValueShown = shown; markerValueLabel.text = shown; }
            }
            if (customFormatValueLabel != null)
            {
                string fv = (customFormatProxy != null ? customFormatProxy.value : AutoTranslateCustomFormat.Value) ?? "";
                string shown = string.IsNullOrEmpty(fv) ? "—" : fv;
                if (shown.Length > 16) shown = shown.Substring(0, 16) + "…";
                if (customFormatValueLabel.text != shown) { customFormatValueShown = shown; customFormatValueLabel.text = shown; }
            }
            if (chatPrefixValueLabel != null)
            {
                string pv = (chatPrefixProxy != null ? chatPrefixProxy.value : ChatPrefixText.Value) ?? "";
                string shown = string.IsNullOrEmpty(pv) ? "—" : pv;
                if (shown.Length > 6) shown = shown.Substring(0, 6) + "…";
                if (chatPrefixValueLabel.text != shown) { chatPrefixValueShown = shown; chatPrefixValueLabel.text = shown; }
            }
            if (translateTestLabel != null)
            {
                string s = ChatTranslationService.TestStatus ?? "";
                if (s != translateTestShown)
                {
                    translateTestShown = s;
                    string shown = s;
                    if (shown.Length > 44) shown = shown.Substring(0, 44) + "…";
                    translateTestLabel.text = string.IsNullOrEmpty(shown) ? "" : Translate("Test result:") + " " + shown;
                }
            }
        }
        catch { }
    }

    private const string DefaultLobbyMusic = "Fretting"; // Happy Two Year, Meadow
    public bool GetLobbyMusic(out string result)
    {
        if (LobbyMusic.Value == "default")
        {
            result = DefaultLobbyMusic;
            return true;
        }
        if (LobbyMusic.Value == "none")
        {
            result = null;
            return false;
        }
        if (GetSongNames().Contains(LobbyMusic.Value))
        {
            result = LobbyMusic.Value;
            return true;
        }
        result = null;
        return false;
    }

    private static List<ListItem> SongsItemList()
    {
        int i = -1;
        return
        [
            new ListItem
            {
                displayName = Translate("Default"),
                name = "default",
                value = i++
            },
            new ListItem
            {
                displayName = Translate("None"),
                name = "none",
                value = i++
            },
            .. GetSongNames().Select(songName => new ListItem
            {
                displayName = songName,
                name = songName,
                value = i++
            }),
        ];
    }

    private List<ListItem> CosmeticItemList()
    {
        var items = new List<ListItem>
        {
            new ListItem
            {
                displayName = Translate("None"),
                name = "none",
                value = 0
            }
        };

        if (OnlineManager.mePlayer != null)
        {
            foreach (var cosmetic in CosmeticManager.AvailableCosmetics(OnlineManager.mePlayer.id))
            {
                items.Add(new ListItem
                {
                    displayName = Translate(cosmetic),
                    name = cosmetic,
                    value = items.Count
                });
            }
        }

        return items;
    }

    private List<ListItem> CosmeticSkinItemList()
    {
        var items = new List<ListItem>();

        if (OnlineManager.mePlayer != null)
        {
            foreach (var skin in CosmeticManager.AvailableCosmeticSkins(OnlineManager.mePlayer.id))
            {
                items.Add(new ListItem
                {
                    displayName = Translate(skin),
                    name = skin,
                    value = items.Count
                });
            }
        }

        if (!items.Any())
        {
            items.Add(new ListItem
            {
                displayName = Translate("solid"),
                name = "solid",
                value = 0
            });
        }

        return items;
    }

    /// <summary>给大厅主界面的上一首/下一首按钮用：可播放的雨甸音乐列表。</summary>
    internal static List<string> GetLobbySongNames() => GetSongNames();

    private static List<string> GetSongNames()
    {
        string[] rawDirData = AssetManager.ListDirectory("Music/Songs");
        List<string> allOggFiles = new List<string>();

        for (int j = 0; j < rawDirData.Length; j++)
        {
            string fileName = rawDirData[j];

            if (fileName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                string[] nameParts = fileName.Split(Path.DirectorySeparatorChar);
                string cleanFileNameWithExtension = nameParts[nameParts.Length - 1];

                int extensionIndex = cleanFileNameWithExtension.LastIndexOf('.');

                string cleanFileName = cleanFileNameWithExtension.Substring(0, extensionIndex);
                allOggFiles.Add(cleanFileName);
            }
        }
        return allOggFiles;
    }
}

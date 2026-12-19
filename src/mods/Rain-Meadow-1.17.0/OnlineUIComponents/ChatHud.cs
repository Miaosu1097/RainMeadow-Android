using System;
using HUD;
using UnityEngine;

namespace RainMeadow
{
    public class ChatHud : HudPart
    {
        private TextPrompt textPrompt;
        public RoomCamera camera;
        private RainWorldGame game;
        private ChatLogOverlay? chatLogOverlay;
        private ChatInputOverlay? chatInputOverlay;
        private readonly AndroidChatButton? androidChatButton;
        private readonly AndroidNameButton? androidNameButton;
        private readonly AndroidTranslateButton? androidTranslateButton;
        private readonly AndroidSpectateButton? androidSpectateButton;
        private readonly AndroidFriendButton? androidFriendButton;
        public bool chatInputActive => chatInputOverlay is not null;
        public bool showChatLog = false;

        public float logScrollPos = RainMeadow.rainMeadowOptions.ChatTextDownscroll.Value ? 0 : -1;

        public bool ShouldForceCloseChat => game.pauseMenu != null || camera.hud?.map?.visible == true || slatedForDeletion;
        public bool InGameTransition => game.processActive || game.manager.upcomingProcess != null;
        public static bool isLogToggled
        {
            get => RainMeadow.rainMeadowOptions.ChatLogOnOff.Value;
            set => RainMeadow.rainMeadowOptions.ChatLogOnOff.Value = value;
        }
        public ChatHud(RoomCamera camera) : base(RMOverlayHUD.GetOverlay())
        {
            this.textPrompt = camera.hud.textPrompt;
            this.camera = camera;
            this.game = camera.game;
            ChatLogManager.MessageLogged += OnMessageLogged;
            if (Application.platform == RuntimePlatform.Android)
            {
                androidChatButton = Futile.instance.gameObject.AddComponent<AndroidChatButton>();
                androidChatButton.Initialize(this, hud.rainWorld.inGameTranslator.Translate("Chat"));
                androidNameButton = Futile.instance.gameObject.AddComponent<AndroidNameButton>();
                androidNameButton.Initialize(game, hud.rainWorld.inGameTranslator.Translate("PE Name"));
                androidNameButton.Bind(() => CanOpenAndroidChat);
                androidTranslateButton = Futile.instance.gameObject.AddComponent<AndroidTranslateButton>();
                androidTranslateButton.Initialize(game, hud.rainWorld.inGameTranslator.Translate("PE Translate"));
                androidTranslateButton.Bind(() => CanOpenAndroidChat);
                androidSpectateButton = Futile.instance.gameObject.AddComponent<AndroidSpectateButton>();
                androidSpectateButton.Initialize(game, hud.rainWorld.inGameTranslator.Translate("PE Spectate"));
                androidSpectateButton.Bind(() => CanOpenAndroidChat);
                androidFriendButton = Futile.instance.gameObject.AddComponent<AndroidFriendButton>();
                androidFriendButton.Initialize(game, hud.rainWorld.inGameTranslator.Translate("Friend"));
                androidFriendButton.Bind(() => CanOpenAndroidChat);
            }
            ChatLogManager.MessagesCleared += OnMessagesCleared;
            if (!ChatLogManager.shownChatTutorial)
            {
                if (androidChatButton == null)
                    this.textPrompt.AddMessage(hud.rainWorld.inGameTranslator.Translate("Press '") + (RainMeadow.rainMeadowOptions.ChatButtonKey.Value) + hud.rainWorld.inGameTranslator.Translate("' to chat, press '") + (RainMeadow.rainMeadowOptions.ChatLogKey.Value) + hud.rainWorld.inGameTranslator.Translate("' to toggle the chat log"), 60, 320, true, true);
                ChatLogManager.shownChatTutorial = true;
            }

            if (isLogToggled)
            {
                RainMeadow.Debug("creating log");
                chatLogOverlay = new ChatLogOverlay(this);
                showChatLog = true;
            }

            ChatTextBox.OnShutDownRequest += ShutDownChatInput;
        }

        public void ClearMessageFromClientOptions()
        {
            if (RainMeadow.rainMeadowOptions.ClearChatEveryRound.Value == RainMeadowOptions.ChatClear.Death)
            {
                ClearMessages(x => x.User == ChatLogManager.TypeToSysMesSignature(ChatLogManager.SystemMessageType.CreatureDeath));
            }
            else if (RainMeadow.rainMeadowOptions.ClearChatEveryRound.Value == RainMeadowOptions.ChatClear.System)
            {
                ClearMessages(x => ChatLogManager.IsUserSystemSignature(x.User));
            }
            else if (RainMeadow.rainMeadowOptions.ClearChatEveryRound.Value == RainMeadowOptions.ChatClear.All)
            {
                ClearMessages(x => true);
            }
        }
        public void ClearMessages(Predicate<(string User, string Message)> match)
        {
            ChatLogManager.chatLog.RemoveAll(match);
            if (chatLogOverlay is not null) ShutDownChatLog(); // clear the UI
            if (showChatLog && chatLogOverlay == null && !ShouldForceCloseChat)
            {
                chatLogOverlay = new ChatLogOverlay(this);
            }
        }
        public void UpdateCamera(RoomCamera camera)
        {
            this.camera = camera;
            this.game = camera.game;
            this.textPrompt = camera.hud.textPrompt;
        }

        public void OnMessageLogged(string user, string message)
        {
            if (OnlineManager.lobby == null) return;
            if (ChatLogManager.ShouldMuteMessageFromUser(user)) return;

            MatchmakingManager.currentInstance.FilterMessage(ref message);
            if (ChatLogManager.ShouldPingFromMessage(user, message))
            {
                camera.virtualMicrophone.PlaySound(RainMeadow.Ext_SoundID.RM_Slugcat_Call, 0, 1f, 1.2f);
            }
            if (chatLogOverlay != null)
            {
                if (ChatLogManager.ShouldMakeSoundFromMessage(user, message, out bool quiet))
                {
                    camera.virtualMicrophone.PlaySound(
                        quiet ? SoundID.MENU_First_Scroll_Tick : SoundID.MENU_Scroll_Tick,
                        0,
                        quiet ? 0.7f : 1.5f,
                        quiet ? 0.7f : 0.6f
                    );
                }
                bool shouldGoDown = chatLogOverlay.scroller.IsAtBoundary(UI.Systems.ScrollSystem.Direction.Bottom);
                chatLogOverlay.UpdateLogDisplay();
                if (shouldGoDown) chatLogOverlay.scroller.MoveToBoundary(UI.Systems.ScrollSystem.Direction.Bottom, true);
            }
        }

        internal bool CanOpenAndroidChat => !chatInputActive && OnlineManager.lobby != null
            && MatchmakingManager.currentInstance.canSendChatMessages
            && game.manager.currentMainLoop == game && game.manager.upcomingProcess == null
            && !textPrompt.pausedMode && !ShouldForceCloseChat;
        internal void OpenAndroidChat()
        {
            if (!CanOpenAndroidChat) return;
            if (OpenChatInput().chat.TryOpenAndroidEditor(ShutDownChatInput)) return;
            ShutDownChatInput();
            textPrompt.AddMessage(hud.rainWorld.inGameTranslator.Translate("Android keyboard unavailable."),
                0, 160, true, true);
        }
        private ChatInputOverlay OpenChatInput()
        {
            RainMeadow.Debug("creating input");
            var input = new ChatInputOverlay();
            chatInputOverlay = input;
            chatLogOverlay ??= new ChatLogOverlay(this);
            return input;
        }
        public void OnMessagesCleared(Predicate<(string User, string Message)> match)
        {
            ClearMessages(match);
        }

        public override void Draw(float timeStacker)
        {
            base.Draw(timeStacker);
            if (chatInputOverlay is null && Input.GetKeyDown(RainMeadow.rainMeadowOptions.ChatLogKey.Value))
            {
                if (chatLogOverlay is not null)
                {
                    ShutDownChatLog();
                    showChatLog = false;
                    isLogToggled = false;
                }
                else if (!textPrompt.pausedMode && !ShouldForceCloseChat)
                {
                    RainMeadow.Debug("creating log");
                    chatLogOverlay = new ChatLogOverlay(this);
                    showChatLog = true;
                    isLogToggled = true;
                }
            }
            if (Input.GetKeyDown(RainMeadow.rainMeadowOptions.ChatButtonKey.Value))
            {
                // RainMeadow.Debug($"Chat button pressed ! Input is [{chatInputOverlay}], can chat is <{InGameTransition || !textPrompt.pausedMode}><{!ShouldForceCloseChat}>");
                if (chatInputOverlay is null && (InGameTransition || !textPrompt.pausedMode) && !ShouldForceCloseChat)
                {
                    if (ChatTextBox.AnyShift && RainMeadow.rainMeadowOptions.EnableChatLogErrorToggle.Value)
                    {
                        ChatLogManager.ToggleLogErrorInChat();
                    }
                    else
                    {
                        // 安卓：按聊天快捷键直接弹系统原生输入框（可输入中文），
                        // 不再先进游戏内文本框（外接键盘/触屏都适用）
                        if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android)
                            OpenAndroidChat();
                        else
                            OpenChatInput();
                    }
                }
            }

            if (chatInputActive && chatLogOverlay != null)
            {
                bool lastBlockInput = ChatTextBox.blockInput;
                ChatTextBox.blockInput = false;
                if (!ChatTextBox.AnyCtrl)
                {
                    if (Input.GetKey(KeyCode.UpArrow) && chatLogOverlay.scroller.CanScrollToBoundary(UI.Systems.ScrollSystem.Direction.Top))
                        chatLogOverlay.scroller.AddScroll(1, UI.Systems.ScrollSystem.Direction.Top, true);
                    else if (Input.GetKey(KeyCode.DownArrow) && chatLogOverlay.scroller.CanScrollToBoundary(UI.Systems.ScrollSystem.Direction.Bottom))
                        chatLogOverlay.scroller.AddScroll(1, UI.Systems.ScrollSystem.Direction.Bottom, true);
                }
                ChatTextBox.blockInput = lastBlockInput;
            }

            chatLogOverlay?.GrafUpdate(timeStacker);
            chatInputOverlay?.GrafUpdate(timeStacker);

        }
        public void ShutDownChatLog()
        {
            RainMeadow.DebugMe();
            if (chatLogOverlay != null)
            {
                logScrollPos = chatLogOverlay.scroller.DownScrollOffset == chatLogOverlay.scroller.MaxDownScroll ? -1 : chatLogOverlay.scroller.DownScrollOffset;
                chatLogOverlay.RemoveSprites();
                chatLogOverlay = null;
            }
        }
        public void ShutDownChatInput()
        {
            RainMeadow.DebugMe();
            if (chatInputOverlay != null)
            {
                if (!string.IsNullOrEmpty(ChatTextBox.lastSentMessage) && chatLogOverlay != null) chatLogOverlay.scroller.MoveToBoundary(UI.Systems.ScrollSystem.Direction.Bottom, true);
                chatInputOverlay.chat.DelayedUnload(0.1f);
                chatInputOverlay.RemoveSprites();
                chatInputOverlay = null;
                if (OnlineManager.lobby?.clientSettings.TryGetValue(OnlineManager.mePlayer, out var settings) == true)
                    settings.isInteracting = false;
            }

        }
        public void Destroy()
        {
            RainMeadow.DebugMe();
            if (androidChatButton != null)
            {
                androidChatButton.enabled = false;
                UnityEngine.Object.Destroy(androidChatButton);
            }
            if (androidNameButton != null)
            {
                androidNameButton.enabled = false;
                UnityEngine.Object.Destroy(androidNameButton);
            }
            if (androidSpectateButton != null)
            {
                androidSpectateButton.enabled = false;
                UnityEngine.Object.Destroy(androidSpectateButton);
            }
            if (androidFriendButton != null)
            {
                androidFriendButton.enabled = false;
                UnityEngine.Object.Destroy(androidFriendButton);
            }
            if (androidTranslateButton != null)
            {
                androidTranslateButton.enabled = false;
                UnityEngine.Object.Destroy(androidTranslateButton);
            }
            if (chatInputOverlay != null) ShutDownChatInput();
            if (chatLogOverlay != null) ShutDownChatLog();
            ChatTextBox.OnShutDownRequest -= ShutDownChatInput;
            ChatLogManager.MessageLogged -= OnMessageLogged;
            ChatLogManager.MessagesCleared -= OnMessagesCleared;
        }
        public override void ClearSprites()
        {
            base.ClearSprites();
            Destroy();
        }
        public override void Update()
        {
            base.Update();
            if (OnlineManager.lobby != null && OnlineManager.lobby.gameMode is MeadowGameMode) return;

            if (ShouldForceCloseChat)
            {
                if (chatInputOverlay != null) ShutDownChatInput();
                if (chatLogOverlay != null) ShutDownChatLog();
                if (OnlineManager.lobby != null && OnlineManager.lobby.clientSettings.TryGetValue(OnlineManager.mePlayer, out var cs))
                {
                    cs.isInteracting = false;
                }
            }
            else if (showChatLog && chatLogOverlay == null)
            {
                chatLogOverlay = new ChatLogOverlay(this);
            }

            chatLogOverlay?.Update();
            chatInputOverlay?.Update();
        }
    }
}


using RWCustom;
using UnityEngine;

namespace RainMeadow
{
    public class ArenaPrepTimer : HUD.HudPart
    {
        public enum TimerMode
        {
            Countdown,
            Waiting
        }

        public float Readtimer;
        public bool isRunning;
        public TimerMode currentMode = TimerMode.Waiting;  // Track which timer is active
        public TimerMode showMode = TimerMode.Waiting;  // Track which timer is being displayed
        public TimerMode matchMode = TimerMode.Waiting; // mode at start of match
        public FLabel timerLabel;
        public FLabel modeLabel;
        public Vector2 pos, lastPos;
        public float fade, lastFade;
        public ArenaOnlineGameMode arena;
        public ArenaGameSession session;
        public bool cancelTimer;
        public Player? player;
        public bool countdownInitiated;
        public int safetyCatchTimer;

        // ── 安卓防御（竞技场倒计时不显示）────────────────────────────────
        // 保存构造时传入的 HUD 容器，便于标签被误摘后补挂回去。
        public FContainer container;
        // 是否见过 >0 的 setupTime（用来区分"客户端还没同步"和"房主把倒计时设为 0"）。
        public bool sawPositiveSetupTime;
        // 判为"还没同步"时累计的宽限时间（秒）。
        public float zeroGrace;

        public ArenaPrepTimer(HUD.HUD hud, FContainer fContainer, ArenaOnlineGameMode arena, ArenaGameSession arenaGameSession) : base(hud)
        {
            arena.arenaPrepTimer = this;
            session = arenaGameSession;
            arena.trackSetupTime = arena.externalArenaGameMode.SetTimer(arena);
            arena.timerTicks = 0;
            matchMode = TimerMode.Waiting;

            timerLabel = new FLabel(Custom.GetFont(), FormatTime(0))
            {
                scale = 2.4f,
                alignment = FLabelAlignment.Left
            };

            modeLabel = new FLabel(Custom.GetFont(), currentMode.ToString())
            {
                scale = 1.6f,
                alignment = FLabelAlignment.Left
            };

            pos = new Vector2(80f, hud.rainWorld.options.ScreenSize.y - 60f);
            lastPos = pos;
            timerLabel.SetPosition(DrawPos(1f));
            modeLabel.SetPosition(DrawPos(1f) + new Vector2(timerLabel.textRect.width * timerLabel.scaleX + 5.4f, 0f)); //135f

            fContainer.AddChild(timerLabel);
            fContainer.AddChild(modeLabel);
            this.arena = arena;
            container = fContainer;
            countdownInitiated = false;
            safetyCatchTimer = 0;
        }

        public Vector2 DrawPos(float timeStacker)
        {
            return Vector2.Lerp(lastPos, pos, timeStacker);
        }

        public override void Draw(float timeStacker)
        {
            base.Draw(timeStacker);
            if (RainMeadow.isArenaMode(out var arenaOnline))
            {
                if (showMode == TimerMode.Waiting)
                {
                    safetyCatchTimer++;
                }
                if ((arenaOnline.lobby.isOwner
                        ? !arenaOnline.playersEqualToOnlineSitting
                        : arenaOnline.isWaitingForPlayersToLoad)
                    && safetyCatchTimer <= arenaOnline.countdownSafetyCatchTimer) // Something went wrong with the timer. Let's move on
                {
                    showMode = TimerMode.Waiting;
                    matchMode = TimerMode.Waiting;
                    modeLabel.text = Utils.Translate(showMode.ToString());
                }
                else
                {
                    showMode = TimerMode.Countdown;
                }

                arenaOnline.externalArenaGameMode.HoldFireWhileTimerIsActive(arenaOnline);


                if (arenaOnline.setupTime > 0 && showMode == TimerMode.Countdown)
                {
                    matchMode = TimerMode.Countdown;
                    modeLabel.text = arenaOnline.externalArenaGameMode.TimerText();
                }

                if (arenaOnline.setupTime > 0)
                {
                    sawPositiveSetupTime = true;
                    zeroGrace = 0f;
                    // 同步迟到/下一轮又被赋了正数：撤销"已结束"标记，重新开始显示
                    if (countdownInitiated)
                    {
                        countdownInitiated = false;
                    }
                }

                if (arenaOnline.setupTime <= 0 && !countdownInitiated)
                {
                    // ── 安卓防御（倒计时不显示）──
                    // 成员端在 setupTime 首次同步到达之前读到的就是 0，原逻辑会当成"倒数已结束"
                    // 立刻 ClearSprites()：两个 FLabel 被摘出容器、arenaPrepTimer 也被置空，
                    // 之后即使 12 秒同步过来，整局左上角也再不会显示任何东西。
                    // 处理：非房主且从未见过正数时给 3 秒宽限；超期仍为 0 才按原逻辑清理，
                    // 因此"倒计时设为 0"的房仍与原版表现一致。
                    bool maybeUnsynced = !sawPositiveSetupTime && OnlineManager.lobby != null && !OnlineManager.lobby.isOwner;
                    if (maybeUnsynced && zeroGrace < 3f)
                    {
                        zeroGrace += Time.deltaTime;
                    }
                    else
                    {
                        countdownInitiated = true;
                        hud.PlaySound(SoundID.MENU_Start_New_Game);
                        ClearSprites();
                    }
                }

                // ── 安卓防御（倒计时不显示）──
                // 若标签被摘出容器（极端情况下别处清理），在"尚未判定倒数结束"时补挂回去。
                // 注意：倒数结束后 ClearSprites() 是故意的，这里必须尊重 countdownInitiated，
                // 否则每帧都把已隐去的标签重新挂回去，会变成"归 0 后一直停在左上角"。
                if (!countdownInitiated && container != null && timerLabel.container == null)
                {
                    container.AddChild(timerLabel);
                    container.AddChild(modeLabel);
                    timerLabel.SetPosition(DrawPos(1f));
                    modeLabel.SetPosition(DrawPos(1f) + new Vector2(timerLabel.textRect.width * timerLabel.scaleX + 5.4f, 0f));
                }

                timerLabel.text = FormatTime(arenaOnline.setupTime);
            }

        }

        // Format time to MM:SS:MMM
        public static string FormatTime(float time)
        {
            int minutes = Mathf.FloorToInt(time / 60);
            int seconds = Mathf.FloorToInt(time % 60);
            int milliseconds = Mathf.FloorToInt((time % 1) * 1000);

            return $"{minutes:D2}:{seconds:D2}:{milliseconds:D3}";
        }

        public override void ClearSprites()
        {
            base.ClearSprites();
            timerLabel.RemoveFromContainer();
            modeLabel.RemoveFromContainer();

            arena.arenaPrepTimer = null!;
        }
    }
}
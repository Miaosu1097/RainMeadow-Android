using System;
using Menu;
using RainMeadow.UI.Dialogs;

namespace RainMeadow
{
    /// <summary>
    /// 带"取消"按钮的等待窗（复用加入房间那个 sleep 动画）。
    ///
    /// 与 <see cref="DialogAsyncWaitCancellable"/> 的区别：
    ///   1. 取消按钮**立刻可点**（父类要等 40 帧才解除灰化）；
    ///   2. 按钮文字可自定义（"取消更新" / "取消"）；
    ///   3. 标题可以随时更新（下载进度）。
    ///
    /// 取消动作在关窗前执行，异常一律吞掉，绝不阻塞关窗。
    /// </summary>
    internal sealed class AndroidCancelDialog : DialogAsyncWaitCancellable
    {
        private readonly Action cancel;
        private readonly string idleCaption;

        internal AndroidCancelDialog(Menu.Menu menu, string description, string cancelText, Action onCancel,
                                     bool allowCancel = true)
            : base(menu, description, global::RainMeadow.UI.UIUtils.DIALOG_SIZE, _ => { })
        {
            cancel = onCancel;
            idleCaption = description;
            try
            {
                continueButton.menuLabel.text = AndroidTranslations.T(cancelText);
                continueButton.buttonBehav.greyedOut = false;
                timeOut = 0;
                if (!allowCancel)
                {
                    // 强制更新：不给取消，但保留文字说明，让玩家知道"这是强制更新"
                    continueButton.buttonBehav.greyedOut = true;
                    continueButton.menuLabel.text = AndroidTranslations.IsChineseNow() ? "强制更新" : "Mandatory update";
                    UnityEngine.Debug.Log("[AndroidExtras] cancel disabled (mandatory update)");
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] cancel dialog setup: " + e.Message);
            }
        }

        /// <summary>更新标题（下载进度）。</summary>
        internal void SetCaption(string text)
        {
            try
            {
                if (!string.IsNullOrEmpty(text)) SetText(text);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] cancel dialog caption: " + e.Message);
            }
        }

        internal string IdleCaption => idleCaption;

        public override void Singal(MenuObject sender, string message)
        {
            try
            {
                cancel?.Invoke();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] cancel dialog action: " + e);
            }
            // 无论动作成败都关掉窗口，避免"卡在等待窗"
            try { manager.StopSideProcess(this); } catch { }
        }
    }
}
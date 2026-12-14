using System;
using Menu;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 雨甸PE的反馈入口。
    ///
    /// 点击"反馈 bug"时尝试用系统邮件应用打开发信界面（收件人 / 标题 / 正文预填）；
    /// 如果设备没有邮件应用、或拉起失败，则弹窗给出联系方式。
    ///
    /// 正文按当前游戏语言自动选择中文或英文。
    /// </summary>
    internal static class AndroidFeedback
    {
        internal const string Address = "304944363@qq.com";
        internal const string Subject = "Feedback mobile version RIAN MEADOW BUG";

        internal const string BodyEnglish =
            "Please enter the bugs you encountered while playing the mobile version of RIAN MEADOW. "
            + "Make sure they are not bugs of the game itself, but unique to RIAN MEADOW.\r\n"
            + "\r\n"
            + "If you can extract logs, please attach them as a zip. The log files are located at:\r\n"
            + "Android/data/io.github.belmantegu.rainworld/files/\r\n"
            + "|- BepInEx/LogOutput.log   <- mod log\r\n"
            + "|- consoleLog.txt          <- Unity console log\r\n"
            + "|- exceptionLog.txt        <- crash exception\r\n"
            + "`- IL2CPP2MONO.log         <- port layer log\r\n"
            + "\r\n"
            + "If you still cannot find them, search the game root folder by these file names.";

        internal const string BodyChinese =
            "请描述你在游玩雨甸PE时遇到的 BUG，并尽量说明机型、雨甸版本和复现步骤。\r\n"
            + "注意：请不要反馈游戏本身自带的 BUG，只反馈雨甸独有的问题。\r\n"
            + "\r\n"
            + "如果你会提取日志的话更好，请将日志 zip 发送上来，你的日志位置在：\r\n"
            + "Android/data/io.github.belmantegu.rainworld/files/\r\n"
            + "├─ BepInEx/LogOutput.log　← 模组日志\r\n"
            + "├─ consoleLog.txt　← Unity 控制台日志\r\n"
            + "├─ exceptionLog.txt　← 崩溃异常\r\n"
            + "└─ IL2CPP2MONO.log　← 移植层日志\r\n"
            + "\r\n"
            + "如果还是找不到位置，请直接在游戏根目录按文件名全面搜索。";

        internal const string FallbackChinese =
            "雨甸PE反馈渠道！\r\n"
            + "如果你在游玩雨甸PE中发现了 bug\r\n"
            + "注意不要是游戏本身的 BUG！是只有雨甸才有的\r\n"
            + "请反馈给我们，联系方式如下（邮件方式）\r\n"
            + "mc109727981@163.com\r\n"
            + "304944363@qq.com";

        internal const string FallbackEnglish =
            "Rain Meadow PE feedback\r\n"
            + "If you found a bug while playing the mobile version of Rain Meadow\r\n"
            + "please make sure it is NOT a bug of the game itself, but unique to Rain Meadow.\r\n"
            + "Please report it to us by email:\r\n"
            + "mc109727981@163.com\r\n"
            + "304944363@qq.com";

        /// <summary>尝试打开邮件应用。返回 false 表示没拉起来，调用方应弹窗兜底。</summary>
        internal static bool TryOpenMail()
        {
            string body = AndroidTranslations.IsChineseNow() ? BodyChinese : BodyEnglish;
            if (Application.platform != RuntimePlatform.Android)
            {
                try
                {
                    Application.OpenURL("mailto:" + Address
                        + "?subject=" + UnityWebRequestCompat.Escape(Subject)
                        + "&body=" + UnityWebRequestCompat.Escape(body));
                    return true;
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] mailto failed: " + e.Message);
                    return false;
                }
            }

            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "mailto:" + Address);
                using var intent = new AndroidJavaObject(
                    "android.content.Intent",
                    new object[] { "android.intent.action.SENDTO", uri });
                intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.SUBJECT", Subject);
                intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", body);
                activity.Call("startActivity", intent);
                UnityEngine.Debug.Log("[AndroidExtras] feedback mail opened");
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] no mail handler: " + e.Message);
                return false;
            }
        }

        /// <summary>邮件拉不起来时的兜底弹窗。</summary>
        internal static void ShowFallback(Menu.Menu menu, MenuObject owner)
        {
            string text = AndroidTranslations.IsChineseNow() ? FallbackChinese : FallbackEnglish;
            try
            {
                // 用模态 DialogNotify：SimpleDialogBoxNotify 只是挂在菜单上的对象，
                // 点"确定"的输入会穿透到背后的按钮（例如房间卡片）。
                menu.manager.ShowDialog(new DialogNotify(text, new Vector2(680f, 320f),
                    menu.manager, () => { }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] feedback dialog failed: " + e);
            }
        }

        /// <summary>按钮入口：先试邮件，失败再弹窗。</summary>
        internal static void Report(Menu.Menu menu, MenuObject owner)
        {
            if (TryOpenMail()) return;
            ShowFallback(menu, owner);
        }

        private static class UnityWebRequestCompat
        {
            internal static string Escape(string text) =>
                UnityEngine.Networking.UnityWebRequest.EscapeURL(text ?? "");
        }
    }
}
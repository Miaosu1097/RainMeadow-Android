#if MEADOW_STEAM_PROBE
using System;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 通知栏常驻提示（表示雨甸正在运行 / Steam 保持着连接）。
    /// 配合 Application.runInBackground = true 使用，切后台时给用户一个可见提示，也提醒系统本应用仍在活跃。
    /// （注：模组无法向 AndroidManifest 注册 Service，所以这里是普通 ongoing 通知，不是 startForeground 服务。）
    /// </summary>
    internal static class AndroidOngoingNotice
    {
        private const string ChannelId = "rainmeadow_online";
        private const int NotifyId = 0x524D; // 'RM'
        private static bool pendingShow;
        private static string pendingTitle, pendingText;

        private static bool HasPermission(AndroidJavaObject activity)
        {
            try
            {
                using var ver = new AndroidJavaClass("android.os.Build$VERSION");
                int sdk = ver.GetStatic<int>("SDK_INT");
                if (sdk < 33) return true;
                int r = activity.Call<int>("checkSelfPermission", "android.permission.POST_NOTIFICATIONS");
                return r == 0; // PERMISSION_GRANTED
            }
            catch { return true; }
        }

        /// <summary>每帧调用：之前申请了通知权限，授权后立刻补发。</summary>
        internal static void Tick()
        {
            if (!pendingShow) return;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;
                if (!HasPermission(activity)) return;
                pendingShow = false;
                Show(pendingTitle ?? "雨甸 PE", pendingText ?? "Steam 已连接 · 后台运行中");
            }
            catch { }
        }

        internal static void Show(string title, string text)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                UnityEngine.Debug.Log("[SteamAuto] notice: activity=" + (activity != null));
                if (activity == null) return;
                using var nm = activity.Call<AndroidJavaObject>("getSystemService", "notification");
                UnityEngine.Debug.Log("[SteamAuto] notice: nm=" + (nm != null));
                if (nm == null) return;

                // 注：本游戏 targetSdk=30 (<33)。在 Android 13+ 上，这类 app 不能用 requestPermissions
                // 申请 POST_NOTIFICATIONS，只有“创建通知渠道 / 发通知”时系统才会自动弹授权框。
                // 所以这里不再 gate，直接建渠道 + notify。

                // API 26+ 需要 NotificationChannel
                try
                {
                    using var ver = new AndroidJavaClass("android.os.Build$VERSION");
                    int sdk = ver.GetStatic<int>("SDK_INT");
                    if (sdk >= 26)
                    {
                        using var channel = new AndroidJavaObject("android.app.NotificationChannel", ChannelId, title, 2); // IMPORTANCE_LOW
                        nm.Call("createNotificationChannel", channel);
                    }
                }
                catch { }

                AndroidJavaObject builder = null;
                try { builder = new AndroidJavaObject("android.app.Notification$Builder", activity, ChannelId); }
                catch { }
                if (builder == null)
                {
                    try { builder = new AndroidJavaObject("android.app.Notification$Builder", activity); }
                    catch { }
                }
                if (builder == null) return;
                using (builder)
                {
                    try
                    {
                        using var ai = activity.Call<AndroidJavaObject>("getApplicationInfo");
                        int icon = ai != null ? ai.Get<int>("icon") : 0;
                        if (icon != 0) builder.Call<AndroidJavaObject>("setSmallIcon", icon);
                    }
                    catch { }
                    try { builder.Call<AndroidJavaObject>("setContentTitle", title); } catch { }
                    try { builder.Call<AndroidJavaObject>("setContentText", text); } catch { }
                    try { builder.Call<AndroidJavaObject>("setOngoing", true); } catch { }
                    using var notif = builder.Call<AndroidJavaObject>("build");
                    if (notif != null) nm.Call("notify", NotifyId, notif);
                    UnityEngine.Debug.Log("[SteamAuto] notice: posted=" + (notif != null));
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[SteamAuto] notice show fail: " + e.GetType().Name + ": " + e.Message);
            }
        }

        internal static void Hide()
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;
                using var nm = activity.Call<AndroidJavaObject>("getSystemService", "notification");
                nm?.Call("cancel", NotifyId);
            }
            catch { }
        }
    }
}
#endif

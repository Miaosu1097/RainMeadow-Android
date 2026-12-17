using System;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// Entry point for the Android extensions bundled with Rain Meadow.
    ///
    /// Features:
    ///   1. Platform marker broadcasts for Android clients in an online lobby.
    ///   2. Player announcements and version checks via the repository manifest.
    ///
    /// Desktop compatibility:
    ///   Broadcast hooks are registered only on Android.
    ///   The updater uses HTTP and can also run on desktop.
    /// </summary>
    internal static class AndroidExtras
    {
        /// <summary>
        /// Applies updates staged as .new files.
        /// Call this before Rain Meadow loads its resources.
        /// </summary>
        internal static void ApplyPendingUpdate()
        {
            try
            {
                UnityEngine.Debug.Log("[AndroidExtras] applying pending update...");
                UpdateChecker.ApplyPendingUpdate();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] apply pending failed: " + e);
            }
        }

        /// <summary>
        /// Installs the extensions during OnModsInit.
        ///
        /// Install the extensions before calling the next hook in the chain.
        /// The original Rain Meadow handler can throw TypeLoadException if a dependency is missing.
        /// An exception from that handler propagates through the hook chain.
        /// Installing first lets the extensions initialize even if the original handler fails.
        /// This applies to both the platform broadcast and the announcement checker.
        /// </summary>
        internal static void OnModsInit(On.RainWorld.orig_OnModsInit orig, RainWorld self)
        {
            try
            {
                AndroidBroadcast.Install();
                UpdateChecker.Install(self);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] install failed: " + e);
            }

            // 字体缺失回退（原 FontFix.dll，已并入本体）
            try { AndroidFontFix.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] fontfix install failed: " + e); }

            // 安卓输入法接管（原 AndIme.dll，已并入本体）
            // 地图 HUD 绘制兜底
            try { AndroidHudGuard.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] hudguard install failed: " + e); }

            try { AndroidImeFix.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] imefix install failed: " + e); }

            // Steam 登录界面的补充汉化（中文环境下才生效）
            try { AndroidTranslations.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] translations install failed: " + e); }

            orig(self);
        }
    }
}
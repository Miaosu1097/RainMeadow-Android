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
            try { PeCjkFontFallback.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] cjkfont install failed: " + e); }

            // 安卓输入法接管（原 AndIme.dll，已并入本体）
            // 地图 HUD 绘制兜底
            try { AndroidHudGuard.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] hudguard install failed: " + e); }

            try { AndroidImeFix.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] imefix install failed: " + e); }

            // PE：手机端滑条触摸命中范围扩大（滚动条/音量/能力列表等）
            try { PeTouchSliderFix.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] touch slider install failed: " + e); }
            // Steam 登录界面的补充汉化（中文环境下才生效）
            try { AndroidTranslations.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] translations install failed: " + e); }
            // PE 体验优化钩子：结算界面按钮直接可点 / 探险中文标题 / 唱片暂停
            try { PeQolHooks.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] qol hooks install failed: " + e); }
            // PE：联机探险暂停界面左上角显示当前任务目标
            try { PeExpeditionPauseObjective.Install(); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] expedition objective hook install failed: " + e); }

            orig(self);
        }
    }

    /// <summary>PE 体验优化钩子</summary>
    internal static class PeQolHooks
    {
        private static bool installed;
        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try { On.Menu.SleepAndDeathScreen.Update += SleepAndDeathScreen_Update; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] qol sleep hook fail: " + e); }
            try { On.Menu.CharacterSelectPage.ctor += CharacterSelectPage_ctor; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] qol expedition title hook fail: " + e); }
            try { On.Expedition.ExpeditionProgression.TrackName += ExpeditionProgression_TrackName; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] qol trackname hook fail: " + e); }
            try { On.Menu.CharacterSelectPage.GrafUpdate += CharacterSelectPage_GrafUpdate; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] qol title pos hook fail: " + e); }
            PeMusicPause.Install();
        }
        private static void SleepAndDeathScreen_Update(On.Menu.SleepAndDeathScreen.orig_Update orig, Menu.SleepAndDeathScreen self)
        {
            orig(self);
            try
            {
                if (self.continueButton != null) self.continueButton.buttonBehav.greyedOut = false;
                if (self.exitButton != null) self.exitButton.buttonBehav.greyedOut = false;
            }
            catch { }
        }
        private static void CharacterSelectPage_ctor(On.Menu.CharacterSelectPage.orig_ctor orig, Menu.CharacterSelectPage self, Menu.Menu menu, Menu.MenuObject owner, UnityEngine.Vector2 pos)
        {
            orig(self, menu, owner, pos);
            try { ApplyChineseExpeditionTitle(self, menu); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[AndroidExtras] expedition title: " + e.Message); }
        }
        private static string ExpeditionProgression_TrackName(On.Expedition.ExpeditionProgression.orig_TrackName orig, string filename)
        {
            string name = orig(filename);
            try
            {
                var t = RWCustom.Custom.rainWorld?.inGameTranslator?.Translate(name);
                if (!string.IsNullOrEmpty(t)) return t;
            }
            catch { }
            return name;
        }
        private static void CharacterSelectPage_GrafUpdate(On.Menu.CharacterSelectPage.orig_GrafUpdate orig, Menu.CharacterSelectPage self, float timeStacker)
        {
            orig(self, timeStacker);
            try
            {
                // 中文标题整体下移 10px，避免和上方文字/边缘撞上
                if (self.pageTitle != null && self.pageTitle.element != null && self.pageTitle.element.name == "expeditiontitle_chi")
                    self.pageTitle.y -= 10f;
            }
            catch { }
        }
        private static void ApplyChineseExpeditionTitle(Menu.CharacterSelectPage self, Menu.Menu menu)
        {
            if (RainMeadow.rainMeadowOptions == null || !RainMeadow.rainMeadowOptions.PeChineseTitle.Value) return;
            string path = AssetManager.ResolveFilePath("illustrations/expeditiontitle_chi.png");
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
            const string atlas = "expeditiontitle_chi";
            if (Futile.atlasManager.GetAtlasWithName(atlas) == null)
            {
                var tex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                AssetManager.SafeWWWLoadTexture(ref tex, "file:///" + path, true, true);
                HeavyTexturesCache.LoadAndCacheAtlasFromTexture(atlas, tex, false);
            }
            var sprite = new FSprite(atlas);
            sprite.SetAnchor(0.5f, 0f);
            sprite.x = 680f;
            sprite.y = 680f;
            sprite.shader = menu.manager.rainWorld.Shaders["MenuText"];
            self.Container.AddChild(sprite);
            if (self.pageTitle != null) self.pageTitle.RemoveFromContainer();
            self.pageTitle = sprite;
        }
    }

    /// <summary>唱片音乐真暂停（暂停 AudioSource 并阻止 Song.Update 自动淡出）</summary>
    internal static class PeMusicPause
    {
        internal static Music.Song? PausedSong;
        private static bool installed;
        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try { On.Music.Song.Update += Song_Update; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] music pause hook fail: " + e); }
        }
        private static void Song_Update(On.Music.Song.orig_Update orig, Music.Song self)
        {
            if (ReferenceEquals(PausedSong, self)) return;
            orig(self);
        }
        internal static bool Pause(Music.Song? song)
        {
            if (song == null) return false;
            if (PausedSong != null && !ReferenceEquals(PausedSong, song)) UnPause();
            bool ok = false;
            try
            {
                var tracks = song.subTracks;
                if (tracks != null)
                {
                    for (int i = 0; i < tracks.Count; i++)
                    {
                        var src = tracks[i]?.source;
                        if (src == null) continue;
                        try { src.Pause(); ok = true; } catch { }
                    }
                }
            }
            catch { }
            if (ok) PausedSong = song;
            return ok;
        }
        internal static bool UnPause()
        {
            var song = PausedSong;
            PausedSong = null;
            if (song == null) return false;
            try
            {
                var tracks = song.subTracks;
                if (tracks != null)
                {
                    for (int i = 0; i < tracks.Count; i++)
                    {
                        var src = tracks[i]?.source;
                        if (src == null) continue;
                        try { src.UnPause(); } catch { }
                    }
                }
            }
            catch { }
            return true;
        }
        internal static void Clear() { PausedSong = null; }
    }
}
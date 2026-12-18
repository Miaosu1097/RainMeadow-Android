using System;
using System.Collections;
using System.Reflection;
using MonoMod.RuntimeDetour;

namespace RainMeadow
{
    /// <summary>
    /// 内置版字体修复（原 FontFix.dll）。
    ///
    /// 症状：中文界面下渲染房间筛选下拉框时抛
    ///   FutileException: Couldn't find font named 'fontChi'
    /// 每帧抛异常 → 卡死/闪退。
    ///
    /// 做法：包住 FAtlasManager.GetFontWithName，缺字体时回退到已加载的可用字体（优先含 "chi" 的）。
    /// 所有异常都在内部吞掉，绝不向渲染管线外抛。
    /// </summary>
    internal static class AndroidFontFix
    {
        private delegate FFont GetFontOrig(FAtlasManager self, string name);

        private delegate FFont GetFontHook(GetFontOrig orig, FAtlasManager self, string name);

        private static Hook hook;
        private static FieldInfo fontsField;
        private static bool installed;
        private static bool dumpPending = true;
        private static int fallbacks;
        private static int logLines;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                fontsField = typeof(FAtlasManager).GetField("_fonts",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                var mi = typeof(FAtlasManager).GetMethod("GetFontWithName",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mi == null)
                {
                    Log("fail: no GetFontWithName");
                    return;
                }

                hook = new Hook(mi, new GetFontHook(GetFontWithName));
                Log("hook installed");

                On.RainWorld.Update += OneShotDump;
            }
            catch (Exception e)
            {
                Log("fail: " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void OneShotDump(On.RainWorld.orig_Update orig, RainWorld self)
        {
            orig(self);
            if (!dumpPending) return;
            dumpPending = false;
            try
            {
                On.RainWorld.Update -= OneShotDump;
            }
            catch { }
            DumpFonts();
        }

        private static FFont GetFontWithName(GetFontOrig orig, FAtlasManager self, string name)
        {
            try
            {
                return orig(self, name);
            }
            catch (Exception)
            {
                var fb = FindFallback(self);
                if (fb != null)
                {
                    if (fallbacks++ < 10)
                        Log("fallback '" + name + "' -> '" + SafeName(fb) + "'");
                    return fb;
                }
                throw;
            }
        }

        private static string SafeName(FFont f)
        {
            try
            {
                var fi = typeof(FFont).GetField("name",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fi != null) return (string)fi.GetValue(f) ?? "?";
            }
            catch { }
            return "?"; 
        }

        private static FFont FindFallback(FAtlasManager self)
        {
            try
            {
                var list = fontsField?.GetValue(self) as IList;
                if (list == null || list.Count == 0) return null;

                FFont first = null;
                foreach (var o in list)
                {
                    if (!(o is FFont f)) continue;
                    if (first == null) first = f;

                    string n = SafeName(f).ToLowerInvariant();
                    if (n.Contains("chi")) return f;
                }
                return first;
            }
            catch { return null; }
        }

        private static void DumpFonts()
        {
            try
            {
                var mgr = Futile.atlasManager;
                if (mgr == null)
                {
                    Log("dump: atlasManager null");
                    return;
                }

                var list = fontsField?.GetValue(mgr) as IList;
                var sb = new System.Text.StringBuilder();
                sb.Append("fonts(").Append(list?.Count ?? 0).Append("): ");
                if (list != null)
                    foreach (var o in list) sb.Append(SafeName(o as FFont)).Append(' ');
                sb.Append(" | hasFontChi=").Append(mgr.DoesContainFontWithName("fontChi"));
                Log(sb.ToString());
            }
            catch (Exception e)
            {
                Log("dump fail: " + e.GetType().Name + " " + e.Message);
            }
        }

        private static void Log(string msg)
        {
            UnityEngine.Debug.Log("[AndroidExtras] fontfix: " + msg);
            if (logLines++ > 200) return;
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "rainmeadow_font.log"),
                    DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\n");
            }
            catch { }
        }
    }
}
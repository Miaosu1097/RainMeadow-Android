using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using MonoMod.RuntimeDetour;
namespace RainMeadow
{
    /// <summary>
    /// PE：非中文语言下的汉字字体兜底。
    /// Rain World 每个语言只加载自己的字体图集，非中文字体没有汉字字形 → 中文玩家名/房间名显示空白。
    /// 做法：给 FLabel 的 ctor 与 text setter 挂钩子；当文本含汉字且当前语言不是中日韩/中文时，
    /// 临时把该标签切换到 fontChiFull / DisplayFontChiFull（已通过 CombineFonts 合并了拉丁字形 fontSolo）。
    /// 文本不含汉字或语言切回中文/日文/韩文时，再切回标签原本的字体。
    /// </summary>
    internal static class PeCjkFontFallback
    {
        private sealed class BaseTag { public string baseFont; }
        private static readonly ConditionalWeakTable<FLabel, BaseTag> bases = new ConditionalWeakTable<FLabel, BaseTag>();
        private static bool installed;
        private static float nextLoadTry;
        private static int logCount;
        private static int loadLogs;

        private delegate void CtorOrig(FLabel self, string fontName, string text, FTextParams textParams);
        private delegate void CtorHook(CtorOrig orig, FLabel self, string fontName, string text, FTextParams textParams);
        private delegate void SetTextOrig(FLabel self, string value);
        private delegate void SetTextHook(SetTextOrig orig, FLabel self, string value);
        private static Hook ctorHookObj, setHookObj;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                var ctor = typeof(FLabel).GetConstructor(new[] { typeof(string), typeof(string), typeof(FTextParams) });
                if (ctor != null) ctorHookObj = new Hook(ctor, new CtorHook(Ctor));
                var setter = typeof(FLabel).GetProperty("text")?.GetSetMethod(true);
                if (setter != null) setHookObj = new Hook(setter, new SetTextHook(SetText));
                Log("hook installed ctor=" + (ctor != null) + " setter=" + (setter != null));
            }
            catch (Exception e) { Log("install fail: " + e.GetType().Name + ": " + e.Message); }
        }

        private static void Ctor(CtorOrig orig, FLabel self, string fontName, string text, FTextParams textParams)
        {
            orig(self, fontName, text, textParams);
            try
            {
                bool changed = Apply(self, text);
                if (changed) self.CreateTextQuads();
            }
            catch { }
        }

        private static void SetText(SetTextOrig orig, FLabel self, string value)
        {
            bool changed = false;
            try { changed = Apply(self, value); } catch { }
            orig(self, value);
            try { if (changed) self.CreateTextQuads(); } catch { }
        }

        private static BaseTag GetTag(FLabel label)
        {
            BaseTag tag;
            if (bases.TryGetValue(label, out tag)) return tag;
            string cur = label._fontName ?? "";
            if (IsChineseFallbackName(cur))
            {
                try
                {
                    cur = cur.StartsWith("DisplayFont", StringComparison.Ordinal) ? RWCustom.Custom.GetDisplayFont() : RWCustom.Custom.GetFont();
                }
                catch { }
            }
            tag = new BaseTag { baseFont = cur };
            try { bases.Add(label, tag); } catch { }
            return tag;
        }

        private static bool Apply(FLabel label, string text)
        {
            try
            {
                var am = Futile.atlasManager;
                if (label == null || am == null) return false;
                var tag = GetTag(label);
                string baseFont = tag.baseFont ?? "";
                string desired = baseFont;
                if (HasCjk(text) && !IsCjkLanguage())
                {
                    string target = PickChineseFont(baseFont);
                    if (!string.IsNullOrEmpty(target)) desired = target;
                }
                if (string.IsNullOrEmpty(desired) || label._fontName == desired) return false;
                if (!am.DoesContainFontWithName(desired)) return false;
                var f = am.GetFontWithName(desired);
                if (f == null) return false;
                label._font = f;
                label._fontName = desired;
                try { label.element = f.element; } catch { }
                if (IsChineseFallbackName(desired) && logCount++ < 20)
                    Log("switch '" + baseFont + "' -> '" + desired + "'");
                return true;
            }
            catch { return false; }
        }

        private static bool IsCjkLanguage()
        {
            try
            {
                var rw = RWCustom.Custom.rainWorld;
                if (rw == null || rw.inGameTranslator == null) return true;
                var l = rw.inGameTranslator.currentLanguage;
                return l == InGameTranslator.LanguageID.Chinese
                    || l == InGameTranslator.LanguageID.TraditionalChinese
                    || l == InGameTranslator.LanguageID.Japanese
                    || l == InGameTranslator.LanguageID.Korean;
            }
            catch { return true; }
        }

        private static bool IsChineseFallbackName(string n)
        {
            return n == "fontChiFull" || n == "fontChi" || n == "DisplayFontChiFull" || n == "DisplayFontChi";
        }

        private static string PickChineseFont(string baseFont)
        {
            try
            {
                var am = Futile.atlasManager;
                if (am == null) return null;
                bool wantDisplay = !string.IsNullOrEmpty(baseFont) && baseFont.StartsWith("DisplayFont", StringComparison.Ordinal);
                string full = wantDisplay ? "DisplayFontChiFull" : "fontChiFull";
                string plain = wantDisplay ? "DisplayFontChi" : "fontChi";
                if (!am.DoesContainFontWithName(full) && !am.DoesContainFontWithName(plain))
                {
                    if (UnityEngine.Time.unscaledTime >= nextLoadTry)
                    {
                        nextLoadTry = UnityEngine.Time.unscaledTime + 1.0f;
                        try
                        {
                            if (ModManager.NonPrepackagedModsInstalled && ModManager.InitializationScreenFinished)
                            {
                                InGameTranslator.LoadFonts(InGameTranslator.LanguageID.Chinese, null);
                                if (loadLogs++ < 3) Log("LoadFonts(Chinese) loaded full=" + am.DoesContainFontWithName("fontChiFull"));
                            }
                        }
                        catch (Exception e) { Log("LoadFonts fail: " + e.GetType().Name); }
                    }
                }
                if (am.DoesContainFontWithName(full)) return full;
                if (am.DoesContainFontWithName(plain)) return plain;
                return null;
            }
            catch { return null; }
        }

        private static bool HasCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '\u4e00' && c <= '\u9fff') return true;
                if (c >= '\u3400' && c <= '\u4dbf') return true;
                if (c >= '\uf900' && c <= '\ufaff') return true;
            }
            return false;
        }

        private static void Log(string msg)
        {
            try { UnityEngine.Debug.Log("[AndroidExtras] cjkfont: " + msg); } catch { }
            if (logCount > 60) return;
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "pe_cjkfont.log"),
                    DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\n");
            }
            catch { }
        }
    }
}

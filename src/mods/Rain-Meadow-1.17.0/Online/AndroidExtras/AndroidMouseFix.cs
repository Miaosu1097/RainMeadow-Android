using System;
using System.Reflection;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace RainMeadow
{
    // 鼠标桥接：外接鼠标时，把 Unity 的指针事件写进 Futile / Menu，
    // 让菜单的鼠标命中判定能正常工作。
    // 只在 Input.mousePresent == true（存在鼠标设备）时生效，不影响纯触屏玩家。
    internal static class AndroidMouseFix
    {
        private static bool installed;
        private static Hook hook;
        private static int logs;
        private static PropertyInfo futileMousePosProp;
        private static FieldInfo futileMousePosField;
        private static FieldInfo menuMousePosField;
        private static FieldInfo menuMouseDownField;
        private static PropertyInfo menuActiveProp;
        private static FieldInfo menuActiveField;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                if (Application.platform != RuntimePlatform.Android) return;
                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

                // 找 Futile 类型（不同版本命名空间可能不同，用运行时搜索避免编译期依赖）
                Type futileType = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    futileType = asm.GetType("Futile");
                    if (futileType != null) break;
                }
                if (futileType != null)
                {
                    futileMousePosProp = futileType.GetProperty("mousePosition", S);
                    futileMousePosField = futileType.GetField("mousePosition", S);
                }

                menuMousePosField = typeof(Menu.Menu).GetField("mousePosition", F);
                menuMouseDownField = typeof(Menu.Menu).GetField("mouseDown", F);
                menuActiveProp = typeof(Menu.Menu).GetProperty("Active", F);
                menuActiveField = typeof(Menu.Menu).GetField("active", F)
                    ?? typeof(Menu.Menu).GetField("<Active>k__BackingField", F);

                var update = typeof(Menu.Menu).GetMethod("Update", F);
                if (update == null) { Debug.LogError("[MouseFix] no Menu.Update"); return; }
                hook = new Hook(update, new Action<Action<Menu.Menu>, Menu.Menu>(UpdateHook));
                Debug.Log("[MouseFix] installed futile=" + (futileType != null)
                    + " prop=" + (futileMousePosProp != null)
                    + " field=" + (futileMousePosField != null));
            }
            catch (Exception e)
            {
                Debug.LogError("[MouseFix] install failed " + e);
            }
        }

        private static void UpdateHook(Action<Menu.Menu> orig, Menu.Menu self)
        {
            try
            {
                if (Input.mousePresent && Input.touchCount == 0)
                {
                    // 悬停高亮正常 → 坐标已经正确，问题只在"按下"通路：
                    // 原版 mouseDown = Input.GetMouseButton(0) && Active。
                    // 若菜单 Active == false，则永远不会有"按下"，所以这里只补 Active。
                    // 注意：不要直接写 mouseDown，否则每帧都是"按住"，
                    // 原版检测不到 0→1 的那一帧，点击就永远不触发。
                    try
                    {
                        if (menuActiveProp != null && menuActiveProp.CanWrite)
                            menuActiveProp.SetValue(self, true, null);
                        else if (menuActiveField != null)
                            menuActiveField.SetValue(self, true);
                    }
                    catch { }
                }

                orig(self);
            }
            catch (Exception e)
            {
                if (logs++ < 5) Debug.LogError("[MouseFix] update failed " + e.GetType().Name);
            }
        }
    }
}

namespace RainMeadow
{
    /// <summary>PE：扩大所有 Menu.Slider 的触摸命中范围（特别是滚动条的小旋钮）。</summary>
    internal static class PeTouchSliderFix
    {
        private static bool installed;
        private static Hook hook;
        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                if (Application.platform != RuntimePlatform.Android) return;
                var prop = typeof(Menu.Slider).GetProperty("MouseOver", BindingFlags.Instance | BindingFlags.Public);
                var getter = prop?.GetGetMethod();
                if (getter == null) { Debug.LogWarning("[TouchUI] Slider.MouseOver not found"); return; }
                hook = new Hook(getter, new Func<Func<Menu.Slider, bool>, Menu.Slider, bool>(SliderMouseOver));
                Debug.Log("[TouchUI] slider touch hitbox installed");
            }
            catch (Exception e) { Debug.LogWarning("[TouchUI] slider hook fail " + e.GetType().Name + ": " + e.Message); }
        }
        private static bool SliderMouseOver(Func<Menu.Slider, bool> orig, Menu.Slider self)
        {
            try
            {
                if (orig(self)) return true;
                if (self == null || self.menu == null) return false;
                Vector2 mp = self.menu.mousePosition;
                float x = self.DrawX(1f), y = self.DrawY(1f);
                Vector2 sz = self.DrawSize(1f);
                bool vertical = self.Vertical;
                float padSide = vertical ? 18f : 18f; // 垂直滑条加宽，水平滑条加高
                float padEnd = 8f;
                float x0 = x - (vertical ? padSide : padEnd);
                float x1 = x + sz.x + (vertical ? padSide : padEnd);
                float y0 = y - (vertical ? padEnd : padSide);
                float y1 = y + sz.y + (vertical ? padEnd : padSide);
                return mp.x >= x0 && mp.x <= x1 && mp.y >= y0 && mp.y <= y1;
            }
            catch { return false; }
        }
    }
}

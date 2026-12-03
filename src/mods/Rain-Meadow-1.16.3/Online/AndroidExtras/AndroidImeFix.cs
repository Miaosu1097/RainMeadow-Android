using System;
using System.Reflection;
using Menu.Remix.MixedUI;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 内置版安卓输入法修复（原 AndIme.dll）。
    ///
    /// 症状：点雨甸的密码框 / 房间名过滤框，安卓不弹键盘
    ///（雨甸本体只处理按键，不调用原生输入法）。
    ///
    /// 做法：包住 OpTextBox.Update，当它进入编辑态时用 TouchScreenKeyboard 接管输入，
    /// 每帧把键盘内容回写到 box.value。所有异常内部吞掉。
    /// </summary>
    internal static class AndroidImeFix
    {
        private delegate void UpdateOrig(OpTextBox self);

        private delegate void UpdateHook(UpdateOrig orig, OpTextBox self);

        private static Hook hookUpdate;
        private static PropertyInfo keyboardOnProp;
        private static OpTextBox activeBox;
        private static TouchScreenKeyboard keyboard;
        private static bool installed;
        private static int logs;
        private static float lastPointerDown = -10f;
        private static int lastActiveFrame;
        // 极简门控：用"点击序号"代替所有时间门控。
        // 每发生一次真实点击（鼠标按下/触摸按下）序号 +1；
        // 只有序号变化过，才允许打开一次键盘 → 结构上不可能出现"反复自弹"。
        private static int pointerSeq;
        private static int lastOpenSeq;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try { AndroidMouseFix.Install(); } catch { }
            try
            {
                if (Application.platform != RuntimePlatform.Android)
                {
                    Mark("skip:not-android");
                    return;
                }

                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                keyboardOnProp = typeof(OpTextBox).GetProperty("_KeyboardOn", F);
                if (keyboardOnProp == null)
                {
                    Mark("fail:no-_KeyboardOn");
                    UnityEngine.Debug.LogError("[AndroidExtras] imefix: OpTextBox 没有 _KeyboardOn");
                    return;
                }

                var update = typeof(OpTextBox).GetMethod("Update", F);
                if (update == null)
                {
                    Mark("fail:no-Update");
                    return;
                }

                hookUpdate = new Hook(update, new UpdateHook(UpdateTextBox));
                Mark("hook-installed");
                UnityEngine.Debug.Log("[AndroidExtras] imefix: 输入法接管已安装");
            }
            catch (Exception e)
            {
                Mark("fail:" + e.GetType().Name);
                UnityEngine.Debug.LogError("[AndroidExtras] imefix 安装失败 " + e);
            }
        }

        // 关掉遗留的软键盘：按 ESC（暂停菜单）或原输入框已退出编辑态时，
        // 必须把 TouchScreenKeyboard 释放掉，否则它会继续吞掉触摸，
        // 表现为暂停菜单的按钮点不到、点击穿透到游戏里。
        private static void CloseStale()
        {
            try
            {
                if (keyboard == null) { activeBox = null; return; }
                // 只有两种情况收键盘：按 ESC，或输入框已经不在编辑态（=用户点了别的地方/空白）
                bool esc = Input.GetKeyDown(KeyCode.Escape);
                bool notEditing = activeBox == null || !IsOn(activeBox);
                // 恢复稳定版判定：键盘自己报告 Done/Canceled 时也要收，
                // 否则安卓输入法关闭后我们仍以为它在编辑 → 层残留吞触摸。
                if (esc || notEditing
                    || keyboard.status == TouchScreenKeyboard.Status.Done
                    || keyboard.status == TouchScreenKeyboard.Status.Canceled)
                {
                    try { keyboard.active = false; } catch { }
                    keyboard = null;
                    activeBox = null;
                }
            }
            catch { keyboard = null; activeBox = null; }
        }

        private static bool IsOn(OpTextBox box)
        {
            try { return (bool)keyboardOnProp.GetValue(box); } catch { return false; }
        }

        // ── 关闭键盘后的"回滚守卫" ──
        // OpTextBox 的软键盘提交发生在 Done 之后的帧，比我们晚，
        // 所以关闭时不能立刻停手，要盯住几帧把重复内容削掉。
        private static OpTextBox guardBox;
        private static string guardText = "";
        private static int guardUntil;

        private static void RunGuard()
        {
            if (guardBox == null) return;
            try
            {
                if (guardText.Length == 0) { guardBox = null; return; }
                if (Time.frameCount > guardUntil) { guardBox = null; return; }
                string v = guardBox.value ?? "";
                if (v == guardText) return;
                // 只处理"后面又追加了一份"这种情况，别的改动一律放手
                if (v.Length > guardText.Length && v.StartsWith(guardText))
                {
                    guardBox.value = guardText;
                    if (logs++ < 10)
                        UnityEngine.Debug.Log("[AndroidExtras] imefix: post-close duplicate rolled back");
                }
                else
                {
                    guardBox = null;
                }
            }
            catch { guardBox = null; }
        }

        private static void OpenNative(OpTextBox box)
        {
            try
            {
                string init = box.value ?? "";
                int limit = 0;
                try { limit = box.maxLength > 0 ? box.maxLength : 0; } catch { }
                AndroidTextEditor.TryOpen(
                    "输入",
                    init,
                    box.password,
                    TouchScreenKeyboardType.Default,
                    limit,
                    text =>
                    {
                        try
                        {
                            if (text != null) box.value = Clamp(box, text);
                            SetOn(box, false);
                            if (logs++ < 20)
                                UnityEngine.Debug.Log("[AndroidExtras] imefix: native commit len="
                                    + ((box.value ?? "").Length));
                        }
                        catch { }
                    });
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] imefix: native open failed " + e);
            }
        }

        private static void SetOn(OpTextBox box, bool v)
        {
            try { keyboardOnProp.SetValue(box, v); } catch { }
        }

        private static string Clamp(OpTextBox box, string t)
        {
            try
            {
                if (!box.password && box.maxLength > 0 && t.Length > box.maxLength)
                    return t.Substring(0, box.maxLength);
            }
            catch { }
            return t;
        }

        private static void UpdateTextBox(UpdateOrig orig, OpTextBox self)
        {
            // 记录最近一次真实点击/触摸；没有点击就绝不主动弹键盘。
            // （原来只要 _KeyboardOn 为 true 就开键盘，会在无操作时自己弹出来，
            //   软键盘覆盖层吞掉触摸，导致大厅里点房间类型预选项要点很多次。）
            if (Input.GetMouseButtonDown(0)) { lastPointerDown = Time.realtimeSinceStartup; pointerSeq++; }
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Began)
                {
                    lastPointerDown = Time.realtimeSinceStartup;
                    pointerSeq++;
                    break;
                }
            CloseStale();

            // 已移除"输入框停止更新就强制关键盘"的判断：
            // 它在键盘刚打开的几帧内就会误判并把键盘关掉，
            // 导致密码框 / 玩家人数框根本弹不出输入法。
            // 现在只保留 ESC / 编辑态结束 / Done / Canceled 这几种可靠关闭条件（见 CloseStale）。

            RunGuard();


            bool wasEditing = IsOn(self);
            orig(self);

            try
            {
                if (activeBox == self && keyboard != null)
                {
                    string text = keyboard.text ?? "";
                    // 多行键盘会带回换行符，单行输入框不能要（否则长度/解析会异常）
                    if (text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
                        text = text.Replace("\r", "").Replace("\n", "");
                    if (text.Length > 0 && self.value != text)
                        self.value = Clamp(self, text);

                    if (keyboard.status != TouchScreenKeyboard.Status.Visible)
                    {
                        // 去重：键盘按"确定"时，Remix 的 OpTextBox 会把键盘内容再提交一次，
                        // 而我们每帧已经回写过一遍 → 内容被叠成两份（"abc" → "abcabc"）。
                        // 这里检测"末尾重复"，回退一份。
                        try
                        {
                            string t = keyboard.text ?? "";
                            string v = self.value ?? "";
                            if (t.Length > 0 && v.Length >= t.Length * 2 && v.EndsWith(t)
                                && v.Substring(0, v.Length - t.Length).EndsWith(t))
                            {
                                self.value = Clamp(self, v.Substring(0, v.Length - t.Length));
                                if (logs++ < 10)
                                    UnityEngine.Debug.Log("[AndroidExtras] imefix: duplicate input collapsed");
                            }
                        }
                        catch { }

                        // 交给我们自己盯 6 帧：把 OpTextBox 稍后追加的那份删掉
                        // 基准取"我们自己刚写进去的 value"，不用 keyboard.text：
                        // Done 之后 Unity 可能已把 keyboard.text 清空，用它当基准会导致守卫失效。
                        guardBox = self;
                        guardText = Clamp(self, self.value ?? "");
                        guardUntil = Time.frameCount + 15;
                        if (logs++ < 20)
                            UnityEngine.Debug.Log("[AndroidExtras] imefix: close guard len=" + guardText.Length);

                        keyboard = null;
                        SetOn(self, false);
                        activeBox = null;
                    }
                    return;
                }

                if (!wasEditing && IsOn(self) && activeBox == null && keyboard == null
                    && Time.realtimeSinceStartup - lastPointerDown < 0.5f)
                {
                    activeBox = self;
                    keyboard = TouchScreenKeyboard.Open(
                        self.value ?? "",
                        TouchScreenKeyboardType.Default,
                        autocorrection: false,
                        // 单行：与稳定版 abc0b3f9 一致。多行会导致部分安卓输入法立刻回报
                        // Canceled/Done → 关了又被重开 → 疯狂弹窗。
                        multiline: false,
                        secure: self.password,
                        alert: false,
                        textPlaceholder: "",
                        characterLimit: self.maxLength > 0 ? self.maxLength : 0);

                    if (keyboard == null)
                    {
                        activeBox = null;
                        SetOn(self, false);
                        Mark("keyboard-null");
                    }
                    else if (logs++ < 3)
                    {
                        Mark("opened");
                    }

                    if (keyboard != null)
                    {
                        activeBox = self;
                    }
                }
            }
            catch (Exception e)
            {
                if (logs++ < 5)
                    UnityEngine.Debug.LogError("[AndroidExtras] imefix update 异常 " + e.GetType().Name);
                keyboard = null;
                activeBox = null;
            }
        }

        private static void Mark(string tag)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(Application.persistentDataPath, "rainmeadow_ime.txt"),
                    DateTime.Now.ToString("HH:mm:ss") + " " + tag + "\n");
            }
            catch { }
        }
    }
}
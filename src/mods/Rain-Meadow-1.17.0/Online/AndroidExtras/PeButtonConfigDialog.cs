using System;
using System.Collections.Generic;
using Menu;
using UnityEngine;
namespace RainMeadow
{
    /// <summary>
    /// PE：虚拟按键配置大悬浮窗（分页，一页一个按钮）。
    /// 位置/大小/透明度用侧滑条（0..100 / 20..250）连续调值，也有 -/+ 微调；热键点击后按任意键绑定；
    /// 修改直接写入 RainMeadowOptions 并保存；重置会恢复该按钮的所有状态（含热键、启用、穿透）。
    /// </summary>
    internal sealed class PeButtonConfigDialog : Dialog
    {
        private sealed class Cfg
        {
            public string labelKey, descKey;
            public Configurable<int> x, y, scale, alpha;
            public Configurable<KeyCode> key;
            public Configurable<bool> enabled, pass;
            public int dx, dy, ds, da;
            public KeyCode dk;
            public bool den, dpa;
        }

        private const float W = 900f;
        private const float H = 600f;
        private const float PadX = 28f;
        private const float PadY = 20f;
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColYellow = new Color(1f, 0.90f, 0.35f);
        private static readonly Color ColValue = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Slider.SliderID[] Ids =
        {
            new Slider.SliderID("PEBtnCfgX", true),
            new Slider.SliderID("PEBtnCfgY", true),
            new Slider.SliderID("PEBtnCfgS", true),
            new Slider.SliderID("PEBtnCfgA", true),
        };

        private readonly List<Cfg> cfgs = new List<Cfg>();
        private int page;
        private MenuLabel titleLabel, pageLabel;
        private readonly MenuLabel[] valLabels = new MenuLabel[4];
        private readonly MenuLabel[] descLabels = new MenuLabel[4];
        private SimpleButton keyBtn, enBtn, passBtn, prevBtn, nextBtn, resetBtn, closeBtn;
        private bool capturing;
        private float capturingAt;
        private bool dirty;
        private float dirtyAt;

        internal PeButtonConfigDialog(ProcessManager manager) : base("", new Vector2(W, H), manager)
        {
            BuildCfgs();
            float cx = pos.x + size.x / 2f;
            float top = pos.y + size.y - PadY;

            titleLabel = NewLabel(Translate("Button configuration"), 1.85f, ColTitle);
            titleLabel.label.alignment = FLabelAlignment.Center;
            titleLabel.label.anchorX = 0.5f;
            float th = titleLabel.label.textRect.height * titleLabel.label.scale;
            titleLabel.pos = new Vector2(cx, top - th / 2f);
            dialogPage.subObjects.Add(titleLabel);
            top -= th + 10f;

            pageLabel = NewLabel("", 1.25f, ColYellow);
            pageLabel.label.alignment = FLabelAlignment.Center;
            pageLabel.label.anchorX = 0.5f;
            float ph = Mathf.Max(22f, pageLabel.label.textRect.height * pageLabel.label.scale);
            pageLabel.pos = new Vector2(cx, top - ph / 2f);
            dialogPage.subObjects.Add(pageLabel);
            top -= ph + 14f;

            float rowY = top - 8f;
            float xLeft = pos.x + PadX;
            float xRight = pos.x + size.x - PadX;

            string[] rowKeys = { "Position X", "Position Y", "Size", "Opacity" };
            string[] minusSig = { "CFG_X-", "CFG_Y-", "CFG_S-", "CFG_A-" };
            string[] plusSig = { "CFG_X+", "CFG_Y+", "CFG_S+", "CFG_A+" };
            for (int i = 0; i < 4; i++)
            {
                var rowLabel = NewLabel(Translate(rowKeys[i]), 1.3f, ColValue);
                rowLabel.pos = new Vector2(xLeft, rowY);
                dialogPage.subObjects.Add(rowLabel);

                // 滑条旋钮最大约 30 宽（两侧各溢出约 15px），与左右按钮各留 24px 间距避免穿模。
                var minus = new SimpleButton(this, dialogPage, "-", minusSig[i], new Vector2(xRight - 400f, rowY - 16f), new Vector2(56f, 32f));
                dialogPage.subObjects.Add(minus);
                var slider = new HorizontalSlider2(this, dialogPage, "", new Vector2(xRight - 320f, rowY - 5f), new Vector2(150f, 10f), Ids[i], false);
                dialogPage.subObjects.Add(slider);
                var plus = new SimpleButton(this, dialogPage, "+", plusSig[i], new Vector2(xRight - 146f, rowY - 16f), new Vector2(56f, 32f));
                dialogPage.subObjects.Add(plus);

                valLabels[i] = NewLabel("", 1.3f, ColYellow);
                valLabels[i].label.alignment = FLabelAlignment.Center;
                valLabels[i].label.anchorX = 0.5f;
                valLabels[i].pos = new Vector2(xRight - 40f, rowY);
                dialogPage.subObjects.Add(valLabels[i]);
                rowY -= 46f;
            }

            var keyLabel = NewLabel(Translate("Toggle Key"), 1.3f, ColValue);
            keyLabel.pos = new Vector2(xLeft, rowY);
            dialogPage.subObjects.Add(keyLabel);
            keyBtn = new SimpleButton(this, dialogPage, "", "CFG_KEY", new Vector2(xRight - 280f, rowY - 17f), new Vector2(280f, 34f));
            dialogPage.subObjects.Add(keyBtn);
            rowY -= 46f;

            var enLabel = NewLabel(Translate("Enable virtual button"), 1.3f, ColValue);
            enLabel.pos = new Vector2(xLeft, rowY);
            dialogPage.subObjects.Add(enLabel);
            enBtn = new SimpleButton(this, dialogPage, "", "CFG_EN", new Vector2(xRight - 280f, rowY - 17f), new Vector2(280f, 34f));
            dialogPage.subObjects.Add(enBtn);
            rowY -= 46f;

            var passLabel = NewLabel(Translate("Pass through to game"), 1.3f, ColValue);
            passLabel.pos = new Vector2(xLeft, rowY);
            dialogPage.subObjects.Add(passLabel);
            passBtn = new SimpleButton(this, dialogPage, "", "CFG_PASS", new Vector2(xRight - 280f, rowY - 17f), new Vector2(280f, 34f));
            dialogPage.subObjects.Add(passBtn);

            // 按钮用途详细说明（最多 4 行，译文用 \n 手动分行）
            var colDesc = new Color(0.82f, 0.86f, 0.92f);
            for (int i = 0; i < 4; i++)
            {
                descLabels[i] = NewLabel("", 1.08f, colDesc);
                descLabels[i].pos = new Vector2(xLeft, pos.y + 162f - i * 25f);
                dialogPage.subObjects.Add(descLabels[i]);
            }

            float bottomY = pos.y + PadY;
            prevBtn = new SimpleButton(this, dialogPage, Translate("Previous"), "CFG_PREV", new Vector2(xLeft, bottomY), new Vector2(150f, 34f));
            dialogPage.subObjects.Add(prevBtn);
            nextBtn = new SimpleButton(this, dialogPage, Translate("Next"), "CFG_NEXT", new Vector2(xLeft + 160f, bottomY), new Vector2(150f, 34f));
            dialogPage.subObjects.Add(nextBtn);
            resetBtn = new SimpleButton(this, dialogPage, Translate("Reset"), "CFG_RESET", new Vector2(pos.x + size.x - PadX - 150f - 170f, bottomY), new Vector2(160f, 34f));
            dialogPage.subObjects.Add(resetBtn);
            closeBtn = new SimpleButton(this, dialogPage, Translate("Close"), "CFG_CLOSE", new Vector2(pos.x + size.x - PadX - 150f, bottomY), new Vector2(150f, 34f));
            dialogPage.subObjects.Add(closeBtn);

            Refresh();
        }

        private void BuildCfgs()
        {
            var o = RainMeadow.rainMeadowOptions;
            if (o == null) return;
            cfgs.Add(new Cfg { labelKey = "Chat Button", descKey = "BTN_DESC_CHAT", x = o.ChatButtonXPct, y = o.ChatButtonYPct, scale = o.ChatButtonScalePct, alpha = o.ChatButtonAlphaPct, key = o.ChatButtonToggleKey, enabled = o.ChatButtonEnabled, pass = o.ChatButtonPassThrough, dx = 50, dy = 0, ds = 100, da = 100, dk = KeyCode.F8, den = true, dpa = true });
            cfgs.Add(new Cfg { labelKey = "Name Button", descKey = "BTN_DESC_NAME", x = o.NameButtonXPct, y = o.NameButtonYPct, scale = o.NameButtonScalePct, alpha = o.NameButtonAlphaPct, key = o.NameButtonToggleKey, enabled = o.NameButtonEnabled, pass = o.NameButtonPassThrough, dx = 50, dy = 100, ds = 100, da = 100, dk = KeyCode.F7, den = true, dpa = true });
            cfgs.Add(new Cfg { labelKey = "Translate Button", descKey = "BTN_DESC_TRANSLATE", x = o.TranslateButtonXPct, y = o.TranslateButtonYPct, scale = o.TranslateButtonScalePct, alpha = o.TranslateButtonAlphaPct, key = o.TranslateButtonToggleKey, enabled = o.TranslateButtonEnabled, pass = o.TranslateButtonPassThrough, dx = 58, dy = 100, ds = 100, da = 100, dk = KeyCode.F4, den = true, dpa = true });
            cfgs.Add(new Cfg { labelKey = "Spectate Button", descKey = "BTN_DESC_SPECTATE", x = o.SpecButtonXPct, y = o.SpecButtonYPct, scale = o.SpecButtonScalePct, alpha = o.SpecButtonAlphaPct, key = o.SpecButtonToggleKey, enabled = o.SpecButtonEnabled, pass = o.SpecButtonPassThrough, dx = 8, dy = 100, ds = 100, da = 100, dk = KeyCode.F6, den = true, dpa = true });
            cfgs.Add(new Cfg { labelKey = "Friend Button", descKey = "BTN_DESC_FRIEND", x = o.FriendButtonXPct, y = o.FriendButtonYPct, scale = o.FriendButtonScalePct, alpha = o.FriendButtonAlphaPct, key = o.FriendButtonToggleKey, enabled = o.FriendButtonEnabled, pass = o.FriendButtonPassThrough, dx = 92, dy = 100, ds = 100, da = 100, dk = KeyCode.F5, den = true, dpa = true });
        }

        private Cfg Cur => cfgs.Count == 0 ? null : cfgs[Mathf.Clamp(page, 0, cfgs.Count - 1)];

        private int IndexOf(Slider.SliderID id)
        {
            for (int i = 0; i < Ids.Length; i++) if (Ids[i].value == id.value) return i;
            return -1;
        }

        private Configurable<int> NumericCfg(Cfg c, int idx)
        {
            switch (idx) { case 0: return c.x; case 1: return c.y; case 2: return c.scale; case 3: return c.alpha; }
            return null;
        }

        private static int MinOf(int idx) { return idx == 2 ? 20 : 0; }
        private static int MaxOf(int idx) { return idx == 2 ? 250 : 100; }

        public override float ValueOfSlider(Slider slider)
        {
            try
            {
                var c = Cur; int idx = IndexOf(slider.ID);
                if (c == null || idx < 0) return 0f;
                var cfg = NumericCfg(c, idx); int min = MinOf(idx), max = MaxOf(idx);
                return Mathf.Clamp01((cfg.Value - min) / (float)(max - min));
            }
            catch { return 0f; }
        }

        public override void SliderSetValue(Slider slider, float setValue)
        {
            try
            {
                var c = Cur; int idx = IndexOf(slider.ID);
                if (c == null || idx < 0) return;
                var cfg = NumericCfg(c, idx); int min = MinOf(idx), max = MaxOf(idx);
                int v = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(setValue) * (max - min)) + min, min, max);
                if (v == cfg.Value) return;
                cfg.Value = v;
                dirty = true; dirtyAt = Time.unscaledTime;
                Refresh();
            }
            catch { }
        }

        private void SaveNow()
        {
            dirty = false;
            try { RainMeadow.rainMeadowOptions._SaveConfigFile(); } catch { }
        }

        private void Refresh()
        {
            try
            {
                var c = Cur;
                if (c == null) return;
                pageLabel.text = Translate(c.labelKey) + "  (" + (page + 1) + "/" + cfgs.Count + ")";
                valLabels[0].text = c.x.Value + "%";
                valLabels[1].text = c.y.Value + "%";
                valLabels[2].text = c.scale.Value + "%";
                valLabels[3].text = c.alpha.Value + "%";
                string desc = Translate(c.descKey) ?? "";
                string[] lines = desc.Split(new[] { "\\n" }, StringSplitOptions.None);
                for (int i = 0; i < descLabels.Length; i++)
                    descLabels[i].text = i < lines.Length ? lines[i] : "";
                keyBtn.menuLabel.text = capturing ? Translate("Press a key...") : c.key.Value.ToString();
                enBtn.menuLabel.text = Translate(c.enabled.Value ? "On" : "Off");
                passBtn.menuLabel.text = Translate(c.pass.Value ? "On" : "Off");
                prevBtn.buttonBehav.greyedOut = page <= 0;
                nextBtn.buttonBehav.greyedOut = page >= cfgs.Count - 1;
            }
            catch { }
        }

        private MenuLabel NewLabel(string text, float scale, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text ?? "", Vector2.zero, new Vector2(0f, 0f), false, null);
            label.label.scale = scale;
            label.label.color = color;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            return label;
        }

        private static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        private void Nudge(int idx, int delta)
        {
            var c = Cur; if (c == null) return;
            var cfg = NumericCfg(c, idx); int min = MinOf(idx), max = MaxOf(idx);
            int v = Clamp(cfg.Value + delta, min, max);
            if (v == cfg.Value) return;
            cfg.Value = v;
            dirty = true; dirtyAt = Time.unscaledTime;
            Refresh();
        }

        public override void Singal(MenuObject sender, string message)
        {
            try
            {
                if (message == "CFG_CLOSE") { try { if (dirty) SaveNow(); manager.StopSideProcess(this); } catch { } return; }
                if (capturing) return;
                var c = Cur;
                if (c == null) return;
                switch (message)
                {
                    case "CFG_PREV": capturing = false; page = Mathf.Clamp(page - 1, 0, cfgs.Count - 1); Refresh(); break;
                    case "CFG_NEXT": capturing = false; page = Mathf.Clamp(page + 1, 0, cfgs.Count - 1); Refresh(); break;
                    case "CFG_RESET":
                        c.x.Value = c.dx; c.y.Value = c.dy; c.scale.Value = c.ds; c.alpha.Value = c.da;
                        c.key.Value = c.dk; c.enabled.Value = c.den; c.pass.Value = c.dpa;
                        dirty = false; SaveNow(); Refresh(); break;
                    case "CFG_KEY": capturing = true; capturingAt = Time.unscaledTime + 0.15f; Refresh(); break;
                    case "CFG_EN": c.enabled.Value = !c.enabled.Value; SaveNow(); Refresh(); break;
                    case "CFG_PASS": c.pass.Value = !c.pass.Value; SaveNow(); Refresh(); break;
                    case "CFG_X-": Nudge(0, -5); break;
                    case "CFG_X+": Nudge(0, 5); break;
                    case "CFG_Y-": Nudge(1, -5); break;
                    case "CFG_Y+": Nudge(1, 5); break;
                    case "CFG_S-": Nudge(2, -10); break;
                    case "CFG_S+": Nudge(2, 10); break;
                    case "CFG_A-": Nudge(3, -5); break;
                    case "CFG_A+": Nudge(3, 5); break;
                }
            }
            catch (Exception e) { RainMeadow.Debug("[AndroidExtras] button config dialog: " + e.GetType().Name); }
        }

        public override void Update()
        {
            base.Update();
            try
            {
                if (dirty && Time.unscaledTime - dirtyAt > 0.35f) SaveNow();
                if (!capturing) return;
                if (Time.unscaledTime < capturingAt) return;
                if (!Input.anyKeyDown) return;
                var c = Cur;
                if (c == null) { capturing = false; return; }
                foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))
                {
                    if (kc == KeyCode.None || kc == KeyCode.Mouse0 || kc == KeyCode.Mouse1 || kc == KeyCode.Mouse2 || kc == KeyCode.Mouse3 || kc == KeyCode.Mouse4 || kc == KeyCode.Mouse5 || kc == KeyCode.Mouse6) continue;
                    if (!Input.GetKeyDown(kc)) continue;
                    if (kc != KeyCode.Escape) { c.key.Value = kc; SaveNow(); }
                    capturing = false;
                    Refresh();
                    break;
                }
            }
            catch { }
        }

        public override void ShutDownProcess()
        {
            try { if (dirty) SaveNow(); } catch { }
            base.ShutDownProcess();
        }
    }
}

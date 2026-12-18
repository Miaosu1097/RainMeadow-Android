using System;
using System.Collections.Generic;
using Menu;
using UnityEngine;
using RainMeadow.UI;
using RainMeadow.UI.Dialogs;

namespace RainMeadow
{
    /// <summary>Small centered update prompt with custom layout and colored values.</summary>
    internal sealed class UpdateChoiceDialog : Dialog
    {
        private const float DialogW = 620f;
        private const float DialogH = 370f;
        private const float TitleYFromTop = 54f;
        private const float BodyTopFromTop = 112f;
        private const float BodyLineStep = 40f;
        private const float BodyLeftMargin = 72f;
        private const float ButtonBottom = 14f;
        private const float ButtonH = 34f;

        internal UpdateChoiceDialog(ProcessManager manager, string title, string message,
            string[] labels, Action[] actions)
            : base(manager)
        {
            Vector2 center = UIUtils.ScreenCenter(manager);
            Vector2 size = new Vector2(DialogW, DialogH);
            Vector2 pos = center - size / 2f;
            float top = pos.y + size.y;

            var box = new DialogBox(this, dialogPage, " ", pos, size);
            dialogPage.subObjects.Add(box);

            AddPlainLabel(title ?? "", center.x, top - TitleYFromTop, 1.65f,
                new Color(1f, 0.94f, 0.78f), FLabelAlignment.Center, true);

            float y = top - BodyTopFromTop;
            string normalized = (message ?? "").Replace("<LINE>", "\n");
            foreach (string line in normalized.Split('\n'))
            {
                if (line.Length > 0) AddRichLine(line, center.x, y);
                y -= BodyLineStep;
            }

            BuildButtons(pos, size, labels, actions);
        }

        private void AddPlainLabel(string text, float x, float y, float scale, Color color,
            FLabelAlignment align, bool big)
        {
            if (string.IsNullOrEmpty(text)) return;
            var label = new MenuLabel(this, dialogPage, text, Vector2.zero, Vector2.zero, big, null);
            label.label.alignment = align;
            label.label.anchorX = align == FLabelAlignment.Center ? 0.5f : 0f;
            label.label.anchorY = 0.5f;
            label.label.scale = scale;
            label.label.color = color;
            label.pos = new Vector2(x, y);
            dialogPage.subObjects.Add(label);
        }

        private void AddRichLine(string rich, float centerX, float y)
        {
            var parts = new List<MenuLabel>();
            float total = 0f;
            foreach (var seg in RichText.Parse(rich))
            {
                if (seg == null || seg.isNewline || string.IsNullOrEmpty(seg.text)) continue;
                var label = new MenuLabel(this, dialogPage, seg.text, Vector2.zero, Vector2.zero,
                    seg.bold, null);
                label.label.alignment = FLabelAlignment.Left;
                label.label.anchorX = 0f;
                label.label.anchorY = 0.5f;
                float scale = 1.0f * seg.scale;
                label.label.scale = scale;
                label.label.color = seg.color;
                float width = label.label.textRect.width * scale;
                parts.Add(label);
                total += width;
            }
            float x = centerX - total / 2f;
            foreach (var label in parts)
            {
                dialogPage.subObjects.Add(label);
                label.pos = new Vector2(x, y);
                x += label.label.textRect.width * label.label.scale;
            }
        }

        private void BuildButtons(Vector2 pos, Vector2 size, string[] labels, Action[] actions)
        {
            int count = labels?.Length ?? 0;
            if (count == 0) return;
            // SimpleButton/SimplerButton pos is the bottom-left corner of the button.
            float y = pos.y + ButtonBottom;
            float leftX = pos.x + 24f;
            float rightEdge = pos.x + size.x - 24f;
            float centerX = pos.x + size.x / 2f;

            if (count >= 3)
            {
                AddButton(labels[0], actions, 0, leftX, y, 120f);
                AddButton(labels[1], actions, 1, centerX - 95f, y, 190f);
                AddButton(labels[2], actions, 2, rightEdge - 100f, y, 100f);
            }
            else
            {
                AddButton(labels[0], actions, 0, leftX, y, 160f);
                if (count > 1) AddButton(labels[1], actions, 1, rightEdge - 100f, y, 100f);
            }
        }

        private void AddButton(string text, Action[] actions, int index,
            float x, float y, float width)
        {
            var button = new SimplerButton(this, dialogPage, text ?? "",
                new Vector2(x, y), new Vector2(width, ButtonH));
            button.OnClick += _ =>
            {
                try { manager.StopSideProcess(this); } catch { }
                try { if (actions != null && index < actions.Length) actions[index]?.Invoke(); } catch { }
            };
            dialogPage.subObjects.Add(button);
        }

    }
}

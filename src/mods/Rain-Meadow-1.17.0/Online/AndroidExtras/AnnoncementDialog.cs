using System;
using System.Collections.Generic;
using Menu;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// Displays player announcements.
    ///
    /// The layout supports the following features:
    ///   Adjustable title, subtitle, and version labels
    ///   A centered title sized to fit the available width
    ///   The announcement version and time below the title
    ///   The Meadow version in the lower-left corner
    ///   Text-sized custom buttons in the lower-right corner
    ///   Rich text with scrolling for longer announcements
    ///
    /// This Dialog subclass adds its controls to dialogPage.
    /// The Signal override dispatches button actions.
    ///
    /// Close the dialog with manager.StopSideProcess(this).
    /// When the main process is already MainMenu, requesting a switch to MainMenu
    /// leaves the dialog open.
    /// </summary>
    internal sealed class AnnoncementDialog : Dialog
    {
        // ---- Layout ----
        private const float PadX = 36f;
        private const float PadY = 24f;

        // Font sizes are scaled by 1.5 except for button text.
        private const float TitleMaxScale = 2.04f;   // 1.36 * 1.5
        private const float TitleMinScale = 0.93f;   // 0.62 * 1.5
        private const float TitleBoxH = 112f;
        private const float SubtitleScale = 1.08f;   // 0.72 * 1.5
        private const float BodyScale = 1.23f;       // 0.82 * 1.5
        private const float VersionScale = 0.93f;    // 0.62 * 1.5
        private const float LineGap = 30f;           // Minimum line height.

        // Button text size and height are fixed.
        private const float ButtonH = 36f;
        private const float ButtonPadX = 24f;
        private const float ButtonGap = 12f;
        private const float ButtonTextScale = 0.75f;

        private const string SignalPrefix = "RMExtra_BTN_";

        /// <summary>Sizes the dialog to fit the current screen.</summary>
        private static Vector2 CalcSize()
        {
            float sw = UnityEngine.Screen.width;
            float sh = UnityEngine.Screen.height;
            float w = Mathf.Min(900f, sw - 60f);
            float h = Mathf.Min(580f, sh - 60f);
            return new Vector2(w, h);
        }

        // ---- Content ----
        private readonly string title;
        private readonly string subtitle;
        // 副标题右侧附加信息（"手机雨甸最新版本：X（状态）"），可为空
        private readonly string subtitleNote;
        // 强制更新公告：在没有点"更新"之前，不允许被关闭（拦返回键/其它关闭路径）
        private readonly bool mandatory;
        private bool allowClose;
        // 副标题右侧附加信息的颜色状态：1=公告更新(绿) 0=相同(白) 2=本地更新(红)
        private readonly int subtitleNoteState;
        // 副标题行中心 Y，供右侧附加信息对齐
        private float subtitleCenterY;
        // 居中副标题的右边界（用于判断右侧附加信息是否会盖住它）
        private float subtitleRightEdge;
        private readonly string bodyRich;
        private readonly string versionLine;
        private readonly Action onUpdate;
        private readonly Action<string> onDismiss;
        private readonly List<ButtonSpec> buttons;

        // Optional image frames played at the configured frame rate.
        private readonly List<Texture2D> frames;
        private readonly float fps;
        private FSprite imageSprite;
        // ── 图片裁剪（方案 B1：横条切片）──
        // 把图片按 stripPx（纹理像素）切成若干横条，各自是一个 FSprite；
        // 滚动时逐条判断是否完整落在视口内，越界的条隐藏 ——
        // 视觉上就是"图片滑到白线处被切断"，不依赖对话框底色（无遮罩色差）。
        private readonly List<FSprite> strips = new List<FSprite>();
        private List<FAtlasElement[]> stripElements;
        private float imageBaseTop;
        private float imageScale = 1f;
        private const float StripPx = 8f;
        private float measureTopY;
        private readonly string atlasPrefix = "RMExtra_Frame_" + Guid.NewGuid().ToString("N") + "_";
        private FAtlas[] frameAtlases;
        private float animTimer;
        private int animIndex;

        // ---- Body scrolling ----
        private sealed class Piece
        {
            internal MenuLabel label;
            internal float baseY;   // Vertical position at scrollY == 0.
            internal float halfH;
        }

        private readonly List<Piece> pieces = new List<Piece>();
        private MenuLabel measureLabel;

        private float bodyTop;
        private float bodyBottom;
        private float contentH;
        private float viewH;
        private float scrollY;
        private float maxScroll;

        private FSprite scrollTrack;
        private FSprite scrollThumb;
        // 滚动条轨道的实际上下边界（比内容视口略收，见 PlaceScrollbar）
        private float trackTop;
        private float trackBottom;

        internal AnnoncementDialog(ProcessManager manager,
                                   string title,
                                   string subtitle,
                                   string bodyRich,
                                   string versionLine,
                                   List<ButtonSpec> buttons,
                                   Action onUpdate,
                                   Action<string> onDismiss = null,
                                   List<Texture2D> frames = null,
                                   float fps = 8f,
                                   string subtitleNote = null,
                                   int subtitleNoteState = 0,
                                   bool mandatory = false)
            : base("", CalcSize(), manager)
        {
            this.title = title ?? "";
            this.subtitle = subtitle ?? "";
            this.subtitleNote = subtitleNote ?? "";
            this.subtitleNoteState = subtitleNoteState;
            this.mandatory = mandatory;
            this.bodyRich = bodyRich ?? "";
            this.versionLine = versionLine ?? "";
            this.buttons = buttons ?? new List<ButtonSpec>();
            this.onUpdate = onUpdate;
            this.onDismiss = onDismiss;
            this.frames = frames ?? new List<Texture2D>();
            this.fps = fps <= 0f ? 8f : fps;
        }

        internal sealed class ButtonSpec
        {
            internal string text;
            internal string url;      // Opens the URL in a browser when set.
            internal bool isUpdate;   // Starts the update download when true.
            internal string action;   // "close" persists the read marker; "close_session" only hides for this launch.
            internal Action onSelect; // Custom action: close the dialog, then run this callback.
        }

        // ============ Build ============

        /// <summary>
        /// Builds the dialog controls.
        /// Returns false if construction fails so the caller can leave
        /// the announcement unread.
        /// </summary>
        internal bool Build()
        {
            try
            {
                float left = pos.x + PadX;
                float top = pos.y + size.y - PadY;

                top = PlaceTitle(top);
                if (!string.IsNullOrEmpty(subtitle)) top = PlaceSubtitle(top - 6f);
                top = PlaceSubtitleNote(top);
                top -= 10f;
                top = PlaceDivider(top);
                // 白线（分隔线）下方就是内容视口的上边界：图片与文字都在这里被"切断"
                bodyTop = top;
                bodyBottom = pos.y + PadY + ButtonH + 20f;
                viewH = Mathf.Max(1f, bodyTop - bodyBottom);
                measureTopY = bodyTop;

                float contentCursor = bodyTop;
                if (frames.Count > 0) contentCursor = PlaceImageFlow(bodyTop);


                measureLabel = NewLabel("", false);
                measureLabel.label.isVisible = false;
                measureLabel.pos = new Vector2(-10000f, -10000f);
                Add(measureLabel);

                BuildBody(left, contentCursor - 6f);

                if (!string.IsNullOrEmpty(versionLine)) PlaceVersion(left, pos.y + PadY);
                PlaceButtons();
                PlaceScrollbar();
                ApplyScroll(0f);

                UnityEngine.Debug.Log("[AndroidExtras] dialog built: pieces=" + pieces.Count
                                      + " contentH=" + contentH + " viewH=" + viewH
                                      + " maxScroll=" + maxScroll);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] dialog build error: " + e);
                return false;
            }
        }

        private float PlaceTitle(float top)
        {
            if (string.IsNullOrEmpty(title)) return top;

            float boxW = size.x - PadX * 2f;

            // Reduce the scale until the title fits within the available width.
            float scale = TitleMaxScale;
            var label = NewLabel(title, true);
            label.label.alignment = FLabelAlignment.Center;
            label.label.anchorY = 0.5f;

            for (int i = 0; i < 18; i++)
            {
                label.label.scale = scale;
                float w = label.label.textRect.width * scale;
                if (w <= boxW) break;
                scale -= 0.07f;
                if (scale < TitleMinScale) { scale = TitleMinScale; break; }
            }

            label.label.scale = scale;
            label.label.color = new Color(1f, 0.94f, 0.78f);

            float yCenter = top - TitleBoxH / 2f;
            label.pos = new Vector2(pos.x + size.x / 2f, yCenter);
            Add(label);

            return top - TitleBoxH - 2f;
        }

        private float PlaceSubtitle(float top)
        {
            var label = NewLabel(subtitle, false);
            // 贴内容区最左：用 anchorX=0 直接钉住左边界，不依赖 textRect 测量
            // （Futile 对中文的 textRect 宽度会明显偏小，靠测量定位会错位）
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            label.label.scale = SubtitleScale * 1.1f;
            label.label.color = new Color(0.72f, 0.72f, 0.78f);
            float h = label.label.textRect.height * label.label.scale;
            float left = pos.x + PadX;
            label.pos = new Vector2(left, top - h / 2f);
            subtitleCenterY = label.pos.y;
            subtitleRightEdge = left + label.label.textRect.width * label.label.scale;
            Add(label);
            return top - h - 2f;
        }

        /// <summary>
        /// 副标题右侧的"手机雨甸最新版本：X（当前版本/可更新！/勿更新-会回退！）"。
        /// 右对齐到内容右边界，与副标题同一行居中横线，字号略小于副标题。
        /// </summary>
        private float PlaceSubtitleNote(float top)
        {
            if (string.IsNullOrEmpty(subtitleNote)) return top;
            var label = NewLabel(subtitleNote, false);
            // 贴内容区最右：anchorX=1 直接把右端钉在右边界上，
            // 这样即使中文 textRect 测量偏小，文字也不会向左溢出盖住"公告 #N + 时间"。
            label.label.alignment = FLabelAlignment.Right;
            label.label.anchorX = 1f;
            label.label.anchorY = 0.5f;
            label.label.scale = SubtitleScale * 1.1f;   // 与左侧副标题同字号
            // 颜色：公告更新=绿，版本一致=白，本地比公告新=红（提醒会回退）
            label.label.color = subtitleNoteState == 1
                ? new Color(0.42f, 0.86f, 0.45f)
                : subtitleNoteState == 2
                    ? new Color(0.95f, 0.42f, 0.42f)
                    : new Color(0.95f, 0.95f, 0.98f);
            float right = pos.x + size.x - PadX + 6f;
            label.pos = new Vector2(right, subtitleCenterY);
            Add(label);
            return top;
        }

        private float PlaceDivider(float top)
        {
            var sprite = new FSprite("pixel", true);
            sprite.color = new Color(0.32f, 0.32f, 0.38f);
            sprite.alpha = 0.85f;
            sprite.scaleX = size.x - PadX * 2f;
            sprite.scaleY = 1.2f;
            sprite.SetPosition(new Vector2(pos.x + size.x / 2f, top));
            (dialogPage as MenuObject).Container.AddChild(sprite);

            return top - 16f;
        }

        // ============ Body wrapping and scrolling ============

        private float Measure(string text, float scale)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            measureLabel.label.text = text;
            measureLabel.label.scale = scale;
            return measureLabel.label.textRect.width * scale;
        }

        /// <summary>Finds the longest text prefix that fits the available width.</summary>
        private int FitChars(string text, float scale, float avail)
        {
            if (avail <= 0f) return 0;
            int lo = 0;
            int hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Measure(text.Substring(0, mid), scale) <= avail) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }

        private void BuildBody(float left, float top)
        {
            if (string.IsNullOrEmpty(bodyRich)) { contentH = 0f; return; }

            var segments = RichText.Parse(bodyRich);
            float right = pos.x + size.x - PadX - 12f;

            float cursorX = left;
            float cursorY = top;
            float lineH = 0f;

            foreach (var seg in segments)
            {
                if (seg.isNewline)
                {
                    cursorY -= Mathf.Max(lineH, LineGap);
                    cursorX = left;
                    lineH = 0f;
                    continue;
                }
                if (string.IsNullOrEmpty(seg.text)) continue;

                float scale = BodyScale * seg.scale;
                string rest = seg.text;

                while (rest.Length > 0)
                {
                    float avail = right - cursorX;
                    float fullW = Measure(rest, scale);

                    if (fullW <= avail)
                    {
                        AddPiece(rest, cursorX, cursorY, scale, seg, ref lineH);
                        cursorX += fullW;
                        rest = "";
                        break;
                    }

                    // Split the run to fill the remaining space on this line.
                    if (cursorX > left + 0.5f)
                    {
                        int n = FitChars(rest, scale, avail);
                        if (n <= 0) n = 1;
                        string piece = rest.Substring(0, n);
                        rest = rest.Substring(n);

                        AddPiece(piece, cursorX, cursorY, scale, seg, ref lineH);
                        cursorX += Measure(piece, scale);
                        cursorY -= Mathf.Max(lineH, LineGap);
                        cursorX = left;
                        lineH = 0f;
                        continue;
                    }

                    // Split an oversized run at the start of a line.
                    int fit = FitChars(rest, scale, avail);
                    if (fit <= 0) fit = 1;
                    string head = rest.Substring(0, fit);
                    rest = rest.Substring(fit);

                    AddPiece(head, cursorX, cursorY, scale, seg, ref lineH);
                    cursorX += Measure(head, scale);
                    cursorY -= Mathf.Max(lineH, LineGap);
                    cursorX = left;
                    lineH = 0f;
                }
            }

            float contentBottom = cursorY - Mathf.Max(lineH, LineGap);
            // 内容总高按"视口顶（白线）→ 内容末行"算，这样图片也算进滚动范围
            contentH = Mathf.Max(0f, measureTopY - contentBottom);
        }

        private void AddPiece(string text, float x, float y, float scale,
                              RichText.Segment seg, ref float lineH)
        {
            var label = NewLabel(text, seg.bold);
            label.label.scale = scale;
            label.label.color = seg.color;

            float w = label.label.textRect.width * scale;
            float h = label.label.textRect.height * scale;

            label.pos = new Vector2(x + w / 2f, y - h / 2f);
            Add(label);

            pieces.Add(new Piece { label = label, baseY = y - h / 2f, halfH = h / 2f });

            lineH = Mathf.Max(lineH, h);
        }

        // ============ Scrolling ============

        public override void Update()
        {
            base.Update();

            try
            {
                TickAnimation();

                if (maxScroll <= 0.5f) return;

                float delta = 0f;

                // Touch dragging.
                if (Input.touchCount > 0)
                {
                    var t = Input.GetTouch(0);
                    if (t.phase == TouchPhase.Moved)
                        delta -= t.deltaPosition.y * 1.6f;
                }

                // Disable mouse wheel handling if the axis is unavailable.
                if (wheelAxisOk)
                {
                    try
                    {
                        float wheel = Input.GetAxis("Mouse ScrollWheel");
                        if (Mathf.Abs(wheel) > 0.001f) delta += wheel * 900f;
                    }
                    catch { wheelAxisOk = false; }
                }

                // Keyboard and controller input.
                if (Input.GetKey(KeyCode.UpArrow)) delta += 320f * Time.deltaTime;
                if (Input.GetKey(KeyCode.DownArrow)) delta -= 320f * Time.deltaTime;

                if (Mathf.Abs(delta) > 0.01f) ApplyScroll(scrollY + delta);
            }
            catch { }
        }

        private static bool wheelAxisOk = true;

        private void ApplyScroll(float value)
        {
            scrollY = Mathf.Clamp(value, 0f, maxScroll);
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p.label == null) continue;
                float y = p.baseY + scrollY;
                p.label.pos = new Vector2(p.label.pos.x, y);
                // 只有完整落在内容视口 [bodyBottom, bodyTop] 内的行才显示：
                // 白线以上（标题区）与按钮区以下的文字都被隐藏，不会被"切一半"露出来。
                p.label.label.isVisible =
                    (y + p.halfH) <= bodyTop + 0.01f && (y - p.halfH) >= bodyBottom - 0.01f;
            }
            LayoutStrips(scrollY);
            UpdateThumb();
        }

        private void PlaceScrollbar()
        {
            float x = pos.x + size.x - 22f;
            // 滚动条：高度收缩为上一版的 2/3，中心保持在内容区中线略上（+4px）
            float fullH = Mathf.Max(0f, (bodyTop - bodyBottom) - 10f);
            float trackH = fullH * (2f / 3f);
            float mid = (bodyTop + bodyBottom) / 2f + 4f;
            trackTop = mid + trackH / 2f;
            trackBottom = mid - trackH / 2f;
            if (trackH <= 0f) return;

            scrollTrack = new FSprite("pixel", true);
            scrollTrack.color = new Color(0.30f, 0.30f, 0.36f);
            scrollTrack.alpha = 0.55f;
            scrollTrack.scaleX = 5f;
            scrollTrack.scaleY = trackH;
            scrollTrack.SetPosition(new Vector2(x, mid));
            (dialogPage as MenuObject).Container.AddChild(scrollTrack);

            var rect = (dialogPage as MenuObject).Container;
            scrollThumb = new FSprite("pixel", true);
            scrollThumb.color = new Color(0.86f, 0.86f, 0.94f);
            scrollThumb.alpha = 0.9f;
            scrollThumb.scaleX = 5f;
            scrollThumb.SetPosition(new Vector2(x, mid));
            rect.AddChild(scrollThumb);

            maxScroll = Mathf.Max(0f, contentH - viewH);
            bool need = maxScroll > 0.5f;
            scrollTrack.isVisible = need;
            scrollThumb.isVisible = need;
        }

        private void UpdateThumb()
        {
            if (scrollTrack == null || scrollThumb == null) return;

            bool need = maxScroll > 0.5f;
            scrollTrack.isVisible = need;
            scrollThumb.isVisible = need;
            if (!need) return;

            float trackH = trackTop - trackBottom;
            float thumbH = Mathf.Max(30f, trackH * (viewH / Mathf.Max(1f, contentH)));
            thumbH = Mathf.Min(thumbH, trackH);
            float t = scrollY / maxScroll;                     // Zero corresponds to the top of the scroll area.
            float topY = trackTop - thumbH / 2f;
            float bottomY = trackBottom + thumbH / 2f;
            float y = Mathf.Lerp(topY, bottomY, t);

            scrollThumb.scaleY = thumbH;
            scrollThumb.SetPosition(new Vector2(scrollThumb.x, y));
        }

        // ============ Images ============

        /// <summary>
        /// Scales the image to fit the available width while preserving its aspect ratio.
        /// Caps the image area at 34 percent of the dialog height.
        /// </summary>
        /// <summary>
        /// 公告图片（方案 B1：横条切片）。
        ///
        /// 把第一帧图片按 StripPx 切成若干横条，每条一个 FSprite（共用同一 atlas，
        /// 用克隆的 FAtlasElement 改 uvRect，不额外占纹理内存）。
        /// 返回内容流的下一个 y（图片下方）。
        /// </summary>
        private float PlaceImageFlow(float top)
        {
            try
            {
                float availW = size.x - PadX * 2f;
                float maxH = size.y * 0.34f;
                var tex = frames[0];
                if (tex == null) return top;

                float ratio = (float)tex.height / Mathf.Max(1, tex.width);
                float w = availW;
                float h = w * ratio;
                if (h > maxH)
                {
                    h = maxH;
                    w = h / Mathf.Max(0.0001f, ratio);
                }

                frameAtlases = new FAtlas[frames.Count];
                for (int i = 0; i < frames.Count; i++)
                {
                    frameAtlases[i] = Futile.atlasManager.LoadAtlasFromTexture(
                        atlasPrefix + i, frames[i], false);
                }
                var at0 = frameAtlases[0];
                if (at0 == null || at0.elements.Count == 0)
                {
                    ReleaseImages();
                    return top;
                }

                float scaleX = w / Mathf.Max(1f, tex.width);
                float scaleY = h / Mathf.Max(1f, tex.height);
                imageScale = scaleY;
                imageBaseTop = top;

                int count = Mathf.Max(1, Mathf.CeilToInt(tex.height / StripPx));
                stripElements = new List<FAtlasElement[]>(frames.Count);
                for (int f = 0; f < frames.Count; f++)
                {
                    var atlas = frameAtlases[f];
                    if (atlas == null || atlas.elements.Count == 0)
                    {
                        stripElements.Add(null);
                        continue;
                    }
                    var src = atlas.elements[0];
                    var arr = new FAtlasElement[count];
                    for (int s = 0; s < count; s++)
                    {
                        float y0 = s * StripPx;
                        float y1 = Mathf.Min(tex.height, y0 + StripPx);
                        arr[s] = MakeStripElement(src, y0 / tex.height, y1 / tex.height, tex.width);
                    }
                    stripElements.Add(arr);
                }

                var container = (dialogPage as MenuObject).Container;
                for (int s = 0; s < count; s++)
                {
                    var element = stripElements[0]?[s];
                    if (element == null) continue;
                    var sprite = new FSprite(element);
                    sprite.scaleX = scaleX;
                    sprite.scaleY = scaleY;
                    sprite.SetPosition(new Vector2(pos.x + size.x / 2f, top));
                    container.AddChild(sprite);
                    strips.Add(sprite);
                }

                LayoutStrips(0f);
                return top - h - 12f;
            }
            catch (Exception e)
            {
                ReleaseImages();
                UnityEngine.Debug.LogError("[AndroidExtras] place image failed: " + e);
                return top;
            }
        }

        /// <summary>取 src 元素中"从上往下 t0..t1（0=顶部，1=底部）"这一段，做成一枚新的 atlas 元素。</summary>
        private static FAtlasElement MakeStripElement(FAtlasElement src, float t0, float t1, float texWidth)
        {
            float x0 = src.uvRect.xMin;
            float x1 = src.uvRect.xMax;
            // Futile 的 uv 原点在左下角，所以"从上往下"要反过来算
            float yTop = src.uvRect.yMin + src.uvRect.height * (1f - t0);
            float yBottom = src.uvRect.yMin + src.uvRect.height * (1f - t1);

            var element = src.Clone();
            element.uvRect = new Rect(x0, yBottom, x1 - x0, Mathf.Max(0.0001f, yTop - yBottom));
            element.uvTopLeft = new Vector2(x0, yTop);
            element.uvTopRight = new Vector2(x1, yTop);
            element.uvBottomLeft = new Vector2(x0, yBottom);
            element.uvBottomRight = new Vector2(x1, yBottom);

            float stripHeightPx = (t1 - t0) * src.sourceSize.y;
            element.sourceRect = new Rect(0f, 0f, texWidth, stripHeightPx);
            element.sourceSize = new Vector2(texWidth, stripHeightPx);
            element.isTrimmed = false;
            return element;
        }

        /// <summary>按当前滚动量摆放横条，并把越出视口（白线以上 / 按钮区以下）的条隐藏。</summary>
        private void LayoutStrips(float scroll)
        {
            if (strips.Count == 0) return;
            float x = pos.x + size.x / 2f;
            float yTop = imageBaseTop + scroll;
            float cursorY = yTop;
            for (int s = 0; s < strips.Count; s++)
            {
                var sprite = strips[s];
                if (sprite == null) continue;
                float stripH = (sprite.element != null ? sprite.element.sourceSize.y : StripPx) * imageScale;
                float centerY = cursorY - stripH / 2f;
                sprite.SetPosition(new Vector2(x, centerY));
                float topEdge = centerY + stripH / 2f;
                float bottomEdge = centerY - stripH / 2f;
                // 只有完整落在 [bodyBottom, bodyTop] 内的条才显示 → 白线处天然"切断"
                sprite.isVisible = topEdge <= bodyTop + 0.01f && bottomEdge >= bodyBottom - 0.01f;
                cursorY -= stripH;
            }
        }

        private void ReleaseImages()
        {
            for (int i = 0; i < strips.Count; i++)
            {
                try { strips[i]?.RemoveFromContainer(); } catch { }
            }
            strips.Clear();
            stripElements = null;
            imageSprite?.RemoveFromContainer();
            imageSprite = null;
            for (int i = 0; i < frames.Count; i++)
            {
                var atlas = frameAtlases?[i];
                if (atlas != null)
                    Futile.atlasManager.UnloadAtlas(atlas.name);
                else if (frames[i] != null)
                    UnityEngine.Object.Destroy(frames[i]);
            }
            frameAtlases = null;
            frames.Clear();
        }

        public override void ShutDownProcess()
        {
            // 强制更新公告：玩家点"更新"之前不允许被关掉（拦返回键等所有关闭路径）
            if (mandatory && !allowClose)
            {
                UnityEngine.Debug.Log("[AndroidExtras] mandatory notice: close blocked");
                return;
            }
            try { ReleaseImages(); }
            finally { base.ShutDownProcess(); }
        }

        private void TickAnimation()
        {
            if (strips.Count == 0 || stripElements == null || stripElements.Count <= 1) return;
            animTimer += Time.deltaTime;
            float interval = 1f / fps;
            if (animTimer < interval) return;
            animTimer -= interval;
            animIndex = (animIndex + 1) % stripElements.Count;
            var frame = stripElements[animIndex];
            if (frame == null) return;
            int count = Mathf.Min(strips.Count, frame.Length);
            for (int i = 0; i < count; i++)
            {
                if (frame[i] != null) strips[i].element = frame[i];
            }
        }

        // ============ Footer ============

        private void PlaceVersion(float left, float bottomY)
        {
            var label = NewLabel(versionLine, false);
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorY = 0.5f;
            label.label.scale = VersionScale;
            label.label.color = new Color(0.56f, 0.56f, 0.62f);

            float h = label.label.textRect.height * VersionScale;
            float w = label.label.textRect.width * VersionScale;
            label.pos = new Vector2(left + w / 2f, bottomY + h / 2f + 2f);
            Add(label);
        }

        private void PlaceButtons()
        {
            if (buttons.Count == 0)
                buttons.Add(new ButtonSpec { text = "关闭" });

            // Measure the buttons using the fixed text size.
            var widths = new float[buttons.Count];
            for (int i = 0; i < buttons.Count; i++)
            {
                var probe = NewLabel(buttons[i].text ?? "", false);
                probe.label.scale = ButtonTextScale;
                float tw = probe.label.textRect.width * probe.label.scale;
                RemoveNode(probe);
                widths[i] = Mathf.Max(104f, tw + ButtonPadX * 2f);
            }

            // Lay out the buttons from right to left.
            // 右边距 16 → 23（相对最初左移 7px）：上一版 26 略多，回收 3px
            float x = pos.x + size.x - PadX - 23f;
            float y = pos.y + PadY + ButtonH / 2f;

            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                float w = widths[i];
                x -= w;

                string signal = SignalPrefix + i;
                var btn = new SimpleButton(this, dialogPage, buttons[i].text ?? "", signal,
                                           new Vector2(x + w / 2f, y),
                                           new Vector2(w, ButtonH));

                dialogPage.subObjects.Add(btn);
                x -= ButtonGap;
            }
        }

        // ============ Button actions ============

        public override void Singal(MenuObject sender, string message)
        {
            if (message != null && message.StartsWith(SignalPrefix, StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring(SignalPrefix.Length), out idx)
                    && idx >= 0 && idx < buttons.Count)
                {
                    var spec = buttons[idx];

                    // A manifest button may declare action "update" instead of
                    // relying on the code-side flag, so announcements can be
                    // authored entirely in version.json.
                    if (spec.isUpdate
                        || string.Equals(spec.action, "update", StringComparison.OrdinalIgnoreCase))
                    {
                        allowClose = true;   // 点更新后允许关闭本公告
                        CloseSelf();
                        if (onUpdate != null) onUpdate();
                        return;
                    }

                    if (spec.onSelect != null)
                    {
                        allowClose = true;
                        CloseSelf();
                        spec.onSelect();
                        return;
                    }

                    if (!string.IsNullOrEmpty(spec.url))
                    {
                        try { Application.OpenURL(spec.url); } catch { }
                        return;   // Keep the dialog open so the player can follow other links.
                    }

                    // A close button: let the owner persist or scope the dismissal.
                    CloseSelf();
                    if (onDismiss != null) onDismiss(spec.action ?? "close");
                    return;
                }
            }

            base.Singal(sender, message);
        }

        /// <summary>
        /// Closes this dialog.
        /// Stop the dialog as a side process attached to the current main loop.
        /// A switch to the current main process is ignored.
        /// </summary>
        /// <summary>
        /// 强制更新公告：在玩家点"更新"之前不允许被关掉（拦返回键、拦任何 StopSideProcess）。
        /// </summary>
        private void CloseSelf()
        {
            try
            {
                manager.StopSideProcess(this);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] close failed: " + e);
            }
        }

        // ============ Utilities ============

        private MenuLabel NewLabel(string text, bool big)
        {
            return new MenuLabel(this, dialogPage, text ?? "", Vector2.zero,
                                 new Vector2(0f, 0f), big, null);
        }

        private void Add(MenuObject obj)
        {
            dialogPage.subObjects.Add(obj);
        }

        private void RemoveNode(MenuObject obj)
        {
            try
            {
                dialogPage.subObjects.Remove(obj);
                obj.RemoveSprites();
            }
            catch { }
        }
    }
}
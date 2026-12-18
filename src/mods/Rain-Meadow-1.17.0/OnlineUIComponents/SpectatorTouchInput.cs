using UnityEngine;

namespace RainMeadow
{
    internal sealed class SpectatorTouchInput
    {
        private readonly Vector3[] corners = new Vector3[4];
        private int? fingerId;
        private int sampledFrame = -1;

        internal bool HasPointer { get; private set; }
        internal bool Began { get; private set; }
        internal bool Held { get; private set; }
        internal bool Canceled { get; private set; }
        internal Vector2 Position { get; private set; }

        internal void Sample()
        {
            if (sampledFrame == Time.frameCount) return;
            sampledFrame = Time.frameCount;
            HasPointer = Began = Held = Canceled = false;
            if (Application.platform != RuntimePlatform.Android || Input.simulateMouseWithTouches)
            {
                HasPointer = Canceled = fingerId.HasValue;
                fingerId = null;
                return;
            }

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (fingerId.HasValue ? touch.fingerId != fingerId : touch.phase != TouchPhase.Began)
                    continue;

                Began = !fingerId.HasValue;
                Canceled = touch.phase == TouchPhase.Canceled;
                Held = touch.phase != TouchPhase.Ended && !Canceled;
                fingerId = Held ? touch.fingerId : null;
                HasPointer = true;
                Position = ToMenuPosition(touch.position);
                return;
            }

            if (fingerId.HasValue)
            {
                fingerId = null;
                HasPointer = Canceled = true;
            }
        }

        private Vector2 ToMenuPosition(Vector2 point)
        {
            var area = new Rect(0f, 0f, Screen.width, Screen.height);
#if RAIN_MEADOW_ANDROID
            // Match the target Futile.mousePosition conversion, including a letterboxed display.
            var image = Futile.instance?.PortCameraImage;
            if (image != null)
            {
                var display = PortDisplay.ScreenRect;
                if (display.width <= 1f)
                {
                    image.rectTransform.GetWorldCorners(corners);
                    var canvas = image.canvas;
                    var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                    Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                    display = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                }
                if (display.width > 1f && display.height > 1f) area = display;
            }
#endif
            return new Vector2(
                (point.x - area.xMin) * Futile.screen.pixelWidth / area.width,
                (point.y - area.yMin) * Futile.screen.pixelHeight / area.height);
        }
    }
}

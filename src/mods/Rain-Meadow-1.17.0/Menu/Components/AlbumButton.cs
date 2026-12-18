using Menu;
using UnityEngine;

namespace RainMeadow.UI.Components
{
    public class AlbumButton : IllustrationButton, IHaveADescription
    {
        public FSprite ring;

        public AlbumButton(Menu.Menu menu, MenuObject owner, Vector2 pos, float desiredWidth, string fileName, string description = "")
            : base(menu, owner, pos, "", fileName)
        {
            float scale = desiredWidth / size.x;
            portrait.sprite.scale = scale;
            size *= scale;
            this.description = description;

            roundedRect.RemoveSprites();
            RemoveSubObject(roundedRect);
            selectRect.RemoveSprites();
            RemoveSubObject(selectRect);

            ring = new FSprite("Futile_White")
            {
                shader = menu.manager.rainWorld.Shaders["VectorCircle"],
            };
            Container.AddChild(ring);
            ring.MoveInFrontOfOtherNode(portrait.sprite);
        }

        public override void GrafUpdate(float timeStacker)
        {
            base.GrafUpdate(timeStacker);
            if (ring == null) return;
            float bump = (buttonBehav.sizeBump + 0.5f * Mathf.Sin(buttonBehav.extraSizeBump * Mathf.PI)) * (buttonBehav.clicked ? 0f : 1f);
            float radius = size.x / 2f + 2f + 3f * bump;
            ring.SetPosition(DrawPos(timeStacker) + size / 2f);
            ring.scale = radius / 8f;
            ring.alpha = 2f / radius;
            ring.color = InterpColor(timeStacker, Menu.Menu.MenuColor(Menu.Menu.MenuColors.MediumGrey));
            portrait.sprite.rotation = Mathf.Lerp(lastSpin, spin, timeStacker);

        }
        public float spin, lastSpin;
        /// <summary>音乐暂停/停止时置 true，唱片停止旋转（恢复播放时继续转）。</summary>
        public bool Paused;
        public override void Update()
        {
            base.Update();
            lastSpin = spin;
            // 固定转速（不再随按钮高亮/选中状态提速，避免“有时转得飞快”），并做 0~360 回绕
            if (!Paused)
            {
                spin += 0.45f;
                if (spin >= 360f) { spin -= 360f; lastSpin -= 360f; }
            }
        }

        public override void RemoveSprites()
        {
            ring.RemoveFromContainer();
            base.RemoveSprites();
        }

        public string description;
        public string Description { get => description; set => description = value; }
    }
}

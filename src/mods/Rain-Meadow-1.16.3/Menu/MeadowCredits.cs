using System.Text;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using UnityEngine;
namespace RainMeadow
{
    public class MeadowCredits : SmartMenu
    {
        /// <summary>官方名单：姓名 + 职责（职责走翻译）。</summary>
        private static readonly (string name, string role)[] People =
        {
            ("Henpemaz", "Lead Developer"),
            ("Wolfycatt(Ana)", "Lead Artist"),
            ("Intikus", "Lead Audio Designer"),
            ("Noircatto", "Programming, engine"),
            ("HelloThere", "Programming, sound"),
            ("A1iex", "UI Design"),
            ("FranklyGD", "Programming, engine"),
            ("MC41Games", "Programming, menus"),
            ("Silvyger", "Programming, arena"),
            ("Vigaro", "Programming, menus"),
            ("BitiLope", "Programming, story"),
            ("Pudgy Turtle", "Programming, story"),
            ("ddemile", "Programming, modsync"),
            ("UO", "Programming, story, arena"),
            ("Saddest", "Programming, UI, chat"),
            ("notchoc", "Programming, story"),
            ("phanie_", "Illustration"),
            ("Timbits", "Programming, UI, menus"),
            ("Zedreus", "Programming, UI, story"),
            ("Persondotexe", "Programming, modsync"),
            ("invalidunits", "Programming, UI, LAN"),
            ("forthfora", "Programming, modsync"),
            ("WillowWisp", "Programming, story"),
            ("@None", "Programming, gameplay"),
            ("DustyLemmy", "Arena, story, UI"),
            ("Elizabeth", "Programming, story, UI"),
            ("niacdoial", "LAN"),
            ("CaptainRedstone", "Meadow, story"),
            ("EdEnStonne", "Arena"),
        };

        /// <summary>英文原版说明（当语言文件里没有 MeadowPE.intro 时兜底，避免显示成 key）。</summary>
        private const string IntroEnglish =
            "Rain Meadow PE is a port of the PC \"Rain Meadow\" mod, made to bring online multiplayer to mobile players!<LINE>" +
            "It works exactly like the PC version, except the port requires you to sign in to a Steam account for remote online play.<LINE><LINE>" +
            "Rain Meadow PE is brought to you by:<LINE>" +
            "Rain Meadow PE credits:<LINE>" +
            "- Original port & production: mistake568<LINE>" +
            "- Later production, bug fixes, maintenance: Miaosu1097<LINE>" +
            "- Announcement art & illustrations: PP4wuzz, Miaosu1097<LINE>" +
            "- Brazilian Portuguese translation: huntersyrdem, PP4wuzz<LINE>" +
            "- Spanish translation: PP4wuzz<LINE>" +
            "- Chinese translation: mistake568, Miaosu1097<LINE><LINE>" +
            "If you run into bugs or errors while playing \"Rain Meadow PE\", please report them to us!<LINE>" +
            "Our email: mc109727981@163.com<LINE><LINE>";

        /// <summary>
        /// 名单正文：开场说明 + 官方介绍 + 名单（每行两位，节省纵向空间，避免底部被截断）。
        /// </summary>
        private static string BuildCredits()
        {
            var sb = new StringBuilder();

            // PE 移植版说明（text_<lang>/strings.txt 的 MeadowPE.intro）
            string intro = Utils.Translate("MeadowPE.intro");
            // 语言文件缺失时 Translate 会原样返回 key，这里兜底成英文，绝不显示 key
            if (string.IsNullOrEmpty(intro) || intro == "MeadowPE.intro")
                intro = Utils.Translate(IntroEnglish);
            sb.Append(intro).Append('\n');

            sb.Append(Utils.Translate(
                "Rain Meadow is a unique multiplayer engine for a unique game. Nothing else would fit. - Henpemaz")).Append('\n');
            sb.Append(Utils.Translate(
                "Meadow is a gamemode inspired by the game of same name from Might&Delight. It's a buggy, barely playable game, that one can fall in love with. Sounds familiar?")).Append('\n');
            sb.Append(Utils.Translate(
                "This mod and all its features were brought to you by really awesome people from the community.")).Append('\n');

            // 每个名字压缩成一行两人，中间用 4 个空格分隔
            for (int i = 0; i < People.Length; i += 2)
            {
                string line = People[i].name + " - " + Utils.Translate(People[i].role);
                if (i + 1 < People.Length)
                    line += "    " + People[i + 1].name + " - " + Utils.Translate(People[i + 1].role);
                sb.Append(line).Append('\n');
            }

            sb.Append(Utils.Translate("Thank you playtesters from the Rain Meadow discord as well."));
            return sb.ToString();
        }

        public override MenuScene.SceneID GetScene => ModManager.MMF ? manager.rainWorld.options.subBackground : MenuScene.SceneID.Landscape_SU;

        public MeadowCredits(ProcessManager manager) : base(manager, RainMeadow.Ext_ProcessID.MeadowCredits)
        {
            RainMeadow.DebugMe();
            this.scene.AddIllustration(new MenuIllustration(this, this.scene, "illustrations/rainmeadowtitle", Utils.GetMeadowTitleFileName(true), new Vector2(-2.99f, 265.01f), true, false));
            this.scene.AddIllustration(new MenuIllustration(this, this.scene, "illustrations/rainmeadowtitle", Utils.GetMeadowTitleFileName(false), new Vector2(-2.99f, 265.01f), true, false));
            this.scene.flatIllustrations[this.scene.flatIllustrations.Count - 1].sprite.shader = this.manager.rainWorld.Shaders["MenuText"];
            this.backTarget = RainMeadow.Ext_ProcessID.LobbySelectMenu;

            OpLabelLong text = new OpLabelLong(new Vector2(manager.rainWorld.screenSize.x / 2f - 300f, 40), new Vector2(600, 580), BuildCredits());
            new UIelementWrapper(tabWrapper, text);
        }
    }
}
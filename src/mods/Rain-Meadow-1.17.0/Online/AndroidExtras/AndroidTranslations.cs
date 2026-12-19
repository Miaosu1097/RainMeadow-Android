using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MonoMod.RuntimeDetour;
using RWCustom;

namespace RainMeadow
{
    /// <summary>
    /// 安卓版补充汉化。
    ///
    /// 雨甸 1.16.3 里不少界面字符串没有进游戏的 text_chi/strings.txt，
    /// 选中中文后依然显示英文（Steam 登录、房间筛选页签、竞技场页签等）。
    ///
    /// 做法：
    ///   1. hook InGameTranslator.Translate(string)：语言为中文、且原翻译未命中（返回原文）时，
    ///      用本表兜底；语言不是中文时完全走原逻辑，零影响。
    ///   2. 对外暴露 T(string)，供"不经过 Translate 的字符串"（键盘标题、悬浮提示、状态栏）使用。
    ///   3. 带变量的报错走 Rules 里的正则模板（例如 HTTP 状态码），避免出现"半英文"。
    ///
    /// 只做查表，不改任何状态，异常全部吞掉。
    /// </summary>
    internal static class AndroidTranslations
    {
        private static readonly Dictionary<string, string> Chinese =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // ── Steam 登录对话框：标题 / 按钮 / 占位符 ──
                { "Steam sign-in", "Steam 登录" },
                { "Steam QR sign-in", "Steam 扫码登录" },
                { "Close", "关闭" },
                { "Sign in", "登录" },
                { "Steam account name", "Steam 账号名" },
                { "Steam password", "Steam 密码" },
                { "Steam Guard code", "Steam 令牌验证码" },
                { "Password", "密码" },
                { "Enter account name", "输入账号名" },
                { "Enter password", "输入密码" },
                { "Enter Steam Guard code", "输入 Steam 令牌验证码" },
                { "Enter code", "输入验证码" },
                { "OKAY", "确定" },

                // ── Steam 登录状态 ──
                { "Enter your account name and password to sign in.", "请输入账号名和密码以登录。" },
                { "Restoring saved Steam sign-in…", "正在恢复已保存的 Steam 登录…" },
                { "Restoring saved Steam sign-in...", "正在恢复已保存的 Steam 登录…" },
                { "Looking up Steam connection servers…", "正在查询 Steam 连接服务器…" },
                { "Looking up Steam connection servers...", "正在查询 Steam 连接服务器…" },
                { "Connecting to Steam…", "正在连接 Steam…" },
                { "Connecting to Steam...", "正在连接 Steam…" },
                { "Waiting for Steam login…", "等待 Steam 登录…" },
                { "Waiting for Steam login...", "等待 Steam 登录…" },
                { "Signed in to Steam.", "已登录 Steam。" },
                { "Requesting Steam Guard QR code…", "正在请求 Steam 令牌二维码…" },
                { "Steam issued a sign-in QR challenge.", "Steam 已下发登录二维码。" },
                { "Requesting Steam key and submitting encrypted credentials…", "正在请求 Steam 密钥并提交加密凭据…" },
                { "Steam accepted the sign-in request. Checking Steam Guard…", "Steam 已接受登录请求，正在检查令牌…" },
                { "Scan this code with Steam Guard on another device.", "请用另一台设备上的 Steam 令牌扫描此二维码。" },
                { "Steam returned no TCP servers.", "Steam 没有返回可用的 TCP 服务器。" },
                { "Steam sign-in cancelled or timed out. Reopen the dialog to retry.", "Steam 登录已取消或超时，请重新打开对话框重试。" },
                { "Steam ended the active request. Re-enter your password to retry.", "Steam 已结束当前请求，请重新输入密码重试。" },
                { "Steam rejected the saved sign-in. Sign in again to continue.", "Steam 拒绝了已保存的登录，请重新登录后继续。" },
                { "Signed in to Steam. Could not save this sign-in.", "已登录 Steam，但无法保存本次登录。" },
                { "Get the current code from Steam Guard, then tap Enter code.", "请获取 Steam 令牌当前验证码，然后点击“输入验证码”。" },
                { "Code rejected. Get a fresh code from Steam Guard.", "验证码被拒绝，请获取新的 Steam 令牌验证码。" },
                { "Check your email for the Steam Guard code.", "请查看邮箱中的 Steam 令牌验证码。" },
                { "Code rejected. Check the Steam Guard email again.", "验证码被拒绝，请重新查看 Steam 令牌邮件。" },
                { "Approve the sign-in in Steam Mobile, then return here.", "请在 Steam 手机应用中确认登录，然后回到这里。" },
                { "Android keyboard unavailable. Enable Android Input Method and restart.", "安卓键盘不可用，请启用 Android 输入法后重启游戏。" },

                // ── 大厅面板按钮 / 悬浮提示 ──
                { "Sign in to Steam", "登录 Steam" },
                { "Sign in with Steam QR code", "用 Steam 二维码登录" },
                { "Sign out of Steam", "退出 Steam 登录" },
                { "Sign in and confirm with Steam Guard on this phone", "在本手机上用 Steam 令牌确认登录" },
                { "Sign in with Steam Guard on another device", "在另一台设备上用 Steam 令牌确认登录" },
                { "Disconnect from Steam and remove the saved sign-in from this device", "断开 Steam 连接，并删除本机保存的登录信息" },

                // ── 大厅主界面 / 页签 ──
                { "Arena", "竞技场" },
                { "Story", "剧情" },
                { "Players", "玩家" },
                { "No Lobby Selected", "未选择房间" },
                { "Selected Lobby", "已选房间" },
                { "Filters", "筛选" },
                { "Lobby Gamemode", "房间游戏模式" },
                { "Any", "任意" },
                { "Cheats", "作弊" },
                { "Cheats:", "作弊：" },
                { "JOIN", "加入" },
                { "Network", "网络" },
                { "Arena Playlist", "竞技场地图列表" },
                { "Match Settings", "对局设置" },
                { "Slugcat Abilities", "蛞蝓猫能力" },
                { "Team Settings", "队伍设置" },

                // ── 房间卡片（模式名/人数是内部字符串，走 T()）──
                { "Meadow", "牧原" },
                { "<PLAYER_COUNT>/<MAX_PLAYERS> Players", "<PLAYER_COUNT>/<MAX_PLAYERS> 玩家" },
                { "Private", "私密" },

                // ── 按钮悬浮说明（UpdateInfoText）──
                { "Create a new lobby", "创建新房间" },
                { "Join selected lobby", "加入所选房间" },
                { "Refresh lobbies list", "刷新房间列表" },
                { "Search lobbies by name", "按名称搜索房间" },
                { "Search Lobbies", "搜索房间" },
                { "Sort A to Z", "按 A→Z 排序" },
                { "Sort Z to A", "按 Z→A 排序" },
                { "Click to view <LOBBY>", "点击查看 <LOBBY>" },
                { "Click to join <LOBBY>", "点击加入 <LOBBY>" },

                // ── 筛选页说明 ──
                { "Public Lobbies Only", "仅公开房间" },
                { "Filter for only public lobbies", "只筛选公开房间" },
                { "Filter for a maximum lobby size", "按房间最大人数筛选" },
                { "Max Lobby Size", "房间人数上限" },
                { "Filter for a specific lobby gamemode", "按房间游戏模式筛选" },
                { "Lobby Mods", "房间模组" },
                { "Filter lobbies for specific mods", "按模组筛选房间" },
                { "Unfiltered", "不筛选" },
                { "Exact order", "顺序完全一致" },
                { "Any order", "任意顺序" },

                // ── 等待 / 公告 ──
                { "Joining lobby...", "正在加入房间…" },
                { "Fetching announcement...", "正在获取公告…" },
                { "Network error: failed to fetch the announcement.", "网络错误：公告获取失败。" },

                // ── 蛞蝓猫名字（房间详情里 "剧情 - 圣徒" 的后半段）──
                { "Monk", "僧侣" },
                { "Survivor", "求生者" },
                { "Hunter", "猎手" },
                { "Artificer", "工匠" },
                { "Gourmand", "美食家" },
                { "Rivulet", "溪流" },
                { "Spearmaster", "矛大师" },
                { "Saint", "圣徒" },
                { "Watcher", "观望者" },
                { "Nightcat", "夜猫" },
                { "Public", "公开" },

                // ── 房间详情里的模组分区标题 ──
                { "Mods to Install", "需要安装的模组" },
                { "Mods to Enable", "需要启用的模组" },
                { "Mods to Disable", "需要禁用的模组" },
                { "Missing DLCs", "缺失的 DLC" },

                // ── 公告等待窗 ──
                { "Loading announcement images...", "正在加载公告图片…" },

                // ── 创建房间：作弊开关说明 ──
                { "If enabled, players will be allowed to use most Dev Tools cheats. Use with caution.", "启用后玩家可以使用大部分开发者工具作弊，请谨慎使用。" },

                // ── 配置面板（Remix 选项）里仍显示英文的条目 ──
                { "General", "通用" },
                { "Chat", "聊天" },
                { "Dev options", "开发者选项" },
                { "Player Menu Scroll Speed for Spectate, Story menu, Arena results. Default: <SCROLLSPEED>", "旁观、剧情菜单、竞技场结算界面的玩家菜单翻滚速度。默认：<SCROLLSPEED>" },
                { "Use simpler slugcat indicator icons above usernames", "用户名上方使用更简洁的蛞蝓猫标识图标" },
                { "Nightsky Skin", "夜空皮肤" },
                { "Control which mods are permitted on clients by editing the files below.<LINE>Instructions included within. A non-empty whitelist replaces the banned list.", "通过编辑下面的文件来决定哪些模组允许在客户端使用。<LINE>文件内附说明。白名单非空时会取代禁用列表。" },
                { "Edit Whitelist", "编辑白名单" },
                { "Cosmetic", "外观装饰" },
                { "Cosmetic Skin", "装饰皮肤" },
                { "Cosmetic Color", "装饰颜色" },
                { "Lobby Joining Extra Info", "加入房间的额外信息" },
                { "Lobby Joining Timeout (seconds)", "加入房间超时时间（秒）" },
                { "Enable Meadow Cosmetics", "启用牧原装饰" },
                { "Toggle Show Score", "切换显示分数" },
                { "Countdown Safety Time (ticks)", "倒计时保险时间（刻）" },
                { "How long the countdown will wait for everyone to join. Default : 300 ticks (7.5s)", "倒计时等待所有人加入的时长。默认：300 刻（7.5 秒）" },
                { "Arena Score Auto-Scroll", "竞技场分数自动滚动" },
                { "Custom Chat Username Color", "自定义聊天用户名颜色" },
                { "Sound On New Message", "新消息提示音" },
                { "Death Notification", "死亡通知" },
                { "Join Notification", "加入通知" },
                { "Round Notification", "回合通知" },
                { "Session Notification", "会话通知" },
                { "Enable Chat Logging Toggle", "启用聊天日志开关" },
                { "Enable chat logging toggle (enabled by SHIFT + [CHAT KEY]) to display incoming errors in the chat.", "启用聊天日志开关（按住 SHIFT + 聊天键开启），用于在聊天框显示收到的错误信息。" },
                { "Text Downscroll", "文字向下滚动" },
                { "Clear On New Session", "新会话时清空" },
                { "None", "无" },
                { "solid", "纯色" },
                // ── 菜单/竞技场/公告等仍未汉化的条目（自动扫描补全）──
                { " - New Game", " - 新游戏" },
                { "to spectate", "观战" },
                { "(Attempt <NUM>)", "（第 <NUM> 次尝试）" },
                { "<NAME> network interface is ", "<NAME> 网络接口为 " },
                { "<TEAMNAME> WINS!", "<TEAMNAME> 获胜！" },
                { "<USERNAME> WINS!", "<USERNAME> 获胜！" },
                { "[MSC]: Points required to buy an electric spear", "[MSC]：购买电矛所需点数" },
                { "[Watcher]: Points required to buy a boomerang", "[观望者]：购买回旋镖所需点数" },
                { "Aggressive AI:", "攻击性 AI：" },
                { "Android keyboard unavailable.", "安卓键盘不可用。" },
                { "April Fool's!", "愚人节！" },
                { "asphyxiated.", "窒息而亡。" },
                { "BACK", "返回" },
                { "bee hives and scavenger bombs are disabled", "蜂巢与拾荒者炸弹已禁用" },
                { "Bee hives and scavenger bombs follow vanilla spawn behavior", "蜂巢与拾荒者炸弹遵循原版生成规则" },
                { "CANCEL", "取消" },
                { "Cannot join a lobby from this screen. Return to the main menu and try again.", "无法在此界面加入房间，请返回主菜单后重试。" },
                { "Cheats are disabled in this lobby.", "该房间已禁用作弊。" },
                { "Clear playlist", "清空播放列表" },
                { "Coins remaining:", "剩余金币：" },
                { "COINS:", "金币：" },
                { "Could not send chat message.", "无法发送聊天消息。" },
                { "Creature limit before waves pause", "波次暂停前的生物数量上限" },
                { "Creatures are vicious and aggressive", "生物残暴且具有攻击性" },
                { "CREDITS", "制作名单" },
                { "Current Campaign: ", "当前战役：" },
                { "Custom colors", "自定义颜色" },
                { "Days remaining", "剩余天数" },
                { "Directly connect to a local IP", "直接连接本地 IP" },
                { "Disabled Error Logging in chat.", "已关闭聊天错误日志。" },
                { "Drown Settings", "溺水模式设置" },
                { "Eating contest", "吃货比赛" },
                { "Enabled Error Logging in chat.", "已开启聊天错误日志。" },
                { "Event days remaining:", "活动剩余天数：" },
                { "Event Gags:", "节日彩蛋：" },
                { "EVERYONE DROWNED!", "所有人都淹死了！" },
                { "EVERYONE ESCAPED!", "所有人都逃出去了！" },
                { "Failed", "失败" },
                { "Failed import", "导入失败" },
                { "Failed to restart the game automatically.", "自动重启游戏失败。" },
                { "For Steam: Restart your game. If Rain Meadow doesn't update automatically, resubscribe to force an update.<LINE><LINE>For Other Platforms: Visit our GitHub releases page to download the latest release.<LINE><LINE>Updating won't affect your save data.", "Steam 版：请重启游戏。如果雨甸没有自动更新，请取消订阅再重新订阅以强制更新。<LINE><LINE>其它平台：请到我们的 GitHub Releases 页面下载最新版本。<LINE><LINE>更新不会影响你的存档。" },
                { "GAME OVER", "游戏结束" },
                { "hit the ground too hard thanks to", "因 … 摔得太重而死亡" },
                { "How many waves before creature cleanup", "清理生物前的波次数" },
                { "HOW TO UPDATE", "如何更新" },
                { "HUE", "色相" },
                { "IT'S A DRAW!", "平局！" },
                { "Kick player from lobby", "将玩家移出房间" },
                { "Kill & survive to buy your escape<LINE><LINE>Turn off Spear Hits for Co-Op", "击杀并生存以购买逃生机会<LINE><LINE>为合作模式关闭长矛伤害" },
                { "LIT", "亮度" },
                { "LOADING", "加载中" },
                { "LOADING...", "加载中…" },
                { "Missing DLC Mods that have to be enabled: ", "需要启用的缺失 DLC 模组：" },
                { "Mods that have to be disabled: ", "需要禁用的模组：" },
                { "Mods that have to be enabled: ", "需要启用的模组：" },
                { "Mods that have to be installed: ", "需要安装的模组：" },
                { "MSC", "MSC" },
                { "MSC + Watcher", "MSC + 观望者" },
                { "Mute player", "静音该玩家" },
                { "NEVER MIND", "算了" },
                { "No matching Steam rooms", "没有匹配的 Steam 房间" },
                { "No rain", "无降雨" },
                { "Normal den behavior", "正常的巢穴行为" },
                { "Normal Rain World AI", "原版雨世界 AI" },
                { "number", "数字" },
                { "OK", "确定" },
                { "ok", "确定" },
                { "Pinned:", "固定：" },
                { "PLAYER", "玩家" },
                { "Player vs player deathmatch", "玩家对玩家死斗" },
                { "Players will rotate through all slugcats", "玩家将轮流使用所有蛞蝓猫" },
                { "Players: <num_p>", "玩家：<num_p>" },
                { "Please restart it manually to finish applying the mod changes.", "请手动重启游戏，以完成模组更改的生效。" },
                { "Points required to buy a ... rock?", "购买……石头？所需点数" },
                { "Points required to buy a respawn", "购买重生所需点数" },
                { "Points required to buy a scav bomb", "购买拾荒者炸弹所需点数" },
                { "Points required to buy a spear", "购买长矛所需点数" },
                { "Points required to buy an explosive spear", "购买炸弹矛所需点数" },
                { "Points required to open dens", "开启巢穴所需点数" },
                { "Press any button to continue", "按任意键继续" },
                { "Rain Meadow Anniversary", "雨甸周年庆" },
                { "Rain Meadow version <NEW_VERSION> is now available.<LINE><LINE>Update to join the newest lobbies and get the latest features & fixes.", "雨甸新版本 <NEW_VERSION> 已发布。<LINE><LINE>更新后即可加入最新的房间，并获得最新功能与修复。" },
                { "Rain Timer:", "降雨计时：" },
                { "Remove level from playlist", "从播放列表移除关卡" },
                { "Requesting Steam lobbies...", "正在请求 Steam 房间…" },
                { "RESTART", "重新开始" },
                { "Restore Default", "恢复默认" },
                { "ROUND", "回合" },
                { "SAT", "饱和度" },
                { "SCORE", "分数" },
                { "SESSION ENDED!", "会话结束！" },
                { "Show each player's team total instead of their own score in the results", "结算界面显示每名玩家所属队伍的总分，而不是个人分数" },
                { "SOME PLAYERS ESCAPED!", "部分玩家逃出去了！" },
                { "Sort by fullest lobby", "按房间人数排序" },
                { "Special event", "特殊活动" },
                { "Special event:", "特殊活动：" },
                { "Starting match in", "比赛倒计时" },
                { "STORE", "商店" },
                { "Store keybind", "商店快捷键" },
                { "Survive,", "生存，" },
                { "Team Totals:", "队伍总分：" },
                { "This address is possibly not local to your current network.<LINE>If so, This is very unstable and will most likely NOT work<LINE>Are you SURE you know what you're doing?", "这个地址可能不在你当前所在的局域网内。<LINE>如果是这样，连接会非常不稳定，很可能无法工作。<LINE>你确定要继续吗？" },
                { "tried to swim in burning liquid to escape", "试图游过滚烫液体逃生时死亡" },
                { "Unmute player", "取消静音" },
                { "View Rain Meadow credits", "查看雨甸PE制作名单" },
                { "Wait for others to shelter or rescue you or press ", "等待其他玩家庇护或营救，或按 " },
                { "was drowned by a", "被 … 淹死" },
                { "was swallowed by the walls thanks to", "被 … 拖入墙中" },
                { "Wildlife:", "野生生物：" },
                { "YES", "是" },
                { "YOU ARE POOR", "你破产了" },
                { "You aren't allowed to play as this slugcat", "你不能使用这只蛞蝓猫" },
                { "You could have saved them.", "你本可以救下他们。" },
                { "You just won 1,000 Meadow coins!!", "你刚赢到 1,000 枚牧原金币！！" },

                // ── 竞技场设置框 / 排序与邀请提示 ──
                { "Vanilla Settings", "原版设置" },
                { "Scoring", "计分" },
                { "Dens", "避难所" },
                { "Empty Death Score", "空巢死亡分数" },
                { "Import & Export", "导入与导出" },
                { "Settings:", "设置：" },
                { "Copy", "复制" },
                { "Import", "导入" },
                { "Export", "导出" },
                { "Reset", "重置" },
                { "Monk Spawns With Fruit", "僧侣携带水果生成" },
                { "Artificer Stun Range Multiplier", "工匠眩晕范围倍率" },
                { "Artificer Parry Range Multiplier", "工匠格挡范围倍率" },
                { "Artificer Parry Leniency", "工匠格挡宽容度" },
                { "Sort by emptiest lobby", "按房间人数从少到多排序" },
                { "Change Team", "切换队伍" },
                { "The Steam invite feature is currently unstable, and may not work properly. Consider using a public lobby with a password instead.", "Steam 邀请功能目前不稳定，可能无法正常工作。建议改用带密码的公开房间。" },
                { "Gorbo Spawns Egg When Unable to Spear", "Gorbo 无法投矛时会生成蛋" },

                // ── PE：邀请提示 / 模式名 / 悬浮说明 ──
                { "Sorry, Steam direct invites are not available on mobile.", "抱歉，移动端无法进行 Steam 直接邀请服务" },
                { "Drown", "溺水" },
                { "Multiplier on how far Artificer can stun other players compared to vanilla range , Default: 0,5", "工匠眩晕其他玩家的距离相对原版范围的倍率。默认：0.5" },
                { "Load match settings from your clipboard", "从剪贴板载入比赛设置" },
                { "Copy match settings to your clipboard", "复制比赛设置到剪贴板" },

                // ── 配置面板 / 大厅 / 状态栏 ──
                { "Gameplay", "玩法" },
                { "PE settings", "PE 设置" },
                { "Playtesting Gift", "测试礼物" },
                { "Introroll", "开场动画" },
                { "Lobby Music", "大厅音乐" },
                { "Default", "默认" },
                { "Log Level", "日志等级" },
                { "Info", "信息" },
                { "Edit High-Impact Mods", "编辑高影响模组" },
                { "Edit Banned Mods", "编辑禁用模组" },
                { "Direct Connect", "直连" },
                { "Lobby Domain", "房间来源" },
                { "CREATE!", "创建！" },
                { "Online:", "在线：" },
                { "Lobbies:", "房间：" },
                { "Rain Meadow Version:", "雨甸版本：" },
                { "Refresh the lobby list", "刷新房间列表" },
                { "Chinese-style titles", "启用中文标题" },
                { "When enabled, the top titles of Rain Meadow UI screens are drawn in Chinese style.", "勾选后某些 UI 界面的顶部标题会显示为中文风格" },

                // ── 竞技场设置项（带冒号 / 说明）──
                { "Artificer Explosion Capacity:", "工匠爆炸次数：" },
                { "Artificer Parry Leniency:", "工匠格挡宽容度：" },
                { "Artificer Parry Range Multiplier:", "工匠格挡范围倍率：" },
                { "Artificer Stun Range Multiplier:", "工匠眩晕范围倍率：" },
                { "Copy the level playlist to your clipboard", "复制关卡播放列表到剪贴板" },
                { "Copy the match settings to your clipboard", "复制比赛设置到剪贴板" },
                { "Empty Death Score:", "空巢死亡分数：" },
                { "Gives Artificer more leniency frames in the concussive blast's parry", "增加工匠在爆炸冲击波格挡时的宽容帧数" },
                { "How far Artificer can parry from compared to vanilla range. Default: 0.3", "工匠格挡的距离相对原版范围的倍率。默认：0.3" },
                { "Load a level playlist from your clipboard", "从剪贴板载入关卡播放列表" },
                { "Monk Spawns With Fruit:", "僧侣携带水果生成：" },
                { "Monk starts each arena round holding a dangle fruit", "僧侣每回合开始时手持一个悬挂水果" },
                { "Multiplier on how far Artificer can stun other players compared to vanilla range. Default: 0.5", "工匠眩晕其他玩家的距离相对原版范围的倍率。默认：0.5" },
                { "Points lost from self-inflicted death", "因自伤死亡损失的点数" },

                // ── 悬浮说明逗号变体 / 日志等级 ──
                { "How far Artificer can parry from compared to vanilla range , Default: 0,3", "工匠格挡的距离相对原版范围的倍率。默认：0.3" },
                { "Death", "死亡" },
                { "System", "系统" },
                { "Warn", "警告" },
                { "Error", "错误" },
                { "Debug", "调试" },

                // ── 游玩时长 ──
                { "Playtime:", "游戏时长：" },

                // ── 邀请好友面板 ──
                { "Invite Friends", "邀请好友" },
                { "Fetching friends...", "正在获取好友…" },
                { "Online", "在线" },
                { "friends", "位好友" },
                { "Away", "离开" },
                { "Snooze", "闲暇" },
                { "Busy", "忙碌" },
                { "Rain World", "雨世界" },
                { "No friends online", "没有在线好友" },
                { "Invite", "邀请" },
                { "Invite sent", "已发送邀请" },
                { "Invite failed", "邀请失败" },
                { "Steam is not signed in.", "尚未登录 Steam。" },
                { "You are not in a room.", "你当前不在房间中。" },

                { "Refresh", "刷新" },

                // ── 邀请面板：游戏状态/已邀请/刷新配置 ──
                { "In Rain World", "在雨世界游戏中" },
                { "Not in game", "未在游戏中" },
                { "Invited", "已邀请" },
                { "Swipe the list to scroll", "上下滑动列表进行滑动" },
                { "Invite refresh timeout (seconds)", "邀请刷新等待秒数（秒）" },
                { "How long to wait for friend presence when refreshing the invite list (2-30 seconds, default 5).", "刷新好友列表时等待好友状态返回的秒数（2~30 秒，默认 5）。" },
                // ── 官方 1.17 / PE 大厅与设置新增文本 ──
                { "<USERNAME>'s Lobby", "<USERNAME> 的房间" },
                { "A restart may take place to sync game objects", "可能需要重启以同步游戏对象" },
                { "Apply these changes now?", "现在应用这些更改吗？" },
                { "Click to open <TABNAME> tab", "点击打开 <TABNAME> 标签页" },
                { "Enable automatic translation", "启用自动翻译" },
                { "Enable automatic translation for in-game chat.", "为游戏内聊天启用自动翻译。" },
                { "Expedition", "探险" },
                { "Friend messages", "好友消息" },
                { "Listen to the Rain Meadow soundtrack", "收听 Rain Meadow 原声音乐" },
                { "Listen to the official Rain Meadow album while waiting for your friends!", "等待好友时收听官方 Rain Meadow 专辑！" },
                { "Local", "本地" },
                { "MEADOW", "联机" },
                { "Mod Mismatch!", "模组不匹配！" },
                { "Off uses the original Steam protocol (TCP 27017). On uses WebSocket over port 443; try this if Steam cannot connect on your network.", "关闭时使用原版 Steam 协议（TCP 27017）。开启时使用 443 端口 WebSocket；如果当前网络无法连接 Steam 可尝试开启。" },
                { "Persist lobby filters", "持久保存房间筛选" },
                { "Refresh sign-in", "刷新登录状态" },
                { "Reorder your mods now?", "现在重新排序模组吗？" },
                { "Save lobby filter settings (public lobbies only, lobby gamemode, lobby mods) across restarts. Turning this off resets them to defaults and stops saving changes.", "跨重启保存房间筛选设置（仅公开房间、房间模式、房间模组）。关闭后会重置为默认并停止保存更改。" },
                { "Show all Steam invites received this session", "显示本次会话收到的所有 Steam 邀请" },
                { "Steam", "Steam" },
                { "Steam friend messages", "Steam 好友消息" },
                { "Steam login via WebSocket (443)", "通过 WebSocket（443）登录 Steam" },
                { "This may cause unstable play.", "这可能导致游玩不稳定。" },
                { "Try both Steam login protocols", "尝试两种 Steam 登录协议" },
                { "View received invites", "查看收到的邀请" },
                { "Warning: Differing Mod Load Orders!", "警告：模组加载顺序不同！" },
                { "When the preferred protocol fails, automatically try the other one (WebSocket 443 <-> original TCP 27017). The checkbox above decides which is tried first.", "首选协议失败时，自动尝试另一种协议（WebSocket 443 <-> 原版 TCP 27017）。上方复选框决定优先尝试哪一种。" },
                { "You need to sign in to Steam and own the game to use the full lobby browser.", "需要登录 Steam 并拥有游戏才能使用完整房间浏览器。" },
                { "henpemaz_rainmeadow-name", "Rain Meadow PE" },
                { "Moderation", "玩家管理" },
                { "Open link?", "打开链接？" },
                { "This will open the following page in your browser:", "将在浏览器中打开以下页面：" },
                { "Credits", "制作人员" },
                { "Playtesters", "测试人员" },
                { "Contributors", "贡献者" },
                { "Bypass vanilla mod disable check", "绕开禁用原版模组检测" },
                { "Join lobbies without the official mods (Remix, More Slugcats, Watcher, Expedition, Jolly Co-op) without disabling or restarting; they are masked only inside those lobbies.", "加入未启用原版模组（重制、更多蛞蝓猫、观望者、探险、惬意合作）的房间时不关闭、不重启，仅在该房间内临时屏蔽。" },
                { "Export log files", "导出日志文件" },
                { "Export all logs (mod log, crash log, device and network info) to Download/RainMeadowPE/log.zip and open the file manager", "将全部日志（模组日志、崩溃日志、设备与网络信息）导出到 Download/RainMeadowPE/log.zip并打开文件管理器" },
                { "Logs exported to:", "日志已导出到：" },
                { "Could not open the file manager. Open it manually.", "无法打开文件管理器，请手动打开。" },
                { "Log export failed:", "日志导出失败：" },
                { "PE Translate", "翻译" },
                { "Translation enabled", "翻译已开启" },
                { "Translation disabled", "翻译已关闭" },
                { "No translation API configured. Please configure it in the Mod menu's Translation tab!", "你没有配置翻译 API信息，请前往模组菜单的翻译选项卡中配置！" },
                { "Translate Button", "翻译按钮" },

            };

        /// <summary>带变量的报错：正则 → 中文模板（{0}/{1} 为捕获组）</summary>
        private static readonly (Regex pattern, string chinese)[] Rules =
        {
            (new Regex(@"^Steam server lookup failed \(HTTP (-?[0-9]+)\)\.?$", RegexOptions.CultureInvariant),
                "Steam 服务器查询失败（HTTP {0}）。"),
            (new Regex(@"^Steam server lookup failed \((.+)\)\.?$", RegexOptions.CultureInvariant),
                "Steam 服务器查询失败（{0}）。"),
            (new Regex(@"^Steam QR display failed \((.+)\)\.?$", RegexOptions.CultureInvariant),
                "Steam 二维码显示失败（{0}）。"),
            (new Regex(@"^Steam authentication returned (.+)\. Re-enter your password to retry\.?$", RegexOptions.CultureInvariant),
                "Steam 验证返回 {0}，请重新输入密码重试。"),
            (new Regex(@"^Steam sign-in failed during this step \((.+)\)\.[\s\S]*$", RegexOptions.CultureInvariant),
                "Steam 在此步骤登录失败（{0}）。"),
        };

        private delegate string TranslateOrig(InGameTranslator self, string text);
        private delegate string TranslateHook(TranslateOrig orig, InGameTranslator self, string text);

        /// <summary>
        /// 排查用：中文界面下仍未命中的英文串写进日志（每条只记一次）。
        /// 只记录"看起来像界面文字"的 ASCII 串，避免日志被噪音淹没。
        /// </summary>
        private static readonly HashSet<string> loggedMissing = new HashSet<string>(StringComparer.Ordinal);
        private static void LogMissingEnglish(string text)
        {
            try
            {
                if (text.Length < 3 || text.Length > 200) return;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c < 32 || c > 126) return;   // 含非 ASCII / 控制字符：不是纯英文界面串
                }
                if (!loggedMissing.Add(text) || loggedMissing.Count > 800) return;
                UnityEngine.Debug.Log("[PE][missing] " + text);
            }
            catch { }
        }

        private static Hook hook;
        private static bool installed;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                var mi = typeof(InGameTranslator).GetMethod("Translate", new[] { typeof(string) });
                if (mi == null)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] translations: Translate(string) not found");
                    return;
                }
                hook = new Hook(mi, new TranslateHook(TranslateDetour));
                UnityEngine.Debug.Log("[AndroidExtras] translations installed ("
                    + Chinese.Count + " entries, " + Rules.Length + " rules)");

                // 按钮/控件的悬浮说明走 UpdateInfoText，这里统一补译（不影响已有译文）
                On.Menu.Menu.UpdateInfoText += MenuUpdateInfoText;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] translations install failed: " + e);
            }
        }
/// <summary>菜单底部信息栏（按钮/控件的悬浮说明）统一补译。</summary>
        private static string MenuUpdateInfoText(On.Menu.Menu.orig_UpdateInfoText orig, Menu.Menu self)
        {
            string text = orig(self);
            try
            {
                return T(text);
            }
            catch
            {
                return text;
            }
        }

        private static string TranslateDetour(TranslateOrig orig, InGameTranslator self, string text)
        {
            try
            {
                string result = orig(self, text);
                // 只在"中文 + 原翻译未命中"时补充，绝不覆盖游戏已有的译文
                if (string.IsNullOrEmpty(text) || result != text || !IsChinese(self)) return result;
                string hit = Lookup(text);
                // 排查用：只有字典也没命中时才记录（这才是真正缺译），每条只记一次
                if (hit == null) LogMissingEnglish(text);
                return hit ?? result;
            }
            catch
            {
                return orig(self, text);
            }
        }

        /// <summary>直接取本表的中文；语言不是中文或没有条目时返回原字符串。</summary>
        internal static string T(string key)
        {
            try
            {
                if (string.IsNullOrEmpty(key)) return key;
                if (!IsChinese(Custom.rainWorld?.inGameTranslator)) return key;
                return Lookup(key) ?? key;
            }
            catch
            {
                return key;
            }
        }

        private static string Lookup(string text)
        {
            if (Chinese.TryGetValue(text, out string translated)) return translated;

            foreach (var rule in Rules)
            {
                Match match = rule.pattern.Match(text);
                if (!match.Success) continue;
                string result = rule.chinese;
                for (int i = match.Groups.Count - 1; i >= 1; i--)
                {
                    result = result.Replace("{" + (i - 1) + "}", match.Groups[i].Value.Trim());
                }
                return result;
            }

            return null;
        }

        /// <summary>当前游戏语言是否为简体中文。</summary>
        internal static bool IsChineseNow() => IsChinese(Custom.rainWorld?.inGameTranslator);

        private static bool IsChinese(InGameTranslator translator)
        {
            if (translator == null) return false;
            try
            {
                // 1.10 上 currentLanguage 是 LanguageID（引用类型，静态实例比较）
                return translator.currentLanguage == InGameTranslator.LanguageID.Chinese;
            }
            catch
            {
                return false;
            }
        }
    }
}
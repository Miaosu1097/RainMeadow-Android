<div align="center">
<img src="docs/media/cover.png" width="820" alt="Rain Meadow PE">

# Rain Meadow PE · Android
**把电脑端的「雨甸」联机模组搬到手机上 —— 和电脑玩家同房游戏。**

<a href="../../releases/latest"><img src="https://img.shields.io/badge/下载-Download%20ZIP-58C2D2?style=for-the-badge&logo=android&logoColor=white&labelColor=2b2633" alt="Download"></a>
<img src="https://img.shields.io/badge/雨甸版本-0.1.16.3-58C2D2?style=for-the-badge&labelColor=2b2633" alt="Rain Meadow 0.1.16.3">
<img src="https://img.shields.io/badge/PE版本-2.0.30-58C2D2?style=for-the-badge&labelColor=2b2633" alt="PE build">
<img src="https://img.shields.io/badge/需要-Steam%20账号-1b1722?style=for-the-badge&labelColor=2b2633" alt="Steam required">
<img src="https://img.shields.io/badge/许可-MIT-1b1722?style=for-the-badge&labelColor=2b2633" alt="MIT">

[**中文**](#-中文) · [English](#-english)
</div>

---

<table>
<tr>
<td bgcolor="#1b1722" width="86%">
<b>⚠️ 这不是独立游戏</b><br>
<sub>本仓库只包含「雨甸」的安卓移植模组，<b>不含任何游戏本体或素材</b>。</sub><br>
<sub>你需要：① 一份<b>正版雨世界（Steam PC 版）</b>；② 已安装 <a href="https://github.com/BelmanteGu/RainWorldAndroid">RainWorldAndroid</a> 移植版，且游戏数据已导入完成。</sub>
</td>
<td align="center"><img src="https://img.shields.io/badge/!-235F6B?style=for-the-badge&labelColor=1b1722" alt="important"></td>
</tr>
</table>

---

## 📸 预览

<table>
<tr>
<td align="center" width="50%"><img src="docs/media/preview1.jpg" alt="大厅"></td>
<td align="center" width="50%"><img src="docs/media/preview2.jpg" alt="房间列表"></td>
</tr>
<tr>
<td align="center"><b>雨甸PE大厅</b></td>
<td align="center"><b>登录界面</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview3.jpg" alt="竞技场"></td>
<td align="center"><img src="docs/media/preview4.jpg" alt="设置"></td>
</tr>
<tr>
<td align="center"><b>公告和自动更新</b></td>
<td align="center"><b>PE 制作名单</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview5.jpg" alt="聊天"></td>
<td align="center"><img src="docs/media/preview6.jpg" alt="公告"></td>
</tr>
<tr>
<td align="center"><b>PE 独有配置项</b></td>
<td align="center"><b>模组面板预览</b></td>
</tr>
</table>

---

## 🚀 从这里开始

<table>
<tr>
<td width="70%"><b>📥 下载安装包</b><br><sub>Releases 里最新的 <code>RainMeadow-android.zip</code>（附带 SHA256 校验文件）</sub></td>
<td align="center"><a href="../../releases/latest"><img src="https://img.shields.io/badge/前往%20Releases%20→-58C2D2?style=for-the-badge&labelColor=1b1722" alt="前往 Releases →"></a></td>
</tr>
</table>

<table>
<tr>
<td width="70%"><b>📖 图文教程</b><br><sub>从下载到进房，一步步写在本页下方「安装教程」</sub></td>
<td align="center"><a href="#-安装教程"><img src="https://img.shields.io/badge/查看教程%20→-3F9DAD?style=for-the-badge&labelColor=1b1722" alt="查看教程 →"></a></td>
</tr>
</table>

<table>
<tr>
<td width="70%"><b>🧩 前置移植版</b><br><sub>本模组必须在 <b>RainWorldAndroid</b> 上运行，去原作者仓库</sub></td>
<td align="center"><a href="https://github.com/BelmanteGu/RainWorldAndroid"><img src="https://img.shields.io/badge/RainWorldAndroid%20→-2F7B8B?style=for-the-badge&labelColor=1b1722" alt="RainWorldAndroid →"></a></td>
</tr>
</table>

<table>
<tr>
<td width="70%"><b>🐞 反馈问题</b><br><sub>崩溃、卡死、翻译错误都可以反馈，请尽量带上日志文件</sub></td>
<td align="center"><a href="mailto:mc109727981@163.com"><img src="https://img.shields.io/badge/发送邮件%20→-235F6B?style=for-the-badge&labelColor=1b1722" alt="发送邮件 →"></a></td>
</tr>
</table>

---

## ✨ 这是什么

「雨甸（Rain Meadow）」是雨世界的联机引擎。**本仓库把它移植到 Android**，让手机玩家可以：

| | |
|:---:|---|
| 🌐 **和电脑玩家同房** | 通过 Steam 账号登录，进入同一个大厅一起玩牧原、剧情、竞技场 |
| 🎮 **原生操作** | 沿用移植版的触屏手柄，聊天按钮、瞄准、投掷全部可用 |
| 🧩 **模组同步** | 房主启用的模组会自动同步给客户端，缺模组会明确提示 |
| 📢 **游戏内公告** | 菜单里可查看最新公告与更新，支持强制更新 |
| 🌏 **多语言** | 简体中文 / English / 日本語 / 한국어 / Русский / Español / Français / Português (BR) |
| ⚙️ **PE 专属设置** | 中文美术标题、屏幕聊天按钮的位置/大小/透明度/热键等 |

---

## 📋 环境要求

| | |
|---|---|
| **设备** | Android 7.0+ ARM64，建议 4GB 内存以上 |
| **游戏** | 正版雨世界（Steam PC 版）+ [RainWorldAndroid](https://github.com/BelmanteGu/RainWorldAndroid) 移植版 |
| **账号** | **Steam 账号**（联机必需，手机上直接登录） |
| **存储** | 模组约 **100MB**（含全部贴图/音频资源），另需预留更新缓存空间 |
| **网络** | 能访问 Steam 与 GitHub；网络受限时公告会走备用源 |

---

## 📖 安装教程

> 全程只需要在手机上操作，不用电脑（除非你要下载到电脑再传过去）。

### ① 下载

1. 打开本页顶部的 [**Releases**](../../releases/latest)。
2. 下载最新的 **`RainMeadow-android.zip`**（想校验完整性可一并下载 `.sha256`）。

### ② 解压到正确位置

解压到游戏自己的 `mods` 目录，最终结构必须是这样（**`modinfo.json` 与 `plugins` 必须直接位于 `RainMeadow-android` 里**）：

```
Android/data/io.github.belmantegu.rainworld/files/StreamingAssets/mods/
└── RainMeadow-android/
    ├── modinfo.json
    ├── RainMeadow.json
    ├── plugins/            ← 包含 Rain Meadow.dll / steam-probe 等
    ├── text/               ← 各语言文本
    └── illustrations/ ...
```

> ⚠️ **常见错误**：解压后变成 `mods/RainMeadow-android/RainMeadow-android/modinfo.json`（多套了一层），游戏会识别不到。

### ③ 在游戏里启用

1. 启动雨世界，进入主菜单 → **REMIX**（模组管理）。
2. 在模组列表找到 **「雨甸PE / Rain Meadow PE」**，勾选启用。
3. **重启游戏**（模组需要重启才会装载）。

### ④ 登录 Steam

1. 进入 **牧原（Meadow）** 菜单。
2. 首次会提示登录，支持两种方式：
   - **账号密码**：输入 Steam 账号名、密码，若开了令牌再输入 Steam Guard 验证码；
   - **二维码**：用另一台设备上的 Steam 手机令牌扫码确认。
3. 登录成功后右上角会显示你的 Steam 昵称/头像。

### ⑤ 开始联机

| 想做的事 | 怎么做 |
|---|---|
| 加入房间 | 大厅列表点卡片 → 右下角 **JOIN**（也可在右侧详情看模组要求） |
| 创建房间 | 点 **CREATE!** → 选模式（牧原/竞技场/剧情）、房间名、人数、密码、模组 |
| 局域网 | 顶部直连 / LAN 页签，输入房主 IP 即可（同一 Wi-Fi 下） |
| 邀请好友 | 房间内使用邀请功能，或把房间码发给对方 |

### ⑥ 更新

- 菜单 **公告** 按钮会拉取最新公告，有新版本时点「更新」自动下载安装；
- 也可以回到 Releases 手动下载新的 zip，覆盖 `RainMeadow-android` 目录（**保留 `BepInEx/config`，你的设置与游玩时长不会丢**）。

---

## ⚙️ 配置

进入 **REMIX → 雨甸PE**，除了原版雨甸的选项，还有一个 **「PE 设置」** 页签：

| 选项 | 说明 | 默认 |
|---|---|---|
| 启用中文标题 | 部分界面顶部标题切换为中文美术标题 | 关闭 |
| 聊天按钮位置 X / Y | 屏幕聊天按钮的左右/上下位置 | 居中 / 最下方 |
| 聊天按钮大小 | 0.2 – 2.5 倍 | 1.0 |
| 聊天按钮透明度 | 0 – 100 | 100 |
| 聊天按钮隐藏/显示键 | 隐藏或呼出聊天按钮的按键 | F8 |

---

## 📄 文档

| 文档 | 内容 |
|---|---|
| [docs/README.md](docs/README.md) | 文档导航与仓库地图 |
| [docs/update.md](docs/update.md) | 公告、version.json 字段、自更新机制 |

---

## ⚖️ 许可与致谢

- 雨世界 © Videocult；联机引擎 [Rain Meadow](https://github.com/henpemaz/Rain-Meadow) © henpemaz 及贡献者。
- 安卓移植底层由 **[RainWorldAndroid](https://github.com/BelmanteGu/RainWorldAndroid)（Projeto Belmante）** 提供，本仓库只做雨甸适配，**与二者均无隶属关系**。
- 本仓库的原创部分（安卓适配、`tools/`、`Android-IME`）采用 [MIT](LICENSE)。

**雨甸 PE 致敬名单**：主移植/制作 mistake568 · 后续制作与维护 Miaosu1097 · 公告绘制与美术 PP4wuzz、ZZZS · 巴西葡萄牙语 huntersyrdem、PP4wuzz · 西班牙语 PP4wuzz · 中文 mistake568、Miaosu1097

---

<div align="center">

# 🇬🇧 English

</div>

---

<div align="center">
<img src="docs/media/cover.png" width="640" alt="Rain Meadow PE">
</div>

## 🌐 What is this

**Rain Meadow PE** ports the PC multiplayer engine **Rain Meadow** to Android, so mobile players can join the same lobbies as PC players.

<table>
<tr>
<td bgcolor="#1b1722" width="86%">
<b>⚠️ Not a standalone game</b><br>
<sub>This repository contains <b>no game files and no assets</b>.</sub><br>
<sub>You need a <b>legit Steam copy of Rain World</b> and the <a href="https://github.com/BelmanteGu/RainWorldAndroid">RainWorldAndroid</a> port already installed with its data imported.</sub>
</td>
<td align="center"><img src="https://img.shields.io/badge/!-235F6B?style=for-the-badge&labelColor=1b1722" alt="important"></td>
</tr>
</table>

| | |
|:---:|---|
| 🌐 **Play with PC players** | Sign in with Steam and join the same lobbies: Meadow, Story and Arena |
| 🎮 **Native controls** | Uses the port's gamepad-style touch controls; chat, aim and throw all work |
| 🧩 **Mod sync** | Host's mods are synced to clients, with clear warnings when something is missing |
| 📢 **In-game announcements** | Menu button shows the latest news and updates (mandatory updates supported) |
| 🌏 **8 languages** | 简体中文 · English · 日本語 · 한국어 · Русский · Español · Français · Português (BR) |
| ⚙️ **PE settings tab** | Chinese-style titles, chat button position / size / opacity / hotkey |

---

## 📸 Screenshots

<table>
<tr>
<td align="center" width="50%"><img src="docs/media/preview1.jpg" alt="Rain Meadow PE lobby"></td>
<td align="center" width="50%"><img src="docs/media/preview2.jpg" alt="Sign-in screen"></td>
</tr>
<tr>
<td align="center"><b>Rain Meadow PE lobby</b></td>
<td align="center"><b>Steam sign-in screen</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview3.jpg" alt="Announcements and auto-update"></td>
<td align="center"><img src="docs/media/preview4.jpg" alt="PE credits page"></td>
</tr>
<tr>
<td align="center"><b>Announcements &amp; auto-update</b></td>
<td align="center"><b>PE credits page</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview5.jpg" alt="PE-exclusive settings"></td>
<td align="center"><img src="docs/media/preview6.jpg" alt="Mod options panel"></td>
</tr>
<tr>
<td align="center"><b>PE-exclusive settings</b></td>
<td align="center"><b>Mod options panel</b></td>
</tr>
</table>

---

## 📖 Installation

### ① Download

Open **[Releases](../../releases/latest)** and grab the latest **`RainMeadow-android.zip`**.

### ② Extract to the right place

```
Android/data/io.github.belmantegu.rainworld/files/StreamingAssets/mods/
└── RainMeadow-android/
    ├── modinfo.json
    ├── RainMeadow.json
    ├── plugins/            ← Rain Meadow.dll, steam-probe, ...
    ├── text/
    └── illustrations/ ...
```

> ⚠️ Make sure `modinfo.json` and `plugins` sit **directly** inside `RainMeadow-android`. A double nested folder is the most common mistake.

### ③ Enable in game

1. Launch Rain World → **REMIX** (mod manager).
2. Tick **“Rain Meadow PE”**.
3. **Restart the game**.

### ④ Sign in to Steam

1. Open the **Meadow** menu.
2. Choose **account + password** (plus Steam Guard code if enabled) or **QR code** (scan with Steam Guard on another device).
3. Your Steam name and avatar appear once signed in.

### ⑤ Play

| Goal | How |
|---|---|
| Join | Pick a lobby card → **JOIN** |
| Host | **CREATE!** → mode, name, size, password, mods |
| LAN | Direct connect / LAN tab with the host's IP |
| Invite | Use the in-lobby invite or share the lobby code |

> 🐞 Feedback: e-mail **mc109727981@163.com** with your log files if you hit a crash or a wrong translation.

### ⑥ Update

Use the **announcement** button to auto-update, or download a new zip and overwrite the `RainMeadow-android` folder. **Keep `BepInEx/config`** — your settings and playtime are stored there.

---

## ⚙️ Settings

**REMIX → Rain Meadow PE → “PE settings”**:

| Option | Description | Default |
|---|---|---|
| Chinese-style titles | Some UI headers use the Chinese art titles | Off |
| Chat button X / Y | Position of the on-screen chat button | Center / very bottom |
| Chat button size | 0.2 – 2.5× | 1.0 |
| Chat button opacity | 0 – 100 | 100 |
| Chat button toggle key | Key that hides/shows the button | F8 |

---

## ⚖️ License & credits

- Rain World © Videocult. Rain Meadow © henpemaz and contributors.
- The Android base port is **[RainWorldAndroid](https://github.com/BelmanteGu/RainWorldAndroid) (Projeto Belmante)**. This repo only adapts Rain Meadow to it and is **not affiliated** with either project.
- Original parts of this repo are [MIT](LICENSE).

**Rain Meadow PE credits**: original port & production mistake568 · later production, fixes and maintenance Miaosu1097 · announcement art PP4wuzz, ZZZS · Brazilian Portuguese huntersyrdem, PP4wuzz · Spanish PP4wuzz · Chinese mistake568, Miaosu1097

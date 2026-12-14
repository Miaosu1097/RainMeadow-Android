<img src="docs/media/cover.png" width="820" alt="Rain Meadow PE">

# Rain Meadow PE · Android
**Bringing the PC "Rain Meadow" multiplayer mod to mobile — play in the same lobby as PC players.**

<a href="../../releases/latest"><img src="https://img.shields.io/badge/Download-Download%20ZIP-58C2D2?style=for-the-badge&logo=android&logoColor=white&labelColor=2b2633" alt="Download"></a>
<img src="https://img.shields.io/badge/Rain%20Meadow-0.1.16.3-58C2D2?style=for-the-badge&labelColor=2b2633" alt="Rain Meadow 0.1.16.3">
<img src="https://img.shields.io/badge/PE%20build-2.0.27-58C2D2?style=for-the-badge&labelColor=2b2633" alt="PE build">
<img src="https://img.shields.io/badge/Requires-Steam%20account-1b1722?style=for-the-badge&labelColor=2b2633" alt="Steam required">
<img src="https://img.shields.io/badge/License-MIT-1b1722?style=for-the-badge&labelColor=2b2633" alt="MIT">

[**中文**](README.md#-中文) · [English](#-english)

---

<table>
<tr>
<td bgcolor="#1b1722" width="86%">
<b>⚠️ This is not a standalone game</b><br>
<sub>This repository only contains the Android port of the "Rain Meadow" mod and <b>does not include any game files or assets</b>.</sub><br>
<sub>You need: ① a <b>legit Steam copy of Rain World (PC)</b>; ② the <a href="https://github.com/BelmanteGu/RainWorldAndroid">RainWorldAndroid</a> port installed with game data already imported.</sub>
</td>
<td bgcolor="#235F6B" align="center"><b><font color="#DDF7FB" size="5">!</font></b></td>
</tr>
</table>

---

## 📸 Preview

<table>
<tr>
<td align="center" width="50%"><img src="docs/media/preview1.jpg" alt="Lobby"></td>
<td align="center" width="50%"><img src="docs/media/preview2.jpg" alt="Lobby list"></td>
</tr>
<tr>
<td align="center"><b>Rain Meadow PE lobby</b></td>
<td align="center"><b>Sign-in screen</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview3.jpg" alt="Arena"></td>
<td align="center"><img src="docs/media/preview4.jpg" alt="Settings"></td>
</tr>
<tr>
<td align="center"><b>Announcements &amp; auto-update</b></td>
<td align="center"><b>PE credits</b></td>
</tr>
<tr>
<td align="center"><img src="docs/media/preview5.jpg" alt="Chat"></td>
<td align="center"><img src="docs/media/preview6.jpg" alt="Announcements"></td>
</tr>
<tr>
<td align="center"><b>PE-exclusive settings</b></td>
<td align="center"><b>Mod options panel preview</b></td>
</tr>
</table>

---

## 🚀 Start here

<table>
<tr>
<td bgcolor="#1b1722" width="62%">
<b>📥 Download the package</b><br>
<sub>The latest <code>RainMeadow-android.zip</code> in Releases (with a SHA256 checksum file)</sub>
</td>
<td bgcolor="#58C2D2" align="center">
<a href="../../releases/latest"><b><font color="#08303A">Go to Releases →</font></b></a>
</td>
</tr>
</table>

<table>
<tr>
<td bgcolor="#1b1722" width="62%">
<b>📖 Step-by-step guide</b><br>
<sub>From download to joining a lobby — written below under "Installation"</sub>
</td>
<td bgcolor="#3F9DAD" align="center">
<a href="#-installation"><b><font color="#06323B">View guide →</font></b></a>
</td>
</tr>
</table>

<table>
<tr>
<td bgcolor="#1b1722" width="62%">
<b>🧩 Base port</b><br>
<sub>This mod must run on <b>RainWorldAndroid</b> — visit the original author's repo</sub>
</td>
<td bgcolor="#2F7B8B" align="center">
<a href="https://github.com/BelmanteGu/RainWorldAndroid"><b><font color="#062E36">RainWorldAndroid →</font></b></a>
</td>
</tr>
</table>

<table>
<tr>
<td bgcolor="#1b1722" width="62%">
<b>🐞 Report an issue</b><br>
<sub>Crashes, freezes and translation errors are all welcome — please attach log files if possible</sub>
</td>
<td bgcolor="#235F6B" align="center">
<a href="mailto:mc109727981@163.com"><b><font color="#EAFBFF">Send e-mail →</font></b></a><br>
<sub><font color="#CFF4FF">mc109727981@163.com</font></sub>
</td>
</tr>
</table>

---

## ✨ What is this

"Rain Meadow" is the multiplayer engine for Rain World. **This repository ports it to Android**, so mobile players can:

| | |
|:---:|---|
| 🌐 **Play with PC players** | Sign in with a Steam account and join the same lobbies to play Meadow, Story and Arena together |
| 🎮 **Native controls** | Uses the port's touch gamepad; the chat button, aiming and throwing all work |
| 🧩 **Mod sync** | Mods enabled by the host are synced to clients automatically, with clear warnings when a mod is missing |
| 📢 **In-game announcements** | View the latest news and updates from the menu, with forced updates supported |
| 🌏 **Multi-language** | 简体中文 / English / 日本語 / 한국어 / Русский / Español / Français / Português (BR) |
| ⚙️ **PE-only settings** | Chinese art titles, on-screen chat button position / size / opacity / hotkey, etc. |

---

## 📋 Requirements

| | |
|---|---|
| **Device** | Android 7.0+ ARM64, 4GB RAM or more recommended |
| **Game** | A legit copy of Rain World (Steam PC) + the [RainWorldAndroid](https://github.com/BelmanteGu/RainWorldAndroid) port |
| **Account** | A **Steam account** (required for multiplayer; sign in directly on your phone) |
| **Storage** | The mod is about 100MB, plus some space reserved for update cache |
| **Network** | Must be able to reach Steam and GitHub; announcements fall back to an alternate source when the network is restricted |

---

## 📖 Installation

> Everything can be done on your phone — no PC needed (unless you want to download on a PC and transfer it over).

### ① Download

1. Open the [**Releases**](../../releases/latest) link at the top of this page.
2. Download the latest **`RainMeadow-android.zip`** (grab the `.sha256` too if you want to verify integrity).

### ② Extract to the correct location

Extract into the game's own `mods` directory. The final structure must look exactly like this (**`modinfo.json` and `plugins` must sit directly inside `RainMeadow-android`**):

```text
Android/data/io.github.belmantegu.rainworld/files/StreamingAssets/mods/
└── RainMeadow-android/
    ├── modinfo.json
    ├── RainMeadow.json
    ├── plugins/            ← contains Rain Meadow.dll / steam-probe, etc.
    ├── text/               ← language texts
    └── illustrations/ ...
```

> ⚠️ **Common mistake**: extracting ends up as `mods/RainMeadow-android/RainMeadow-android/modinfo.json` (one extra nested folder), and the game won't detect it.

### ③ Enable in game

1. Launch Rain World and go to the main menu → **REMIX** (mod manager).
2. Find **"Rain Meadow PE"** in the mod list and tick to enable it.
3. **Restart the game** (the mod only loads after a restart).

### ④ Sign in to Steam

1. Open the **Meadow** menu.
2. On first use you'll be asked to sign in; two methods are supported:
   - **Account + password**: enter your Steam account name and password, then the Steam Guard code if 2FA is enabled;
   - **QR code**: scan with Steam Guard on another device to confirm.
3. Once signed in, your Steam nickname/avatar appears in the top-right corner.

### ⑤ Start playing

| Goal | How |
|---|---|
| Join a lobby | Click a card in the lobby list → **JOIN** at the bottom right (you can also check mod requirements in the details panel on the right) |
| Create a lobby | Click **CREATE!** → choose mode (Meadow / Arena / Story), lobby name, player count, password, mods |
| LAN | Use the Direct connect / LAN tab at the top and enter the host's IP (on the same Wi-Fi) |
| Invite friends | Use the in-lobby invite feature, or send the lobby code to the other player |

### ⑥ Update

- The **Announcements** button in the menu fetches the latest news; when a new version is available, click "Update" to download and install automatically;
- You can also go back to Releases and manually download the new zip, then overwrite the `RainMeadow-android` directory (**keep `BepInEx/config` — your settings and playtime won't be lost**).

---

## ⚙️ Configuration

Go to **REMIX → Rain Meadow PE**. Besides the original Rain Meadow options, there is a **"PE Settings"** tab:

| Option | Description | Default |
|---|---|---|
| Enable Chinese titles | Some UI headers switch to Chinese art titles | Off |
| Chat button X / Y | Left-right / up-down position of the on-screen chat button | Center / very bottom |
| Chat button size | 0.2 – 2.5× | 1.0 |
| Chat button opacity | 0 – 100 | 100 |
| Chat button hide/show key | Key that hides or shows the chat button | F8 |

---

## 📄 Documentation

| Document | Contents |
|---|---|
| [docs/README.md](docs/README.md) | Documentation index and repository map |
| [docs/update.md](docs/update.md) | Announcements, version.json fields, self-update mechanism |

---

## ⚖️ License & credits

- Rain World © Videocult; the multiplayer engine [Rain Meadow](https://github.com/henpemaz/Rain-Meadow) © henpemaz and contributors.
- The Android base port is provided by **[RainWorldAndroid](https://github.com/BelmanteGu/RainWorldAndroid) (Projeto Belmante)**. This repository only adapts Rain Meadow to it and is **not affiliated with either project**.
- Original parts of this repository (Android adaptation, `tools/`, `Android-IME`) are licensed under [MIT](LICENSE).

**Rain Meadow PE credits**: original port & production mistake568 · later production and maintenance Miaosu1097 · announcement art PP4wuzz, ZZZS · Brazilian Portuguese huntersyrdem, PP4wuzz · Spanish PP4wuzz · Chinese mistake568, Miaosu1097

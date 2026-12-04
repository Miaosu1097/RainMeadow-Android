# Android 1.10 测试构建

本分支以 Rain Meadow 1.16.3 为上游，使用 Android 1.10 游戏程序集编译。联机兼容目标是使用官方 Rain Meadow 1.16.3 的电脑玩家。两端模组的版本字符串均为 `0.1.16.3`。

## Android 1.10 离线测试构建

| 项 | 值 |
|---|---|
| 插件 DLL | Rain Meadow.dll |
| 大小 | 2,286,080 字节 |
| 插件 SHA-256 | `865c8e29ae0a4539dcbf0994fbaad15e9285757970dbe43851c6f3ffae231be6` |
| 启动日志指纹 | `self=2286080:865c8e29` |
| Managed.zip SHA-256 | `b63365c88182b3ad82d14276324b6bd72cdf64ec03f218e49b0ebe1d2fc9e449` |
| 归档内 Assembly-CSharp.dll SHA-256 | `55c5748a29e0e6c6880e09d91152d149e7257e67535300f9c83cc1b2ed661106` |
| 编译链 | Mono 4.8-api + Roslyn 5.0.0 + BepInEx 5 |

相同编译器、原始程序集和依赖下，在两个独立暂存目录运行下方测试构建，所得 DLL 和 PDB 分别逐字节一致。

排查闪退时，请从当次 `consoleLog.txt` 复制带 `self=` 的整行。同一行的 `localTime=` 记录手机启动模组的日期、时间、毫秒和 UTC 偏移，便于对照同次系统报告。

此前发布记录列出大小 2,280,960 字节、SHA-256 前缀 `86d881790ecc1e93` 的 DLL，并给出游戏程序集标记 `33ce2b44`。核实该记录仍需发布 DLL 原件，以及这个标记对应的文件、处理阶段和完整哈希。

## 关键修复

- 拼矛。Android 端保留本地碰撞判定，主动拼矛广播关闭。修复后的序列化器可按原字段顺序读写 `UnityEngine.Random.State` 的四个整数，共 16 字节。接收拼矛 RPC 时，武器已插住、尚未实例化或双方处于不同物理房间都会跳过回放。
- 拼矛复测时，将 Remix → Rain Meadow → General 的“日志级别”调为 Debug，点“应用”。在 `BepInEx/LogOutput.log` 搜索 `parry action=`。`local` 表示本地判定，`replay` 表示开始回放，`replayed` 表示回放完成，`skip` 后附跳过原因。`id1` 和 `id2` 是两支武器的联机实体 ID，`-` 表示该 ID 不可用。同一对矛可能多次碰撞，请结合录像中的先后顺序核对。复测后把日志级别调回 Info。
- 附着快照越界：ApplySticks 以对象身份跟踪连接，避免 MakeStick 改动列表后越界释放。
- 移动权限：OnlinePhysicalObject.MovementPermission 进入时记录原值、退出时逆序还原。
- 竞技场开局由房主放行。手机收到房主的放行消息或大厅等待状态更新后才结束等待。
- 输入法。内置 IME 在游戏关闭输入框、处理数字格式前写入键盘的最终文本，取消时恢复原文。编辑期间屏蔽发往当前框的逐字回调。数字框请求数字键盘，独立 AndroidIME 接管时让出文本框。
- 观战。点玩家行选择该玩家的角色。F7、面板箭头和空白处可轮换目标。拖动滚条或点静音时保留当前目标。调试日志记录点选的玩家或轮换后的目标。
- LAN。房主预留席位。满房时，Android 加入者收到满房提示，官方桌面 1.16.3 加入者走游戏自带的失败提示。房主和已入房玩家的名单保持原人数。等待加入时，如果传输连接先过期，客人仍可接受当前房主的握手重试。取消加入后，迟到的握手会被丢弃。
- Steam 和公告。Steam 客户端在房主传输断开时退出大厅。公告只在整份清单解析成功后采用该来源。安装多个文件时可回滚，旧版暂存的插件在下次启动时替换并备份原件。

## 构建

从仓库根目录运行。使用 Mono 4.8-api 引用程序集和项目所需的 .NET SDK，将第一行改为归档的实际路径。入口核验归档，生成 IL 和 LAN 编译输入，启用 Steam 编译选项，并在复制插件前执行离线回放。

```sh
export RAIN_MEADOW_GAME_ARCHIVE=/absolute/path/to/1.10/Managed.zip
unset RAIN_MEADOW_SOURCE RAIN_MEADOW_OVERLAY
python3 -IB tools/rain-meadow/check_source.py
sh tools/rain-meadow/ci.sh test 1.10
sha256sum 'release/Rain-Meadow/1.10/test/Rain Meadow.dll'
```

构建输出首行 `Staging in` 给出本次暂存目录。该目录的 `game-inputs.sha256` 记录原始程序集，`build/compiler.rsp` 列出实际编译输入。菜单按钮探针可在同一次构建后运行，将下面的暂存目录替换为实际值。

```sh
run=work/rain-meadow/candidate.XXXXXX
managed=$(dirname "$(awk 'NR==1 {print $2}' "$run/game-inputs.sha256")")
sh test/android-runtime/run-probe.sh --game-fixture test/android-runtime/MenuButtonDispatchProbe.cs \
    "$managed" 'release/Rain-Meadow/1.10/test/Rain Meadow.dll'
```

用同版本官方桌面发布包里的 `plugins/Rain Meadow.dll` 对照内置 RPC 顺序、签名和包类型编号。探针直接读取两个 DLL，可以在每次跟进上游后单独运行。

```sh
replay=work/rain-meadow/il-replay
sh tools/rain-meadow/csc.sh -langversion:latest -r:"$replay/Mono.Cecil.dll" \
    -out:"$replay/DesktopProtocolProbe.exe" test/android-runtime/DesktopProtocolProbe.cs
mono "$replay/DesktopProtocolProbe.exe" '/path/to/desktop/plugins/Rain Meadow.dll' \
    'release/Rain-Meadow/1.10/test/Rain Meadow.dll'
```

满房检查有两个入口。第一个核对 Android 房主保留的席位和发出的回复。第二个把拒绝结果交给官方桌面 DLL，检查桌面加入请求是否结束，以及游戏发出的失败原因。

```sh
python3 -IB test/android-runtime/run-ui-probe.py test/android-runtime/LanCapacityProbe.cs
pc='/path/to/Rain World'
pc_mod='/path/to/desktop/plugins/Rain Meadow.dll'
MONO_PATH="$pc/BepInEx/core:$pc/BepInEx/plugins" sh test/android-runtime/run-probe.sh \
    test/android-runtime/LanCapacityProbe.cs "$pc/RainWorld_Data/Managed" "$pc_mod"
```

## 已知限制

- 本地对照了官方桌面 1.16.3 发布 DLL 和 Android 测试 DLL。两端的 106 个内置 RPC 编号与方法签名一致，拼矛为第 72 项。官方桌面 DLL 的随机状态序列化仍有重复取址问题，Android 修复只作用于本端。手机与电脑仍须交换房主角色，实测建房、加入、拼矛及旁观。此前报告的闪退缺少同次系统退出栈。
- 暂停的三个按钮和雨眠的两个按钮已通过离线分派检查。真实点击失效仍待定位。在 Remix 打开 Rain Meadow 的 General 页，将左下角的“日志级别”设为 Debug，点“应用”即开始记录。复现后，从 `BepInEx/LogOutput.log` 取出该时段带 `RMMenuInput` 的行，可看到 Unity 收到的按键或触点、菜单命中的按钮和点击消息。注明鼠标连接方式或映射工具，并用手指点同一按钮作对照。复测后调回默认的 Info，再点“应用”即可关闭。观战点名仍需在多个可区分的玩家之间实测。
- 本次对照的 34 个同签名游戏方法中，Android 1.10 与桌面 1.11.8 有 24 个方法的 IL 不同，包括 `Weapon.HitAnotherThrownWeapon`。构建 Android 插件时使用对应版本的 Android 游戏程序集。

# Android 构建说明（本次交付）

本分支是 Rain Meadow Android 0.1.16.3 的全量合并源码：以上游雨甸 1.16.3 为底，叠加 Android 移植修复（输入法、观战触点、拼矛、附着同步、移动权限、LAN、Steam、公告）。

## Android 1.10 离线测试构建

| 项 | 值 |
|---|---|
| 插件 DLL | Rain Meadow.dll |
| 大小 | 2,284,544 字节 |
| 插件 SHA-256 | `39c437d66eb9d79f017993c9466b30fe40c350daec2db41741eb489afe725d28` |
| Managed.zip SHA-256 | `b63365c88182b3ad82d14276324b6bd72cdf64ec03f218e49b0ebe1d2fc9e449` |
| 归档内 Assembly-CSharp.dll SHA-256 | `55c5748a29e0e6c6880e09d91152d149e7257e67535300f9c83cc1b2ed661106` |
| 编译链 | Mono 4.8-api + Roslyn 5.0.0 + BepInEx 5 |

相同编译器、原始程序集和依赖下，在两个独立暂存目录运行下方测试构建，所得 DLL 和 PDB 分别逐字节一致。

此前发布记录列出大小 2,280,960 字节、SHA-256 前缀 `86d881790ecc1e93` 的 DLL，并给出游戏程序集标记 `33ce2b44`。核实该记录仍需发布 DLL 原件，以及这个标记对应的文件、处理阶段和完整哈希。

## 关键修复

- 拼矛同步。修复 `Serializer.MakeSerializationMethod` 对按引用传入的值类型重复取地址的问题。`Weapon_HitAnotherThrownWeapon` 使用的 `UnityEngine.Random.State` 已通过四个整数字段、16 字节往返和 RPC 参数委托检查。武器已插住、尚未实例化或双方处于不同物理房间时，跳过迟到的回放。
- 附着快照越界：ApplySticks 以对象身份跟踪连接，避免 MakeStick 改动列表后越界释放。
- 移动权限：OnlinePhysicalObject.MovementPermission 进入时记录原值、退出时逆序还原。
- 输入法。内置 IME 接管文本框后，`UpdateTextBox` 从原生键盘读取整串文本并写入当前框，`AcceptCharacter` 屏蔽同一框的逐字回调。其他框沿用原回调。取消编辑时恢复原文，数字框请求数字键盘，独立 AndroidIME 接管时让出文本框。
- 观战：SpectatorTouchInput 采样真实触点，并在 Menu.Update 三个注入点喂给菜单指针；F7、面板 ◀ ▶、空白处点击均可轮换，滚条与可选项不劫持。
- LAN / Steam / 公告：可靠序号、心跳、超时、席位预留、发现包、断线清理、Steam 传输重入、可恢复增量更新。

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

## 已知限制

- 玩家该次拼矛闪退缺少同次系统退出栈。修复的设备联机效果仍待双方按实际 DLL 和房主／加入方角色复测。
- 暂停和雨眠按钮已用预设的选中、按下、保持和抬起状态检查消息分派。真实触摸、外接鼠标的原始事件、命中和最终场景切换仍待设备验证。观战点名还需在多个可区分目标下验证。
- 安卓 1.10 与桌面 1.11.8 有 24 个同签名方法 IL 不同（含 Weapon.HitAnotherThrownWeapon），必须以安卓程序集重新编译。

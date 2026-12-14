# Android 构建记录

本文件记录当前 `main` 上源码对应的 Android 构建产物，便于核对"用户装的是不是这一版"。

## 当前发布版本

| 项 | 值 |
|---|---|
| 产物 | `dist/RainMeadow-android-0.1.16.3-arena-v1.4.0.dll` |
| 大小 | 2,286,080 B |
| SHA256 | `6be436eb680f6526ddac7b0beaab19296a3b164122cc1e7d1c3d6ddd16194c54` |
| 公告版本 | `version.json` → `notice.version = 18` |
| 游戏程序集 | Android 1.10 `Assembly-CSharp.dll`（SHA256 前缀 `33ce2b44`） |
| 编译环境 | .NET 9 + Roslyn 5.0.0 `csc.dll`，`DOTNET_GCHeapHardLimit=0x18000000 DOTNET_gcServer=0` |

## 本版包含的修复

1. **拼矛崩溃**：`Online/Serialization/Serializer.ICustomSerializable.cs`
   `MakeSerializationMethod` 对 `ref struct` 参数重复取地址（`Ldarga` → `Ldarg`），
   导致 `Weapon_HitAnotherThrownWeapon` 的 `UnityEngine.Random.State` 参数在 RPC 编解码时写飞。
   这是所有拼矛崩溃的真正根因，参数解码阶段就崩，早于任何函数体内的守卫。
2. **输入法重复输入**：`AndroidImeFix.cs` 以 `KeyboardAccept` 作为唯一写入点。
3. **鼠标点不到按钮**：`AndroidMouseFix.cs`（初步诊断版）。
4. **观战**：`SpectatorTouchInput.cs` + `MenuHooks.cs` 触点注入，F7 / 方向按钮保留。
5. **竞技场倒计时不显示**：
   - `Arena/ArenaTimer.cs`：成员端 `setupTime` 尚未同步时读到 0 会误判"倒数结束"
     并 `ClearSprites()` 把标签摘出容器（之后整局空白）。改为对非房主给 3 秒宽限；
     标签被摘时在"未判定结束"前提下补挂；`setupTime` 恢复正数时撤销结束标记。
   - `GameModes/ArenaCompetitiveGameMode.cs`：房主端倒数不再硬依赖 `arenaPrepTimer != null`。
   - `Arena/ArenaHooks.cs`：准备阶段若 HUD 缺少 `ArenaPrepTimer`，补挂一次（最多 3 次，离场重置）。

## 已知限制

- 构建需要与设备同版本的 `libs/game/Managed/Assembly-CSharp.dll`，他人机器上的 DLL 不能直接替换。
- `test/android-runtime/` 下的 `*Probe.cs`、`check_source.py` 是离线测试工具，不参与 DLL 编译。
- 输入法（密码框 / 人数框 / 聊天）、观战触点、LAN/Steam 修复均已并入，但真机全量回归尚未覆盖所有场景。

## 自更新机制

- 更新入口：`version.json` → `notice.targets[]`（`path` + `url` + `sha256`），
  下载到 `<ModRoot>/.rainmeadow-delta/`，通过 `journal.json` + `approved` + `old-i` 备份做原子提交，
  启动时 `Recover` 校验失败则回滚。
- 兼容通道：`plugins/*.new` 仍可用（白名单：目标已存在、非空、不在隐藏目录内）。
- 失败原因分五类：网络 / 校验 / 本地改动 / 写入 / 未知。

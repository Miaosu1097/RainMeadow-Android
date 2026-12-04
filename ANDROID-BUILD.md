# Android 构建说明（本次交付）

本分支是 Rain Meadow Android 0.1.16.3 的全量合并源码：以上游雨甸 1.16.3 为底，叠加 Android 移植修复（输入法、观战触点、拼矛、附着同步、移动权限、LAN、Steam、公告）。

## 本次构建

| 项 | 值 |
|---|---|
| 插件 DLL | Rain Meadow.dll |
| 大小 | 2,284,544 字节 |
| SHA-256 | 9aa1792557afa431... |
| 游戏程序集 | 安卓移植版 Managed（Assembly-CSharp = 33ce2b44...） |
| 编译链 | Mono 4.8-api + Roslyn 5.0.0 + BepInEx 5 |

## 关键修复

- 拼矛闪退：Serializer.MakeSerializationMethod 对 ref struct 参数重复取地址，导致 Weapon_HitAnotherThrownWeapon 的 UnityEngine.Random.State 参数编解码错位；另加迟到 RPC 守卫（已插住 / 未实例化 / 跨物理房间跳过回放）。
- 附着快照越界：ApplySticks 以对象身份跟踪连接，避免 MakeStick 改动列表后越界释放。
- 移动权限：OnlinePhysicalObject.MovementPermission 进入时记录原值、退出时逆序还原。
- 输入法：以 KeyboardAccept 为唯一写入点，编辑前保存原文、取消时恢复，数字框切数字键盘，检测到独立 AndroidIME 时让出输入框所有权。
- 观战：SpectatorTouchInput 采样真实触点，并在 Menu.Update 三个注入点喂给菜单指针；F7、面板 ◀ ▶、空白处点击均可轮换，滚条与可选项不劫持。
- LAN / Steam / 公告：可靠序号、心跳、超时、席位预留、发现包、断线清理、Steam 传输重入、可恢复增量更新。

## 构建

    export DOTNET_GCHeapHardLimit=0x18000000 DOTNET_gcServer=0
    sh tools/rain-meadow/build.sh

## 已知限制

- 手机端未取到系统崩溃栈，拼矛闪退的直接死因仍靠行为验证。
- 安卓 1.10 与桌面 1.11.8 有 24 个同签名方法 IL 不同（含 Weapon.HitAnotherThrownWeapon），必须以安卓程序集重新编译。

## test/android-runtime/ 是什么（不会进 DLL）

仓库里的 `test/android-runtime/` 是**离线验证工具**，不参与插件编译，也不会出现在 `Rain Meadow.dll` 里。因此对着 DLL 反查提交覆盖度时，这类提交会显示"缺失"或"需查源码"，属于预期。

| 路径 | 作用 |
|---|---|
| `*Probe.cs`（ImeProbe、SpectatorProbe、SpectatorTouchProbe、StickProbe、ParryProbe、MovementProbe、LobbyLimitProbe、ChatTouchProbe、LanCapacityProbe、LanJoinTimeoutProbe、SpectatorLifecycleProbe、ManifestUpdateProbe） | 抽取生产方法或加载插件 DLL，用受控输入复跑单项行为 |
| `run-probe.sh` / `run-ui-probe.py` / `run-manifest.sh` | 运行上述探针的驱动脚本 |
| `lan/`、`steam/`、`announcement/` | 本机回环、Steam 离线模拟、公告纹理释放的验证工程 |

对应上游提交：`51a9fc7`（StickProbe 回归）、`c0457f3`（ChatTouchProbe 回归）与 `2789e69`（`tools/rain-meadow/check_source.py` 构建检查）——这三笔只新增检查，不含运行时代码。

另见 `docs/UPDATE-MECHANISM.md`（自更新目录、提交与回滚流程）。

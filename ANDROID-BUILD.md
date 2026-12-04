# Android 构建说明（本次交付）

本分支是 Rain Meadow Android 0.1.16.3 的全量合并源码：以上游雨甸 1.16.3 为底，叠加 Android 移植修复（输入法、观战触点、拼矛、附着同步、移动权限、LAN、Steam、公告）。

## 本次构建

| 项 | 值 |
|---|---|
| 插件 DLL | Rain Meadow.dll |
| 大小 | 2,280,960 字节 |
| SHA-256 | 86d881790ecc1e93... |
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

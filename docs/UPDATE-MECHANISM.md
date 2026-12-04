# 安卓自更新机制说明

本文描述本仓库 Android 版的自更新：文件放在哪、何时替换、失败如何回滚、以及如何扩展到"多文件/多位置"。

## 1. 目录布局

```
RainMeadow-android/                  <- ModRoot（plugins 的父目录）
  plugins/Rain Meadow.dll            <- 关注册插件本体
  plugins/Rain Meadow.dll.new        <- 兼容通道：下次启动覆盖同名文件
  .rainmeadow-delta/                 <- 下载与提交工作区（隐藏）
    rainmeadow-updater               <- 占用标记（同一时间只允许一个更新）
    download-0, download-1 ...       <- 原始下载内容
    new-0, old-0 ...                 <- 提交用新文件 / 回滚用旧文件备份
    journal.json                     <- 提交日志（每个文件的 before/after 哈希）
    approved                         <- "允许提交"标记，决定崩溃后回滚还是保留
```

状态文件写在 BepInEx 配置目录：`RainMeadow.android.state.txt`（测试版为 `RainMeadow.android.test.state.txt`），记录已忽略的公告与已安装标号。

## 2. 两条更新路径

### A. 增量包（公告带 Release 元数据）

1. 公告"更新"按钮 -> 读取 Release 索引 -> 得到变更清单
2. 下载到 `.rainmeadow-delta/download-*`
3. `DeltaPackage.Prepare`：逐个复制成 `new-i` 并校验哈希；变更前把旧文件复制成 `old-i` 并校验
4. 写 `journal.json`
5. 弹"安卓更新已就绪"对话框 -> 玩家点安装 -> `Apply`：写 `approved` -> 逐个 `File.Replace` -> 校验最终哈希等于目标 -> 删除 `approved` -> 清理工作区 -> `Application.Quit()`

### B. 文件清单（公告直接给 targets，无 Release 元数据）

1. 下载到 `.rainmeadow-delta/download-N`
2. `ManifestFileUpdate.Install`：用**当前实际哈希**作 base、下载内容哈希作 target，构造等价清单
3. 后续与 A 相同（Prepare / Apply / journal）
4. 安装完成弹"更新已安装，请退出并重新打开游戏"，确认后退出

两条路径都会**立即替换文件**，因此玩家必须重启才能加载新 DLL。

## 3. 回滚

启动时 `ApplyPendingUpdate`：

1. 先处理兼容通道的 `*.new`
2. 再 `DeltaPackage.Recover`：若 `approved` 存在且当前文件不等于 target，则用 `old-i` 还原

这就是"断电/中途崩溃也能自愈"的依据：判据是哈希，不是提交标记的半完成状态。

## 4. `.new` 兼容通道（白名单）

启动时只处理满足全部条件的 `*.new`：

- 不在 `.rainmeadow-delta` 之内
- 目标同名文件**已存在**（不允许凭空创建新文件）
- 文件非空

满足则 `File.Replace(new, target, target + ".bak")`，旧文件留成 `.bak`。
不满足只记一条 `skip staged file ...` 警告，不动文件。

## 5. 权限

`.rainmeadow-delta` 与 `plugins/` 位于同一挂载点、同一权限域，能写其一即可写其二。
实测（Android 13 / sdcardfs）：对**已加载**的 DLL 执行 `File.Replace` 成功，并生成 `.bak`。

## 6. 扩展到多文件、多位置

清单的 `targets[].path` 是相对 ModRoot 的路径，`Resolve()` 会逐段拒绝 `..`、绝对路径与符号链接；数量不设上限；`before`/`after` 的键差异即"新增/删除"。因此可直接支持：

- `plugins/xxx.dll`
- `assetbundles/yyy`
- `levels/zzz`
- `modinfo.json`

约束：所有路径必须位于 ModRoot 之内；提交按 journal 全量校验，任一文件哈希不符即整体回滚。

## 7. 失败提示分类

`ClassifyFailure` 把异常映射为五类文案：网络、校验失败、本地已改动（需完整包）、写入失败（空间/权限）、未知。原始异常仍写进 `LogOutput.log`，括号内带类别，便于排查。

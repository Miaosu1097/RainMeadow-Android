# 游戏内公告与更新

带正式标签构建的安卓客户端从已公开的 GitHub Release 检查更新。Release 标题和正文作为游戏内更新说明，玩家可以关闭弹窗，也可以下载并安装。完整安装包始终随正式 Release 提供。

## 版本号

标签格式为 `v<Meadow 版本>-android.<安卓构建号>`。例如，仓库已有标签 `v0.1.16.3-android.5`，其中安卓构建号为 `5`。CI 从实际发布标签将构建号和游戏快照写进 DLL 的程序集元数据。每个游戏快照的安卓构建号递增，客户端按整数比较。`MeadowVersionStr` 仍用于 PC 联机匹配。

未传入正式标签的调试构建继续读取旧公告。切换版发布后，可以在旧客户端读取的 `version.json` 公告里提供正式 Release 链接。旧玩家安装一次包含新更新器的完整包，就能使用跨版本更新。

## Release 附件

- `RainMeadow-android.zip` 是最新版完整包。`RainMeadow-android.zip.sha256` 是完整包的校验文件。
- `RainMeadow-android-update-<游戏快照>.json` 记录目标标签、文件哈希、完整包大小和上一版的差分信息。
- `RainMeadow-android-delta.zip` 只包含相对于上一份同游戏快照公开完整包的新增和修改文件。删除记录由相邻两版的文件清单得出。找不到基线或文件结构变化时，CI 发布完整包和更新清单。

CI 按发布标签和快照清单选择基线。Release 的标题和正文可以直接编辑。公开草稿后，客户端会识别这次发布。

## 跨版本更新

客户端找到同一游戏快照的最新构建后，沿各版清单的上一版链接找到当前安装版本。它按构建顺序合并新增、修改和删除，用最新完整文件清单校验结果。只有最终要用的文件来源对应的差分 ZIP 才会下载。比如上一版更新了图片，最新版只更新了 DLL，跨版本时会取到两者。最新版也更新了图片时，会只用最新版的图片。

安装器先校验本地基线、下载到的 ZIP 和准备替换的文件。玩家确认后，所有变更一次应用，最后替换主 DLL 并退出游戏。安装中途退出后，下次启动会核对结果或回滚。差分历史缺失、当前安装被修改、校验失败或需要下载的差分合计不比完整包小时，客户端会提供最新 Release 的完整包入口。

## 本地检查

用两个已知标签和对应的完整安装包生成差分。例如可以用正式发布的两个连续构建检查输出。

```sh
python3 -IB tools/rain-meadow/delta.py create "$base_zip" "$target_zip" \
  work/delta 1.10 "$base_tag" "$target_tag"
python3 -IB tools/rain-meadow/delta.py verify "$base_zip" \
  work/delta/RainMeadow-android-delta.zip work/delta/RainMeadow-android-update-1.10.json "$target_zip"
```

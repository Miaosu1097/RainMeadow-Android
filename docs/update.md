# 游戏内公告与更新

Android 客户端在菜单中读取 main 分支的 `version.json`。文件可以用 `"notice": null` 暂停公告。更新入口由当期公告指定，玩家点击更新后才访问该 Release。

| 字段 | 用途 |
|:--|:--|
| `version` | 公告编号。改公告时换一个编号，玩家关闭公告后记录已读。 |
| `updated` | 可选，公告旁显示的日期或时间。 |
| `title` / `title_en` | 中文和英文标题。 |
| `message` / `message_en` | 中文和英文正文。 |
| `buttons` | 可选链接按钮，每项有 `text`、可选的 `text_en` 和 `url`。 |
| `image` / `images` | 可选图片或帧序列。帧率由 `fps` 设置，默认 8。 |
| `update.tag` | 可选，公告指定的已公开正式 Release 标签。 |
| `update.game_revision` | 有 `update` 时填写游戏快照，例如 `1.10`。 |

## 发布公告

仓库内公告图可以继续使用 `assets/notice-v<公告编号>.png`。如果更新目标仍通过 `notice.targets` 直接引用仓库文件，调整文件位置时须同步维护下载地址，不要为了通过 [CI 源码检查](ci.md#github-actions) 单独搬动文件。

1. 从 `main` 的正式构建发布 Release。确认完整包、校验文件和更新清单都能公开下载。
2. 编辑 `version.json`，为公告设置新编号。需要游戏内更新按钮时，在 `notice` 中加入 `update`。例如：

```json
{
  "notice": {
    "version": "15",
    "title": "雨甸安卓版更新",
    "title_en": "Rain Meadow Android update",
    "message": "查看新版更新。",
    "message_en": "View the latest update.",
    "update": {
      "tag": "v0.1.16.3-android.8",
      "game_revision": "1.10"
    }
  }
}
```

客户端按 DLL 中的安卓构建号比较版本，游戏快照必须一致。私密测试 DLL 不含正式构建元数据，普通公告的已读状态单独保存。

## Release 附件

- `RainMeadow-android.zip` 是完整包，`RainMeadow-android.zip.sha256` 是校验文件。
- `RainMeadow-android-update-<游戏快照>.json` 记录包的文件哈希和上一版的信息。
- `RainMeadow-android-delta.zip` 包含相对上一份同游戏快照正式包的新增和修改文件。首个正式基线仅发布完整包和清单。

客户端从公告指定的目标沿 Release 清单找到已安装版本，再按顺序计算新增、修改和删除。下载前校验本地基线，安装前校验差分 ZIP 与待替换文件。安装阶段先替换资源，最后替换主 DLL，出现中断时下次启动校验或回滚。差分历史缺失、本地文件被修改、校验失败或下载体积不划算时，更新窗口提供公告指定版本的完整包链接。

## 发布流程（Release 资产）

产物只放 GitHub Release，**不再提交到 `dist/`**。`version.json` 的 `notice.targets`
一律指向 `https://github.com/<owner>/<repo>/releases/download/<tag>/<file>`，
每个目标都带 `sha256`，客户端下载后校验。

1. 在 `main` 上打好提交，创建**符合命名规则**的 tag（CI 会拒绝其它写法）：

   ```sh
   git tag v0.1.16.3-android.<N>     # <N> 递增；格式由 tools/rain-meadow/draft-release.sh 校验
   git push origin v0.1.16.3-android.<N>
   ```

2. 触发流水线（不要手工 `gh release create`）。`android-build.yml` 的 `workflow_dispatch`
   需要两个输入：`build=package`、`release_tag=<上一步的 tag>`。触发后流水线会：

   - 编译并打包 `RainMeadow-android.zip` / `.sha256`
   - 上传单文件更新载荷（DLL、7 个语言文件、开场贴图、中文标题贴图），
     依赖仓库变量 `RAIN_MEADOW_PUBLISH_ASSETS=true`
   - 生成 delta 清单

   单文件载荷的命名规则是 `<name>-<PE 版本>.ext`，例如
   `RainMeadow-android-2.0.31.dll`、`text_por-2.0.31.txt`。

3. 核对草稿 Release 的资产齐全后，再发布（Publish release）。

4. 生成 `notice.targets`（会逐个下载资产并计算 sha256）：

   ```sh
   python3 tools/rain-meadow/release-targets.py v0.1.16.3-android.<N> <PE 版本>
   ```

   把输出的数组粘进 `version.json` 的 `notice.targets` 与 `release.targets`，
   同时更新公告编号、标题、正文和 `pe_version`。

5. 客户端要求 **PE ≥ 2.0.31** 才能走 Release 资产通道（该版本起 `Proxyify`
   会把 `releases/download` 地址改写到可用代理）。给更老版本推送时，
   要么让其走完整包，要么先让用户升级。

> `dist/` 目录仅保留历史遗留文件，新版本不要再用它；源码检查对 `dist/` 的放行
> 是过渡期的兼容手段，等历史文件清理完可一并移除。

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

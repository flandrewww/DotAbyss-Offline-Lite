![DotAbyss Lite · 剧情回放 / 抽卡模拟 / 战斗演练](Docs/Skyline.png)

# DotAbyss Offline Lite 2.0

**[下载 Beta 1.2 安装器（Windows x64，18.1 MiB）](https://github.com/flandrewww/DotAbyss-Offline-Lite/releases/download/v2.0.0-beta.1.2/DotAbyssLite-2.0-beta1.2-Setup.exe)**　·　[发布说明](https://github.com/flandrewww/DotAbyss-Offline-Lite/releases/tag/v2.0.0-beta.1.2)　·　[SHA-256](SHA256SUMS.txt)　·　[常见问题](Docs/FAQ.md)

一个管理器，三个独立模式。支持 DMM《ドットアビスX》**X 版 1.21.0**。离线版只读使用已下载的正式游戏资源，请保留正式客户端和缓存。

## 首次安装

1. 在正式游戏内打开设置，使用 **「一括ダウンロード」一键下载全部资源**，完成后退出游戏。
2. 运行上方的 `Setup.exe`，选择含 `ドットアビスX.exe` 的正式游戏目录。另选一个空的英文安装路径，如 `D:\DotAbyssLite2`，末级目录名须为 `DotAbyssLite2`，路径不要有空格。请预留 2.3 GiB。
3. 阅读并接受许可，点击 **「安装、更新或修复」**。首次安装需联网获取约 59 MiB 组件。提示完成后打开安装目录中的 `DotAbyssLite.exe`，选择模式。首次启动会在本机编译插件，请耐心等待。

| 模式 | 操作 |
| --- | --- |
| 剧情回放 | 标题页按 **F7** 搜索选段，**F8** 跳过本段。剧情中 **F10** 切换 Live2D 马赛克显示，默认关闭 |
| 抽卡模拟 | **F8** 打开模拟界面，抽取和兑换使用本地存档 |
| 战斗演练 | **F6** 打开演练面板，配置队伍、装备和关卡 |

退出游戏后再切换模式。请勿同时运行正式版和离线版。

> [!IMPORTANT]
> **请勿在离线客户端打开或保存设置。** 音量、帧率等请在正式客户端修改。两边偏好独立，修改不会自动同步到离线版。

## 升级与资源更新

- **2.0 Beta 1 或 1.1**　关闭游戏和管理器，选择原安装位置，点击「安装、更新或修复」。无需卸载，保留本地存档。
- **1.0 RC1**　使用上面的首次安装流程，选择新的空目录。旧版仍可在 [历史发布页](https://github.com/flandrewww/DotAbyss-Offline-Lite/releases/tag/v1.0.0-rc.1) 找到。
- **正式游戏更新**　如需刷新离线数据，先在正式版完成一键下载，再用安装器原位置更新。若提示「当前资源清单未适配」，请[反馈报错截图](https://github.com/flandrewww/DotAbyss-Offline-Lite/issues/new?template=bug_report.md)，无需反复下载。

[版本记录](CHANGELOG.md) · [构建与依赖](Docs/Build.md) · [运行库说明](Docs/NOTICE.txt)

非官方项目，面向已自行安装游戏的成年玩家。安装器未签名，请核对校验值。项目不提供游戏本体、游戏素材、主表或账号。请遵守游戏条款及所在地法律。

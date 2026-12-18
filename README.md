# DotAbyss Offline Lite

Windows x64 单客户端离线剧情管理器，面向已通过 DMM 下载完整《ドットアビスX》资源的成年玩家。非官方项目，不提供游戏本体、剧情或账号。请遵守游戏条款与当地法律。

## 开始使用

1. 在本仓库的 **Releases** 中下载 `DotAbyss-Offline-Lite-1.0-RC1-win-x64.zip`。不要使用 GitHub 自动生成的 Source code 压缩包代替安装包。
2. 先从 DMM 下载完整资源并退出游戏。将 ZIP 解压至官方游戏目录之外的短路径，预留至少 13 GB。阅读包内的使用说明和运行库许可。
3. 打开 `DotAbyssLite.exe`，选择含 `ドットアビスX.exe` 的官方目录，点击「创建离线客户端」。首次安装和首次启动需要联网获取组件并在本机编译，可能需要数分钟。
4. 通过管理器启动独立副本；正式版仍从 DMM 启动。F7 打开列表，F8 跳过本段，F10 切换 Live2D 马赛克显示效果。请勿同时启动两个版本。

更新资源时，先在 DMM 完成下载并关闭游戏，再点击「同步最新资源」。仅保留一份离线客户端，不提供完整客户端回滚。本体指纹不符会停止安装或同步，请勿混用不同版本。游戏自身的 Unity 设置和部分本地数据可能共用。

## 当前版本：v1.0.0-rc.1

已在开发机演练独立安装、索引生成、预览图解码及增量同步，并模拟验证启动路由。尚未确认其他电脑的首次游戏启动。Windows 程序未签名。详见 [使用说明](docs/使用说明.txt) 和 [版本记录](CHANGELOG.md)。

## 源码与依赖

`ui/` 为管理器源代码，`App/` 为安装、构建及资源处理模块。源码树不包含运行库或游戏文件。用 Microsoft.Net.Compilers.Toolset 4.8.0 的 .NET Framework 编译器设置 `LITE_CSC`，执行 `ui/build.cmd` 构建并自检界面。运行时需将程序与 `App/`、发行包中的 `Runtime/` 放在同一目录。运行库清单见 [NOTICE](docs/NOTICE.txt)。

上游：[Luo-Lio/dotabyss](https://github.com/Luo-Lio/dotabyss/tree/20261012)、[BepInEx](https://github.com/BepInEx/BepInEx)、[Roslyn](https://github.com/dotnet/roslyn)。马赛克显示功能参考 [AbyssMod](https://github.com/s88037zz/AbyssMod/blob/master/AbyssMod/Patches/EnhancePatch.cs)。各组件遵循各自许可，未对上游作品作重新授权。

反馈时请说明版本、复现步骤及必要的报错行。不要上传客户端、账号数据、令牌、完整日志或个人路径。

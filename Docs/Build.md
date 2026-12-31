# 复核 Beta 1.2 发行包

[安装器与玩家说明](../README.md) · [版本记录](../CHANGELOG.md) · [运行库说明](NOTICE.txt)

## 仓库内容

| 位置 | 用途 |
| --- | --- |
| [Source/Release](../Source/Release) | WinForms 安装器和管理器、安装与会话管理、索引生成、首次编译入口 |
| [Source/Mods](../Source/Mods) 和 [Source/App](../Source/App) | 剧情会话记录、剧情显示开关、资源索引、抽卡模拟与原生界面 |
| [Source/Battle](../Source/Battle) | 战斗演练、编队持久化、战斗专用的 StoryViewer 扩展 |
| [Source/Patches](../Source/Patches) | 针对上游 StoryViewer 的两套源码差异和目标文件摘要 |
| [Profiles](../Profiles) | 客户端文件摘要、资源清单配对、模型字段类型、列名、依赖和编译顺序 |
| [Tools/rebuild.py](../Tools/rebuild.py) | 从仓库输入复核应用标识、重建安装器并核对发布摘要 |

[编译清单](../Profiles/orders.json) 按模式列出五个插件。剧情和战斗分别使用自己的 StoryViewer。MosaicTest 仅在剧情模式加载。相对于上游已有的文件，差异记录保存起止行号和替换内容。安装器核对上游包摘要，自后向前应用差异，再核对每份源文件。清单中的其他 C# 文件直接取自 `Source`。

## 不启动游戏的检查

在仓库根目录用 Python 3.12 运行以下命令。第一条只用标准库，检查三种模式、程序集清单、Python 语法和应用构建标识。第二条可选，用[依赖清单](../Profiles/build.json)中指定的 `source.zip` 额外复核 127 个插件源文件。脚本不联网。

```powershell
python -IBS -X utf8 Tools/rebuild.py
python -IBS -X utf8 Tools/rebuild.py --upstream D:\Packages\source.zip
```

## 重建并校验 Windows 安装器

需要 Windows x64、可运行 WinForms 的 .NET Framework、Python 3.12、Roslyn 4.8.0 的 .NET Framework 编译器，以及与 [runtime.lock.json](../Source/Release/runtime.lock.json) 匹配的嵌入式运行库。可以只读复用 Beta 1.2 安装目录中的后两项。编译器也可取自 `compiler.zip` 的 `tasks/net472` 目录，需保留同目录依赖。仓库不含二进制工具链。

```powershell
$lite = 'D:\DotAbyssLite2'
python -IBS -X utf8 Tools/rebuild.py --runtime "$lite\Program\Runtime" --csc "$lite\Library\Compiler\csc.exe"
```

脚本在临时目录编译管理器和安装器，分别执行 `--self-test`，最后比对 [SHA-256](../SHA256SUMS.txt)。默认自动释放临时产物。若需留下校验通过的文件，追加 `--output .\DotAbyssLite-2.0-beta1.2-Setup.exe`，目标文件须尚未存在。

本次复核环境为 CPython 3.12.14、zlib 1.3.2、Roslyn 4.8.0。请保留 Git 检出的文件字节和换行符。该脚本按当前发布版本校验，修改源码、配置、编译环境或压缩库可能导致摘要变化。

上述流程只重建发行包。玩家安装时才从本机正式游戏生成剧情预览、卡池与战斗数据。首次启动时根据本机生成的 interop 编译插件。仓库不含这些生成结果、游戏资源或玩家数据。

## 来源与许可

- 剧情工具及基础插件来自 [Luo-Lio/dotabyss 20261012](https://github.com/Luo-Lio/dotabyss/tree/20261012)。Live2D 显示功能参考 [AbyssMod](https://github.com/s88037zz/AbyssMod/blob/master/AbyssMod/Patches/EnhancePatch.cs)。
- 加载框架使用 [BepInEx 6 IL2CPP](https://github.com/BepInEx/BepInEx)，编译器使用 [Roslyn](https://github.com/dotnet/roslyn)。组件来源及文件摘要见 [build.json](../Profiles/build.json)。
- 嵌入式 Python、UnityPy、Pillow 等的版本和说明见 [NOTICE](NOTICE.txt)。使用或再分发前请阅读安装器中的许可及各组件随附的许可文件。各上游作品仍适用各自条款。

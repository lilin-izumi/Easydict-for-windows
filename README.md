<p align="center">
  <img src="./docs/images/logo.png" width="180" alt="Easydict">
</p>

<h1 align="center">Easydict-for-windows</h1>
<h4 align="center">在 Windows 上轻松查词和翻译</h4>

<p align="center">
  <a href="./LICENSE"><img src="./docs/images/license.svg" alt="GPL-3.0"></a>
  <img src="./docs/images/windows.svg" alt="Windows x64">
</p>

<p align="center">
  <a href="./README.md">中文</a> &nbsp; · &nbsp; <a href="./README_EN.md">English</a> &nbsp; · &nbsp; <a href="https://github.com/tisfeng/Easydict">macOS 原版</a>
</p>

> [tisfeng/Easydict](https://github.com/tisfeng/Easydict) 的非官方 Windows 移植版，旨在 Windows 上复刻 macOS 版 Easydict 的翻译体验。
>
> **说明**：本项目主要由 AI 编程工具开发，人工维护有限，功能以个人日常需求为导向，仅供个人使用及学习交流。
>
> 致谢 [tisfeng](https://github.com/tisfeng) 及原项目全体贡献者。

## Easydict-for-windows

Easydict-for-windows 是一款基于 [Easydict](https://github.com/tisfeng/Easydict) 移植的 Windows 词典与翻译应用，支持英语与简体中文互译。

支持自动语言识别、输入翻译、划词翻译、剪贴板翻译及 OCR 截图翻译。词典释义和不同服务的译文可在同一浮窗中对照查看。

目前已接入有道词典和 DeepSeek。有道词典默认启用，DeepSeek 需自行配置 API Key。

<p align="center">
  <img src="./docs/images/query.png" width="880" alt="浅色浮窗对照有道和 DeepSeek 译文，深色浮窗显示单词释义">
</p>

## 功能特性

- 输入翻译与鼠标划词翻译
- 截图翻译与静默 OCR
- 剪贴板文本及图片翻译
- 多服务并行翻译与 DeepSeek 流式输出
- 原文及译文朗读
- 自定义全局快捷键
- 自定义划词最小字符长度及排除语言
- 深色模式、窗口固定及字体大小调整

## 系统要求

Windows 10 2004（Build 19041）或更高版本，x64 架构。构建与运行步骤见[从源码构建](#从源码构建)。

文字识别依赖 Windows 的英语或简体中文 OCR 语言包，朗读依赖相应的系统语音包。

## 下载与更新

在 [GitHub Releases](https://github.com/lilin-izumi/Easydict-for-windows/releases) 选择一个 Windows x64 下载入口。

- **安装器**（`*-Setup.exe`）为当前用户安装并创建快捷方式。
- **便携版**（`*-Portable.zip`）请完整解压到可写目录，运行根目录的 `Easydict-for-windows.exe`。保留 `current`、`Update.exe` 和 `.portable`。

两种版本都能在托盘菜单中选择「检查更新」，或在「设置 → 通用」点「立即检查」。发现新版后可查看更新说明，点「下载更新」后再点「安装并重启」。`.nupkg` 和 `releases.win.json` 供应用使用，无需手动下载。

## 使用方式

| 功能 | 操作 |
| --- | --- |
| 输入翻译 | 按 `Alt + A` 唤出浮窗，输入文本后按 `Enter` 查询，`Shift + Enter` 换行 |
| 鼠标划词 | 选中文字，将鼠标悬停在查询图标上 |
| 快捷键划词 | 选中文字后按 `Alt + D` |
| 截图翻译 | 按 `Alt + S`，框选需要翻译的区域 |
| 静默截图 OCR | 按 `Alt + Shift + S`，框选后将识别出的文字直接复制到剪贴板 |
| 剪贴板翻译 | 右键点击托盘图标，选择「剪贴板翻译」 |

如果某个应用中能复制文字，但划词没有反应，可在「设置 → 划词 → 高级 → 强制取词」选择「仅快捷键」，选中文字后按 `Alt + D` 试用。要让鼠标划词也能通过复制取词，选择「快捷键和指定应用」，点「添加…」选择应用的 `.exe` 文件。也可以直接输入文件名，多个文件名用逗号分隔。名单按文件名匹配，只限制鼠标划词，划词快捷键不受限制。

截图时按 `Esc` 或单击鼠标右键取消。关闭「设置 → 截图 → OCR 后自动查询」后，可先校对识别结果，再按 `Enter` 翻译。

在「设置 → 翻译」中修改输入翻译快捷键，在「设置 → 截图」中修改截图翻译与静默 OCR 快捷键。按退格键清除绑定。设置会自动保存，下次打开时回到上次使用的标签页。

<p align="center">
  <img src="./docs/images/settings.png" width="880" alt="截图快捷键、OCR 设置与托盘菜单">
</p>

<details>
<summary>浮窗操作与快捷键</summary>

点击左上角的图钉固定窗口。拖动顶部空白处移动窗口，拖动左右边缘调整宽度。

| 快捷键 | 操作 |
| --- | --- |
| `Ctrl + I` | 聚焦输入框 |
| `Ctrl + K` | 清空输入和结果 |
| `Ctrl + T` | 交换语言 |
| `Ctrl + R` | 重新查询 |
| `Ctrl + P` | 固定或取消固定 |
| `Ctrl` 配合加号或减号 | 放大或缩小字号 |
| `Esc` | 收起浮窗 |

</details>

## 翻译服务

| 服务 | 类型 | API Key |
| --- | --- | --- |
| 有道词典 | 在线词典、机器翻译 | 无需 |
| DeepSeek | 大语言模型翻译 | 需自行配置 |

在「设置 → 服务」中管理翻译服务及 DeepSeek 模型。编辑 API Key 或模型名称后，按 Enter、移开焦点或关闭窗口即可保存。在「获取模型列表」中勾选模型后，点「确定」应用选择。DeepSeek 按 API 用量计费，可用服务开关停用。

## 隐私与数据安全

- 安装器和便携版默认每天向 GitHub 检查一次正式版更新，可在「设置 → 通用」关闭「自动检查应用更新」。检查时不发送查询内容、选区、截图、设置或 API Key。仅在用户确认后下载更新包。
- Windows OCR 在本机识别文字。截图仅在内存中处理，不保存、不上传。静默 OCR 不调用翻译服务。
- 选区读取和语言识别均在本地完成。手动或自动触发查询时，应用将查询文本发送至已启用的翻译服务。切换语向或重试会重新提交文本。
- 强制取词默认关闭。开启后，仅当控件没有提供选区接口时，才尝试调用应用的「复制」命令或模拟 `Ctrl + C`。鼠标划词在显示图标前和悬停或点击复核时都可能复制。请勿在终端中使用，`Ctrl + C` 可能中断命令。
- 强制取词要求剪贴板为空或只含可备份的纯文本。取词后会尝试恢复剪贴板，若检测到其他程序写入了新内容，则保留新内容。剪贴板历史或同步服务仍可能保留临时复制的文本。
- 粘贴后自动查询、自动复制首条译文和自动复制 OCR 原文默认关闭。启用「粘贴后自动查询」时，应用会提交输入框的全部内容。
- 应用不保存查询历史。API Key 使用 Windows DPAPI 加密，仅限当前用户解密。配置文件位于 `%LOCALAPPDATA%\Easydict-for-windows\settings.json`。

## 从源码构建

在 Windows 上安装 .NET 10 SDK，于仓库根目录运行。

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
dotnet run -c Release --project src/Easydict
```

运行 `./publish.ps1` 在本地生成安装器、便携版和更新文件。脚本会还原项目固定版本的 Velopack 命令行工具。打包和发布步骤、更多测试选项及上游源码对照见[移植记录](./docs/port.md)。

## 致谢与许可

感谢 [tisfeng/Easydict](https://github.com/tisfeng/Easydict) 及所有贡献者。应用图标和服务图标沿用原项目资源，界面配图由 Windows 版使用示例数据渲染。本项目遵循 [GPL-3.0](./LICENSE) 协议。

安装与更新使用 [Velopack](https://github.com/velopack/velopack)，遵循 [MIT 许可](./docs/Velopack-LICENSE.txt)。

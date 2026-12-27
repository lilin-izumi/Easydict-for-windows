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

> [tisfeng/Easydict](https://github.com/tisfeng/Easydict) 的非官方 Windows 移植版。
>
> 由于个人日常使用需要，希望在 Windows 上获得与 macOS 版 Easydict 相似的翻译体验，因此创建了这个项目。
> 本项目主要使用 AI 编程工具开发，人工维护有限，功能以个人使用需求为主。
>
> 项目仅作个人使用和学习交流。
> 感谢 [tisfeng](https://github.com/tisfeng) 及原项目所有贡献者。

## Easydict

阅读时遇到生词，选中它，把鼠标移到右下角的查询图标上，就能看到释义。遇到图片或扫描版 PDF 里无法选中的文字，按 `Alt + S` 框选一下，也能翻译。

Easydict 支持英语和简体中文互译。开箱即可使用**有道词典**，也可以接入 **DeepSeek**，在同一个浮窗里对照两份译文。

<p align="center">
  <img src="./docs/images/query.png" width="880" alt="浅色浮窗对照有道和 DeepSeek 译文，深色浮窗显示单词释义">
</p>

## 功能特性

- 🖱️ 划词后悬停查询，移开鼠标即可跳过。可以按语言和最小字符长度筛选。
- 📸 截图翻译，或用静默 OCR 直接复制图片里的文字。
- 📋 翻译剪贴板里的文字或图片，也可以开启粘贴后自动查询。
- 🔊 朗读原文和译文，使用本机的 Windows 语音包。
- 🌗 跟随系统切换深浅色，支持固定浮窗、调节宽度和五档字号。

## 安装

支持 Windows 10 2004（内部版本 19041）及以上版本的 x64 系统。解压便携包，运行 `Easydict.exe`，无需另装 .NET。升级前请先右键点击旧版托盘图标，选择「退出」。

首次启动会打开输入窗口。以后可以用快捷键唤出，也可以单击系统托盘图标。

## 使用方式

| 使用方式 | 操作 |
| --- | --- |
| 输入翻译 | 按 `Alt + A`，输入文字后按 `Enter` 查询，`Shift + Enter` 换行 |
| 鼠标划词 | 拖选文字或双击选词，将鼠标悬停在松开处右下方的查询图标上 |
| 截图翻译 | 按 `Alt + S`，拖动框选区域，松开鼠标查看译文 |
| 静默截图 OCR | 按 `Alt + Shift + S`，框选后直接复制识别出的文字，不打开翻译窗口 |
| 剪贴板翻译 | 右键点击托盘图标，选择「剪贴板翻译」。优先读取文本，只有图片时先识别文字 |

截图时按 `Esc` 或单击鼠标右键取消。若想先校对识别结果，在「设置 → 截图」中关闭「OCR 后自动查询」，修改文字后按 `Enter` 即可翻译。

<p align="center">
  <img src="./docs/images/settings.png" width="880" alt="截图快捷键、OCR 设置与托盘菜单">
</p>

**快捷键**　点击浮窗右上角的设置图标，在「翻译」或「截图」中点击快捷键框，再按下新的组合键。按退格键可以清除绑定。旧版默认的 `Ctrl + Alt + T` 会改为 `Alt + A`，其他自定义输入快捷键保留。

**翻译服务**　有道词典联网使用，无需密钥。要同时查看 DeepSeek 译文，请在「设置 → 服务」填写自己的 API Key 和可用模型。留空即可关闭。使用费用由 DeepSeek 按其计费规则收取。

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

## 数据与兼容性

- **截图与 OCR**　Windows OCR 在本机识别文字。截图仅在内存中处理，不保存、不上传。静默 OCR 不调用翻译服务。若缺少识别语言，请在 Windows 语言设置中安装相应的英语或简体中文 OCR 语言包。
- **划词与翻译**　通过 Windows UI Automation 获取选区，显示角标时不联网。提交查询、触发角标或自动查询时，文字会发送给已启用的翻译服务。切换语向或重试会重新发送。部分应用不提供选区，可以改用截图翻译。
- **剪贴板**　「粘贴后自动查询」「自动复制第一个翻译结果」和「自动复制识别出的文字」默认关闭。开启粘贴查询后会提交整个输入框的内容。自动复制译文按服务排列顺序取第一项的完整结果。
- **本地数据**　不保存查询历史。API Key 通过当前账户的 Windows DPAPI 加密，配置文件位于 `%LOCALAPPDATA%\Easydict-for-windows\settings.json`。有道在线词典和网页翻译接口可能随服务调整而变化。

## 从源码构建

在 Windows 上安装 .NET 10 SDK，于仓库根目录运行。

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
dotnet run -c Release --project src/Easydict
```

执行 `./publish.ps1` 生成 x64 便携包。更多测试选项和上游源码对照见[移植记录](./docs/port.md)。

## 致谢与许可

感谢 [tisfeng/Easydict](https://github.com/tisfeng/Easydict) 及所有贡献者。应用图标和服务图标沿用原项目资源，界面配图由 Windows 版使用示例数据渲染。本项目遵循 [GPL-3.0](./LICENSE) 协议。

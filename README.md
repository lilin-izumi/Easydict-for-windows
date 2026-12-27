# Easydict-for-windows

[tisfeng/Easydict](https://github.com/tisfeng/Easydict) 的非官方 Windows 移植版。

由于个人日常使用需要，希望在 Windows 上获得与 macOS 版 Easydict 相似的翻译体验，因此创建了这个项目。
本项目主要使用 AI 编程工具开发，人工维护有限，功能以个人使用需求为主。

项目仅作个人使用和学习交流。
感谢 [tisfeng](https://github.com/tisfeng) 及原项目所有贡献者。

## 使用

解压 Windows x64 便携包，运行 `Easydict.exe`。无需另外安装 .NET。首次启动打开输入窗口，之后可以通过系统托盘再次唤出、打开设置或退出。

- 按 **Ctrl + Alt + T** 唤出浮窗，输入内容后按 **Enter** 查询。**Shift + Enter** 换行。
- 在其他应用中拖选文字或双击选词，将鼠标移到松开处右下方的蓝色角标上即可查询。移开鼠标可以跳过查询。
- 点击左上角图钉固定窗口。拖动顶部空白处可移动，拖动左右边缘可调宽。按 **Esc** 收起。
- 右键点击系统托盘图标，可直接翻译剪贴板中的文本或开关自动划词。
- 点击右上角的设置图标，在「通用」中调整外观、字号、浮窗位置和开机启动，在「翻译」中修改快捷键和查询行为，在「划词」中设置最小字符长度和排除语言。点击「完成」保存。

目前支持英语和简体中文互译。默认启用**有道词典**，联网使用，无需填写密钥。要同时查看 **DeepSeek** 译文，在「设置 → 服务」里填写自己的 API Key 并确认模型可用。留空即可关闭。按所用服务的计费规则收费。

| 窗内快捷键 | 操作 |
| --- | --- |
| Ctrl + I | 聚焦输入框 |
| Ctrl + K | 清空输入和结果 |
| Ctrl + T | 交换语言 |
| Ctrl + R | 重新查询 |
| Ctrl + P | 固定或取消固定 |
| Ctrl + 加号 / 减号 | 放大或缩小输入和译文字号 |

## 数据与兼容性

划词使用 Windows UI Automation 读取选区。显示角标和判断排除语言均在本地完成。提交查询、触发角标或选择「剪贴板翻译」会将查询文字发送给已启用的翻译服务。切换语向和重试会再次查询。

「粘贴后自动查询」和「自动复制第一个翻译结果」默认关闭。开启前者后，向浮窗粘贴文本会提交输入框的全部内容。开启后者会在第一项服务返回完整译文后自动复制。查询期间若剪贴板已更新，则跳过复制。

不模拟复制，不保存查询历史。API Key 经当前账户的 Windows DPAPI 加密，设置位于 `%LOCALAPPDATA%\Easydict-for-windows\settings.json`。

部分浏览器、PDF 阅读器、提权进程和自绘控件不提供可用选区，遇到这种情况可使用快捷输入。有道依赖在线词典和网页翻译，服务变更可能影响可用性。朗读依赖本机的 Windows 语音包。

## 构建与验证

在 Windows 上使用 .NET 10 SDK，于仓库根目录运行。

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
dotnet run -c Release --project src/Easydict
```

`./publish.ps1` 生成 x64 便携包。其他验证入口和实现差异见[移植记录](docs/port.md)。

感谢 tisfeng 和 Easydict 的所有贡献者。本项目使用 [GPL-3.0](LICENSE)。

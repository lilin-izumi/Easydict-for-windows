<p align="center">
  <img src="./docs/images/logo.png" width="180" alt="Easydict">
</p>

<h1 align="center">Easydict-for-windows</h1>
<h4 align="center">Look up words and translate text on Windows</h4>

<p align="center">
  <a href="./LICENSE"><img src="./docs/images/license.svg" alt="GPL-3.0"></a>
  <img src="./docs/images/windows.svg" alt="Windows x64">
</p>

<p align="center">
  <a href="./README.md">中文</a> &nbsp; · &nbsp; <a href="./README_EN.md">English</a> &nbsp; · &nbsp; <a href="https://github.com/tisfeng/Easydict">Easydict for macOS</a>
</p>

> An unofficial Windows port of [tisfeng/Easydict](https://github.com/tisfeng/Easydict) that aims to recreate the translation experience of the macOS app.
>
> I used AI coding tools for most of the development and have limited time for hands-on maintenance. The features reflect my daily needs. This project is for personal use, learning, and sharing ideas.
>
> Thanks to [tisfeng](https://github.com/tisfeng) and everyone who contributed to the original project.

## Easydict-for-windows

Easydict-for-windows is a Windows port of [Easydict](https://github.com/tisfeng/Easydict) for dictionary lookup and translation between English and Simplified Chinese.

The app detects the source language automatically and translates typed text, selections, clipboard content, and screenshots. Dictionary entries and translations from different services appear in the same window.

Youdao Dictionary is enabled by default. DeepSeek requires your own API key.

<p align="center">
  <img src="./docs/images/query.png" width="880" alt="Youdao and DeepSeek translations in light mode and a dictionary entry in dark mode">
</p>

## Features

- Translation of typed and selected text
- Screenshot translation and silent OCR
- Translation of clipboard text and images
- Parallel queries across services and streaming responses from DeepSeek
- Text-to-speech for source text and translations
- Customizable global shortcuts
- Selection filters for minimum text length and excluded languages
- Dark mode, window pinning, and adjustable text size

## System requirements

Windows 10 version 2004 (build 19041) or later on an x64 PC. See [Build from source](#build-from-source) for build and run instructions.

Text recognition uses the English or Simplified Chinese OCR language pack for Windows. Text-to-speech uses the corresponding Windows voices. The app interface is in Simplified Chinese.

## Downloads and updates

Choose one Windows x64 download on [GitHub Releases](https://github.com/lilin-izumi/Easydict-for-windows/releases).

- **Installer** (`*-Setup.exe`) installs the app for the current user and creates shortcuts.
- **Portable ZIP** (`*-Portable.zip`) extracts to a writable folder. Extract the entire archive and run `Easydict-for-windows.exe` from its root. Keep `current`, `Update.exe`, and `.portable` together.

In either edition, select 检查更新 in the tray menu or 立即检查 under Settings → General (设置 → 通用). Review the release notes, select 下载更新 to download, then select 安装并重启 to install and restart. The app handles the `.nupkg` and `releases.win.json` files automatically.

## Usage

| Action | Instructions |
| --- | --- |
| Translate typed text | Press `Alt + A` to open the window. Enter text and press `Enter` to translate or `Shift + Enter` for a new line. |
| Look up a selection | Select text and hover over the lookup icon. |
| Look up a selection by shortcut | Select text and press `Alt + D`. |
| Translate a screenshot | Press `Alt + S` and select a screen region. |
| Silent OCR | Press `Alt + Shift + S` and select a region to copy the recognized text to the clipboard. |
| Translate from the clipboard | Right-click the tray icon and select 剪贴板翻译. |

If an app lets you copy text but selection lookup does not work, open 设置 → 划词 → 高级 → 强制取词 and choose 仅快捷键. Select text and press `Alt + D` to try it. To enable copying for mouse selections too, choose 快捷键和指定应用 and use 添加… to select the application's `.exe` file. You can also enter executable names separated by commas. The list applies only to mouse selections. The shortcut remains available in other apps.

Press `Esc` or right-click to cancel a capture. To review recognized text before translation, disable OCR 后自动查询 under Settings → Screenshot (设置 → 截图). Press `Enter` to translate the edited text.

Change the input shortcut under Settings → Translation (设置 → 翻译) and the capture shortcuts under Settings → Screenshot (设置 → 截图). Press Backspace to clear a binding. Settings save automatically and reopen on the last tab you used.

<p align="center">
  <img src="./docs/images/settings.png" width="880" alt="Screenshot shortcuts, OCR preferences and the tray menu">
</p>

<details>
<summary>Window controls and keyboard shortcuts</summary>

Click the pin in the top-left corner to keep the window open. Drag the top edge to move the window or either side to change its width.

| Shortcut | Action |
| --- | --- |
| `Ctrl + I` | Focus the editor |
| `Ctrl + K` | Clear the input and results |
| `Ctrl + T` | Swap languages |
| `Ctrl + R` | Translate again |
| `Ctrl + P` | Pin or unpin the window |
| `Ctrl` with plus or minus | Increase or decrease the text size |
| `Esc` | Dismiss the window |

</details>

## Translation services

| Service | Type | API key |
| --- | --- | --- |
| Youdao Dictionary | Online dictionary and machine translation | Not required |
| DeepSeek | Large language model translation | Required |

Manage translation services and the DeepSeek model under Settings → Services (设置 → 服务). Edits to the API key and model names save when you press Enter, leave the field, or close the window. In 获取模型列表, select 确定 to apply your model choices. DeepSeek charges for API usage. Use the service switch to turn it off.

## Privacy and data security

- By default, both packaged editions check GitHub for stable releases once a day. Turn off 自动检查应用更新 under Settings → General to disable these checks. Update requests exclude query text, selections, screenshots, settings, and API keys. Downloads require your confirmation.
- Windows OCR recognizes text locally. The app processes screenshots in memory and never saves or uploads them. Silent OCR does not contact translation services.
- The app reads selections and detects languages locally. Manual and automatic queries send text to the enabled translation services. Swapping languages or retrying sends the text again.
- Forced selection (强制取词) is off by default. When enabled, it can use the application's Copy command or `Ctrl + C` if the control provides no selection interface. Mouse selection may copy both before showing the icon and when verifying the selection on hover or click. Avoid using this mode in terminals where `Ctrl + C` can interrupt a command.
- Forced selection requires an empty clipboard or supported plain text. Easydict tries to restore the previous clipboard contents after copying. If it detects a write from another app, it keeps the new contents. Clipboard history and sync services may retain the temporary text.
- Translation on paste, automatic copying of the first translation, and automatic copying of OCR text are off by default. Translation on paste submits the entire contents of the editor.
- The app keeps no query history. Windows DPAPI encrypts the API key for the current user. Settings are stored in `%LOCALAPPDATA%\Easydict-for-windows\settings.json`.

## Build from source

Install the .NET 10 SDK on Windows and run these commands from the repository root.

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
dotnet run -c Release --project src/Easydict
```

Run `./publish.ps1` to restore the pinned Velopack CLI and build the installer, portable ZIP, and update files locally. See the [porting notes](./docs/port.md) (in Chinese) for packaging instructions, test options, and links to the upstream implementation.

## Acknowledgments and license

Thanks to [tisfeng/Easydict](https://github.com/tisfeng/Easydict) and all its contributors. The app and service icons come from the original project. The Windows app rendered the previews with sample data. This port uses the [GPL-3.0 license](./LICENSE).

Installation and updates use [Velopack](https://github.com/velopack/velopack) under the [MIT license](./docs/Velopack-LICENSE.txt).

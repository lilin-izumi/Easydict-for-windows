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

> An unofficial Windows port of [tisfeng/Easydict](https://github.com/tisfeng/Easydict).
>
> I started this project because I wanted the experience of using Easydict for macOS in my everyday work on Windows.
> I used AI coding tools for most of the development. I have limited time for hands-on maintenance, so the features reflect my own needs.
>
> This project is for personal use, learning, and sharing ideas.
> My thanks to [tisfeng](https://github.com/tisfeng) and everyone who contributed to the original app.

## Easydict

Come across an unfamiliar word? Select it and hover over the lookup icon to see its definition. If the text is in a picture or a scanned PDF, press `Alt + S` and draw a box around it.

Easydict translates between English and Simplified Chinese. **Youdao Dictionary** works out of the box. Add **DeepSeek** to compare both translations in the same window.

<p align="center">
  <img src="./docs/images/query.png" width="880" alt="Youdao and DeepSeek translations in light mode and a dictionary entry in dark mode">
</p>

## Features

- 🖱️ Hover to translate selected text or move away to skip it. Filter selections by language and minimum length.
- 📸 Translate a screen region or copy the text directly with silent OCR.
- 📋 Translate text or an image from the clipboard. Optionally translate when you paste into the editor.
- 🔊 Listen to the original text or its translation using installed Windows voices.
- 🌗 Follow the system appearance, pin the window, adjust its width, and choose from five text sizes.

## Installation

Requires Windows 10 version 2004 (build 19041) or later on an x64 PC. Extract the portable ZIP and run `Easydict.exe`. The .NET runtime is included. Before upgrading, right-click the tray icon and choose Exit (退出).

The input window opens on first launch. After that, use a shortcut or click the tray icon to bring it back. The Windows interface is currently in Simplified Chinese.

## How to use

| Action | How it works |
| --- | --- |
| Type to translate | Press `Alt + A`, type, and press `Enter`. Use `Shift + Enter` for a new line. |
| Look up a selection | Drag to select text or double-click a word. Hover over the lookup icon just below and to the right of the pointer. |
| Translate a screenshot | Press `Alt + S`, drag to select an area, and release to see the translation. |
| Silent OCR | Press `Alt + Shift + S` and select an area. The recognized text goes straight to the clipboard without opening the translation window. |
| Translate from the clipboard | Right-click the tray icon and choose 剪贴板翻译. Text takes priority. If the clipboard has only an image, Easydict reads it with OCR. |

Press `Esc` or right-click to cancel a capture. To proofread the text before translating it, turn off OCR 后自动查询 under Settings → Screenshot (设置 → 截图). Edit the text and press `Enter` when ready.

<p align="center">
  <img src="./docs/images/settings.png" width="880" alt="Screenshot shortcuts, OCR preferences and the tray menu">
</p>

**Shortcuts** Open settings from the top-right corner of the window. Under Translation (翻译) or Screenshot (截图), click a shortcut field and press a new key combination. Press Backspace to clear it. Upgrading changes the previous default `Ctrl + Alt + T` to `Alt + A` and keeps other custom input shortcuts.

**Translation services** Youdao Dictionary requires an internet connection and works without an API key. To add DeepSeek, enter your own API key and an available model under Settings → Services (设置 → 服务). Clear the key to turn it off. DeepSeek charges for API usage.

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

## Privacy and compatibility

- **Screenshots and OCR** — Windows OCR reads the image locally. Easydict keeps screenshots in memory and never saves or uploads them. Silent OCR does not contact translation services. If recognition is unavailable, install the English or Simplified Chinese OCR language pack in Windows language settings.
- **Selections and queries** — Windows UI Automation reads selected text. Showing the lookup icon makes no network request. Submitting a query, hovering over the icon, or triggering automatic translation sends the text to enabled services. Swapping languages or retrying sends it again. In apps that don’t expose selections, try screenshot translation.
- **Clipboard** — Translating on paste, automatically copying the first translation, and automatically copying OCR text are off by default. Translating on paste submits the entire editor contents. Automatic copying uses the completed result of the first service in the list.
- **Local data** — Easydict keeps no query history. Windows DPAPI encrypts the API key for your account. Settings are stored in `%LOCALAPPDATA%\Easydict-for-windows\settings.json`. Changes to Youdao’s online dictionary or web translation service may affect results.

## Build from source

Install the .NET 10 SDK on Windows and run these commands from the repository root.

```powershell
dotnet build -c Release
dotnet run -c Release --project tests
dotnet run -c Release --project src/Easydict
```

Run `./publish.ps1` to create the portable x64 ZIP. See the [porting notes](./docs/port.md) (in Chinese) for more test options and links to the upstream implementation.

## Acknowledgments and license

Thanks to [tisfeng/Easydict](https://github.com/tisfeng/Easydict) and all its contributors. The app and service icons come from the original project. The Windows app rendered the previews with sample data. This port uses the [GPL-3.0 license](./LICENSE).

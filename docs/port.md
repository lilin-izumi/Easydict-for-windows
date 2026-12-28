# 移植记录

参照 [tisfeng/Easydict 2.31.0 预发布版](https://github.com/tisfeng/Easydict/tree/9522647520b39223de0f9be697c055a6679409a5/Easydict)，固定在 `9522647520b39223de0f9be697c055a6679409a5`。该版本用 Swift 重构了查询窗口。Windows 移植始于 2026-12-27。下表中的路径分别相对上游 `Easydict/` 及本仓库 `src/Easydict/`。

| 上游源码 | Windows 文件 | 移植取舍 |
| --- | --- | --- |
| Feature/AppUpdate/AppUpdater.swift、GitHubReleaseFetcher.swift、App/Info.plist、View/Settings/Sheets/UpdatesSheet.swift、View/Menu/MenuItemView.swift | Program.cs、Updates/、App.xaml.cs、Preferences/SettingsWindow.xaml、UI/TrayMenu.xaml | 原版通过 GitHub API 提示版本，使用 Sparkle 和 appcast.xml 安装更新。Windows 安装器与便携版共用 Velopack 正式版更新源。托盘的「检查更新」打开「通用」并立即检查，更新说明链接指向对应版本的 GitHub Release。暂不提供 Beta 通道。 |
| View/Settings/Tabs/ScreenshotTab.swift、View/Query/Window/QueryWindowManager.swift、View/Query/Session/QuerySession.swift | Capture/CaptureSession.cs、App.xaml.cs、UI/QueryWindow.cs | 截图翻译默认识别后自动查询，可改为先校对。识别到单独的网址时保留在输入区。自动复制识别原文默认关闭。静默截图 OCR 仅复制文字，不发起翻译。识别期间剪贴板有新内容时跳过复制。 |
| Feature/Screenshot/ScreenshotOverlayView.swift、Screenshot+EventMonitor.swift | Capture/RegionCapture.cs | 按物理像素在内存中定格虚拟桌面，框选后只保留独立的裁剪图供识别。Esc、右键、失焦或过小选区取消。不保存图片或上次区域。 |
| Service/Providers/Apple、Query/BackgroundQuery.swift | Capture/LocalOcr.cs | 用 Windows.Media.Ocr 代替 Apple Vision。使用已安装的中英文识别包，优先中英混排，纯英文优先使用英语结果。仅在本机识别，保留原有换行，识别限时 10 秒。 |
| Feature/Shortcut/Model/ShortcutManager+Default.swift、Configuration/Defaults/Defaults+Keys.swift | Preferences/Settings.cs、Platform/Hotkey.cs | Option 映射为 Alt。输入翻译、划词翻译、截图翻译、静默截图 OCR 默认分别为 Alt+A、Alt+D、Alt+S、Alt+Shift+S，剪贴板翻译默认留空。读取旧版配置时仅将旧默认值 Ctrl+Alt+T 迁到 Alt+A，且仅在未冲突时启用默认 Alt+D，已有自定义快捷键保留。按退格键清除快捷键。启动时被占用的组合不显示在托盘菜单内，仍可点击菜单项执行。 |
| App/EasydictApp.swift、View/Menu/MenuItemView.swift、View/Query/Controls/LanguageButton.swift | UI/TrayMenu.xaml、UI/Controls.xaml、App.xaml.cs | 原版使用 macOS 系统菜单。Windows 使用 WPF 自绘托盘菜单与语向菜单，浅深色下均以中性灰高亮，托盘增加自动划词开关。菜单打开时与划词共用 Windows 原始鼠标输入。点击菜单外部即可收起，目标应用仍能收到点击。关闭自动划词时仅在菜单显示或快捷键取词期间监听鼠标，新操作会取消待处理的取词。剪贴板翻译仅在主动触发时读取内容。优先取文本，没有文本时识别图片。 |
| View/Query/Session/QueryResults.swift、View/Query/QueryViewController.swift | UI/QuerySession.cs、UI/QuerySurface.xaml.cs | 自动查询粘贴文本和自动复制首条译文默认关闭。按服务排列顺序取首行，等待最终成功结果。若查询期间已复制其他内容，跳过本次自动复制。 |
| View/Query/Window/QueryWindow.swift、QueryWindowManager.swift | UI/QueryWindow.cs、App.xaml.cs | 输入与悬停共用浮窗。悬停查看保留原应用焦点，用户点击后才激活。未固定时点击外部收起。 |
| View/Query/Window/QueryWindowMetrics.swift、QueryWindowLayout.swift | UI/QueryWindow.cs | Windows 初始宽度 420 DIP，最小宽 360，侧边拖动调宽。输入区至少 65，操作条高 32。合并 80 毫秒内的结果更新，以 180 毫秒的缓出曲线同步调整浮窗高度和位置。WPF 预留移动范围，让面板和阴影一起移动，文字保持原尺寸。首屏定位、拖动或系统关闭动画时直接调整。仅当最终高度受限时显示滚动条。 |
| View/Query/Window/QueryWindowPlacement.swift、QueryWindowStreamingGrowth.swift | Layout/PanelLayout.cs | Windows 采用左上角坐标。整批结果按溢出量上移，流式按屏幕工作区 40%、70% 两档。拖动或钉住后保持顶边。 |
| View/Query/Controls/QueryTitleBar.swift、LanguageBarView.swift | UI/QuerySurface.xaml、UI/Controls.xaml | 保留图钉和设置入口。两侧语向居中。Windows 用矢量旗帜替代地区 emoji。 |
| View/Query/QueryTable.swift、Input/QueryInputToolbar.swift | UI/QuerySurface.xaml | 左右各 10，纵向间距 7，语言栏高 35，卡片半径 8。 |
| View/Query/Results/ResultCardView.swift、ResultHeaderView.swift、ResultRowState.swift、Controls/LoadingDotsView.swift | UI/ResultCard.xaml、UI/LoadingDots.cs | 标题高 28，加载时五点依次脉动，折叠和等待阶段均不预留正文。正文出现或收起时箭头用 200 毫秒转向。手动切换立即响应，跳过结果合并等待。 |
| View/Query/Session/QuerySession.swift | UI/QuerySession.cs | 按设置顺序同步发起已启用的服务请求，独立显示、重试和折叠。换词、收起、切换服务或文本预处理时取消旧请求并丢弃迟到的结果。 |
| Query/String+HandleInputText.swift、Utility/Extensions/String/ | Translation/QueryText.cs、UI/QuerySession.cs | 保留输入框原文本，查询前按设置依次拆分标识符（默认开启，不含 Apple 词典二次校验）、移除代码注释符号（默认开启）及替换换行为空格（默认关闭）。 |
| View/Appearance/QueryColors.swift、App/Localizable.xcstrings | UI/Theme.cs、Preferences/SettingsWindow.xaml | 采用原版配色和中文术语。按本版范围合并相关设置。 |
| View/Settings/SettingsView.swift、View/Settings/Tabs/、View/Settings/Service/、View/Settings/Components/SheetChevronRow.swift | Preferences/SettingsWindow.xaml、SettingsControls.xaml、UI/Theme.cs | 按原版顺序保留通用、服务、翻译、划词、截图，沿用原版二级 Sheet 弹窗（检查更新、查询窗口与显示、查询行为与文本处理、图标触发条件，仅点「完成」或按 Esc 关闭）及左右分栏服务页（左侧拖拽排序列表含 `no-key`/`key` 徽标与迷你开关，选中行采用半透明强调色底色；右侧显示选中服务详情）。原版 960 × 720 的内容在 Windows 精简为 720 × 500 DIP。默认仅启用有道，与原版一致；旧版已保存 API Key 时自动迁移开启 DeepSeek；DeepSeek 沿用原版「API Key（带显隐切换）+ 支持的模型 + 获取模型列表（复用 OpenAI 兼容 `/models` 接口）+ 使用模型下拉选择 + 验证」。开关、滑块、输入焦点、列表选中行与「完成」主按钮统一跟随 Windows 强调色，并自动计算深浅色可读对比度。 |
| View/Settings/SettingsView.swift、View/Settings/Tabs/GeneralTab.swift、Feature/Shortcut/View/KeyHolderWrapper.swift | Preferences/Settings.cs、Preferences/SettingsWindow.xaml.cs、Platform/Hotkey.cs、App.xaml.cs | 设置随修改生效，主窗口直接关闭并记住上次的标签页。普通弹窗的「完成」和 Esc 只关闭弹窗。「获取模型列表」点「确定」才应用勾选。Windows 在文本框结束编辑时保存 API Key、手动模型列表和应用名单，关窗前处理最后一次编辑。保留至少一个已启用的服务。快捷键冲突或系统设置写入失败时保留原值，在对应控件附近提示。 |
| View/Query/Window/QueryWindowManager.swift | App.xaml.cs、Preferences/SettingsWindow.xaml.cs | 设置窗口在后台时，从其他应用触发快捷键或确认划词会收起设置窗口。显示划词图标时不关闭设置，悬停查询保留原应用焦点。设置窗口获得焦点时只录入快捷键，二级弹窗打开期间暂停查询。 |
| View/Settings/Sheets/RemoteModelsSheet.swift、View/Settings/Components/SheetChevronRow.swift | Preferences/SettingsWindow.xaml | Windows 共用一个弹窗容器，按原版区分两种布局。「获取模型列表」用留白隔开标题、列表和「取消 / 确定」，保留模型行间的细线。常规设置弹窗在标题下方和「完成」上方显示分割线。 |
| View/Settings/Service/ModelSettings.swift、Service/Streaming/StreamService+Configuration.swift | Preferences/SettingsWindow.xaml.cs、Translation/DeepSeek.cs | 确认后保留远端列表之外的手动模型。移除当前模型时改选第一项，全部清空时保留空列表。Windows 此时仍可获取模型列表，验证按钮禁用，翻译在本地提示选择模型。 |
| View/Settings/Tabs/GeneralTab.swift、Configuration/AppConfiguration.swift | UI/Theme.cs、UI/QueryWindow.cs | 查询内容使用 100% 到 140% 的五档字号。设置页仅在轨道内标出中间三档，当前档由滑块标示，支持点击、拖动或在查询窗口用 Ctrl 加减号调节。识别语言和固定图钉保留原作 #007AFF。 |
| View/Query/Text/QueryMenuTextView.swift、QueryEditor.swift、ResultTextLabel.swift、Feature/Markdown/TranslationResultLabel.swift | UI/Controls.xaml、UI/QuerySurface.xaml、UI/Theme.cs | 原版默认字号 14 pt，额外行距 4 pt。Windows 沿用 Segoe UI 和微软雅黑 UI，输入、提示和译文默认字号 15 DIP、行高 22 DIP。提示按快捷键换行，输入首字时保持高度。WPF 纯文本框保留原始换行，未额外模拟 AppKit 的 0.2 pt 字距和相邻非空段落的段前距。 |
| View/Query/Results/ResultContentView.swift、WordEntryView.swift、ResultHeaderView.swift | UI/ResultCard.xaml、UI/Theme.cs | 词头默认 24 DIP 半粗，音标 13 DIP，均随正文和行高同步缩放，服务名保持 13 DIP。英美音标可在同一行显示，宽度不足时按组换行。 |
| View/Settings/Tabs/SelectionTab.swift、Feature/Selection/PopButtonController.swift、View/Window/PopButtonWindow.swift | Selection/SelectionMonitor.cs、Selection/SelectionIcon.cs、Selection/SelectionReader.cs | 支持「划词后自动查询」（默认开启）和「点击图标后才查询」（默认关闭，开启后悬停不触发）。「划词翻译」快捷键优先读取当前焦点选区。按可见字符计数，空选区总是跳过，最小长度取 1–50。按本地语向推断排除简体中文或英语，纯数字等无中英文特征的内容归入英语。此筛选仅影响自动划词。 |
| View/Window/PopButtonWindow.swift、Feature/Selection/EventMonitor.swift | Selection/MouseInput.cs、Selection/SelectionMonitor.cs、Selection/SelectionIcon.cs | 不抢焦点的 23 × 23 DIP 角标，右移 18、下移 12。拖选时滚动保留按下状态，松手后在原窗口内按松手位置重新定位。指针移入预定位置时让角标避开指针。显示后开始计时，悬停或点击时复核同一位置的选区，文本一致才查询。Windows 在处理原始鼠标按下消息时用 `WindowFromPoint` 判断是否点中角标，避免同一次点击又被当成外部点击收起浮窗。 |
| Feature/Selection/SelectionWorkflow.swift、AutoSelection.swift、EventMonitor.swift | Selection/SelectionReader.cs、SelectionSignal.cs、SelectionWorkflow.cs | 先用 Windows UI Automation 读取公开选区，不请求整篇文档。拖选和 Shift 点击扩选在松手约 40、100、200、440 毫秒读取，连击首次等待 150 毫秒。读取失败后短暂监听来源窗口的 TextSelectionChanged 事件，最多提前加读一次。悬停或点击复核在 0、45、120 毫秒读取。每次取词的 UIA 阶段限时 1.5 秒，成功即止。按下点、松手点及焦点控件均可沿父级找文本容器，提供选区矩形时检查是否靠近手势位置。换窗、新操作、密码框和超长选区会中止读取。 |
| Feature/Selection/SelectionCopy.swift、AppContextProvider.swift、AppTriggerStore.swift、View/Settings/Tabs/SelectionTab.swift | Selection/SelectionCopy.cs、SelectionClipboard.cs、Preferences/SettingsWindow.xaml | 「划词 → 高级 → 强制取词」沿用上游的简短剪贴板提示。Windows 默认关闭，支持「仅快捷键」和「快捷键和指定应用」。指定应用按可执行文件名精确匹配，忽略大小写。诊断仅用于调试输出，不保存或在设置页显示上次取词结果。 |
| Utility/Extensions/String/String+Convenience.swift、Feature/Selection/EventMonitor.swift | Selection/SelectionReader.cs | 同一次 GetSelection 返回的多个范围按文档顺序合并。相邻范围直接接合，分离的范围用换行隔开，跳过未选内容，拒绝重叠范围。合计上限为 16,384 个 UTF-16 单元。沿用上游的 U+FFFC 对象占位符清理，保留内部换行和零宽连接符。 |
| Query/Language/TranslationLanguage.swift | UI/QuerySurface.xaml.cs | 仅实现中英双向，按字符比例推断，混合文本可手动纠正。 |
| Service/Providers/Youdao | Translation/Youdao.cs | 短词先查有道线上词典，未命中或长句使用有道移动网页表单，按段分批。没有复用上游凭据。 |
| Service/Providers/Bing | Translation/Bing.cs | 使用公开网页会话令牌调用 `ttranslatev3` 翻译，短词附查 `tlookupv3` 词性释义，205 失效时自动刷新一次，默认关闭，不复用上游词典凭据。 |
| Service/Providers/Google | Translation/Google.cs | 使用公开 `translate.googleapis.com` `gtx` 接口翻译，短词附带词性释义，按 UTF-8 字节分段，默认关闭。 |
| Service/Providers/DeepSeek、Service/Streaming/Prompt/StreamService+Prompt.swift | Translation/DeepSeek.cs | 仅调用 DeepSeek 官方接口，按 80 ms 节流展示流式译文，支持独立开关与在线验证。 |

## Windows 强制取词

上游根据 AX 错误和应用标识选择强制取词。Windows 在每次探测都没有 TextPattern 时才允许复制。空选区、无效范围、权限错误和超时均不会触发复制。优先使用 Win32 菜单中已启用且标有 Ctrl+C 的中英文「复制」命令，找不到时才尝试模拟 Ctrl+C。复制前复核前台窗口、焦点、密码属性、按键状态和常见控制台窗口类。终端和集成终端仍可能将 Ctrl+C 解释为中断，避免在这些区域启用强制取词。

每次只容许一个复制操作。剪贴板为空或仅有可备份的纯文本（上限 2 MiB）时才继续，备份只保存在内存中。发送后等待最多 350 毫秒，检查剪贴板序列号和所有者。部分 Win32 应用没有设置剪贴板所有者，此时仅接受原窗口和操作仍然有效的写入。检测到并发修改时放弃取词及恢复，保留新内容。剪贴板历史、同步软件、匿名写入和迟到的复制可能影响恢复，无法保证系统范围内无痕。

只有首次通过复制取词的图标，才可在悬停或点击复核时再次尝试复制。复核文本相同且来源窗口仍在前台才打开浮窗。图标不激活窗口，显示前不调用翻译服务。

## Windows 更新与打包

安装器默认写入当前用户的 `%LOCALAPPDATA%\Easydict.Windows`。便携版要完整解压到可写目录，运行根目录的 `Easydict-for-windows.exe`。更新会替换 `current` 目录。两种版本均沿用 `%LOCALAPPDATA%\Easydict-for-windows` 保存的设置和当前用户的 DPAPI 加密数据。卸载时只清理指向自身的开机启动项。

打包版本默认开启「自动检查应用更新」。启动至少 30 秒后按上次检查时间调度，每 24 小时检查一次。快捷输入、划词、打开菜单和翻译均不触发更新请求。后台仅检查版本，检查失败不弹窗。手动检查不受时间间隔限制，索引请求限时 10 秒。源码构建可手动检查并前往发布页下载。

应用读取本仓库 `releases/latest/download/releases.win.json`，只接受 `Easydict.Windows` 的单个正式版完整包。用户点「下载更新」后按 `v版本号` 下载对应附件并校验大小和 SHA-256。用户点「安装并重启」后，Velopack 等待应用退出并更新。普通启动不自动安装待处理的包。

### 用 Codex 准备版本和更新说明

上游的 [release-easydict](https://github.com/tisfeng/Easydict/tree/9522647520b39223de0f9be697c055a6679409a5/.agents/skills/release-easydict) 用一份双语 Markdown 生成 GitHub Release 和 Sparkle 更新日志。Windows 版由仓库内的 [release-easydict-windows](https://github.com/lilin-izumi/Easydict-for-windows/tree/main/.agents/skills/release-easydict-windows) 负责整理改动和撰写说明，GitHub Actions 负责构建、打包和创建草稿。发版无需在 Actions 中配置模型或 API Key。

在此仓库的 Codex 会话中可直接说「准备发布 v0.3.5，先给我看本地草稿」。Codex 会核对正式版、合并的 PR、关联 Issue 和直接提交，按实际功能更新项目版本和 `docs/releases/v0.3.5.md`，再运行本地验证。只想看文字时可说「只起草下一版的更新说明，先别改文件」。

版本文件保留可审阅的正文，默认先英文后中文，中间用 `---` 分隔。首发介绍已有功能，后续版本以 GitHub Latest 正式版为起点。打包时同一份正文写入 Velopack 更新索引和 GitHub 发布说明。GitHub 正文顶部另加安装版和便携版两个下载链接。要修改说明，请在打包前改版本文件，以免草稿与索引内容不同。

### 从 GitHub Actions 生成 Release 草稿

首次使用时，把 [Windows Release 工作流](https://github.com/lilin-izumi/Easydict-for-windows/blob/main/.github/workflows/windows-release.yml)、打包脚本、应用代码、依赖清单、许可和测试一起提交到默认分支 `main`。工作流只响应手动运行，使用 GitHub 提供的临时令牌。构建任务只有仓库读取权限，草稿任务单独申请 `contents: write`。

两个任务通过 Actions 构建产物传递四个附件和说明，保留 1 天。公开仓库的构建产物可供有读取权限的 GitHub 用户下载，草稿发布前也一样。只在准备好公开这些文件时运行工作流。测试渲染图不会上传。

以 `v0.3.5` 为例，日常发版按以下步骤操作。

1. 核对 `src/Easydict/Easydict.csproj` 中的版本号 `0.3.5` 和 `docs/releases/v0.3.5.md`，检查本地预览 `artifacts/v0.3.5/release.md`。
2. 确认本机构建、离线测试、快捷输入和划词悬停检查通过，准备发布的改动和版本文件都已推送到 `main`。未使用 Codex 时可按下方的本地步骤准备。
3. 打开 [Actions → Windows Release 草稿](https://github.com/lilin-izumi/Easydict-for-windows/actions/workflows/windows-release.yml)，点 **Run workflow**，选择 `main` 运行。无需提前打标签。任务读取项目版本，固定本次提交，在 Windows 上构建、离线测试、检查布局、打包并验证四个附件。需要桌面焦点的交互测试在本机运行。
4. 工作流回读草稿，核对标签、目标提交、正文与四个附件的大小和 SHA-256。通过后，从任务摘要进入草稿。审阅说明，确认 **Set as a pre-release** 未选中，选择 **Set as the latest release**，点 **Publish release**。发布后检查 [Latest 更新索引](https://github.com/lilin-izumi/Easydict-for-windows/releases/latest/download/releases.win.json) 中的版本号与附件名。

普通推送和创建草稿均不会触发客户端更新。工作流不会覆盖已有同名草稿、Release 或标签，也会拒绝低于已发布正式版的版本号。若上传中断，先检查已有草稿，勿发布缺少附件或校验失败的版本。确认废弃的草稿可以删除后再运行。已经公开的版本如需修复，请递增版本号。

### 没有版本文件时的备用流程

直接运行工作流时，Actions 优先采用 `docs/releases/v版本号.md`。缺少文件时，从上次正式版到本次构建的提交中提取改动。预览标签、草稿和预发布版不作为起点。确认尚无正式版时只生成下载链接。任务摘要会注明说明的来源。

发版脚本按提交标题中的 `feat`、`perf`、`fix` 分成「新增功能」「改进」「问题修复」，支持 `fix(模块): 描述` 这类写法。忽略合并提交、构建、文档和测试等其他类型，末尾附完整变更记录。没有面向用户的条目时只附变更记录。

默认沿用标题的原文。需要中文说明时，可在提交信息末尾空一行添加 `Release-Note`，也可以用 `Release-Note: none` 跳过该条。示例提交如下。

```text
fix(query): keep pronunciation labels with their transcriptions in narrow windows

Release-Note: 修复了窄窗口下音标与英美发音标记分行显示的问题。
```

本地预览下一版的备用说明可运行 `./scripts/Get-ReleaseNotes.ps1 -PreviousTag v0.3.5 -Tag v0.3.6`。起点标签需存在于本地。

### 在本地准备 GitHub Release

1. 在 `src/Easydict/Easydict.csproj` 设置递增的三段式版本号。Velopack 库与 `.config/dotnet-tools.json` 中的 vpk 需保持同版。
2. 运行 `dotnet build -c Release` 和 `dotnet run -c Release --project tests -- --render --window --input`，检查界面和交互。
3. 运行 `./publish.ps1`，默认读取与版本号匹配的 Markdown 文件。可加 `-ReleaseNotes 路径` 指定另一份 UTF-8 说明，或在没有手写说明时用 `-PreviousTag 上次正式版标签` 自动整理。脚本只在本地生成文件。以版本 0.3.5 为例，运行 `dotnet run -c Release --project tests -- --release artifacts/v0.3.5/release` 检查打包结果。
4. 在 GitHub 新建草稿，标签使用对应的 `v0.3.5` 格式。将 `artifacts/v0.3.5/release.md` 用作说明，保留顶部两个下载链接。上传同级 `release/` 目录的全部四个文件，保留文件名。
5. 确认附件齐全后发布为正式版并设为 Latest。提交代码、单独打标签、草稿和 Pre-release 都不会改变客户端读取的最新正式版。

| 附件 | 用途 |
| --- | --- |
| `*-Setup.exe` | 当前用户安装器 |
| `*-Portable.zip` | 便携版 |
| `Easydict.Windows-版本号-full.nupkg` | 两种版本共用的完整更新包 |
| `releases.win.json` | 版本、文件名、文件大小和校验值 |

默认打包脚本未配置 Windows 代码签名。SHA-256 用来核对下载内容与索引是否一致。发布者身份验证需要另行配置代码签名，未签名的程序可能触发 SmartScreen 提示。

## 验证

默认的 `dotnet run -c Release --project tests` 离线检查位置、选区、词典数据、流式分片、断流、设置加密、托盘菜单、设置页和界面布局。选区测试使用隐藏的 WPF 测试控件，覆盖跨段富文本、多范围、重试与超时。剪贴板测试使用 Win32 内存样例和模拟剪贴板，覆盖格式限制、并发写入、取消与恢复，不读取或写入系统剪贴板。可在命令末尾加 `--` 和以下选项。运行 `--background` 前应先退出已启动的副本，以免触发单实例唤起。

| 选项 | 作用 |
| --- | --- |
| `--render` | 用固定样例渲染深浅色、窄窗口、多服务卡片、托盘和语向菜单、五个设置页到 artifacts/ |
| `--release 目录` | 离线核对四个附件、下载链接、便携版目录和安装器内嵌更新包，通过本地源模拟从旧版本检查与下载。不执行安装器。 |
| `--window` | 在隐藏文本框检查真实 UIA 选区变化事件。用模拟鼠标报文和固定文本检查滚动划词、Shift 扩选、角标不激活、悬停复核、点击角标打开浮窗、再次点击外部收起和失焦取消。在真实 WPF 窗口逐帧检查展开、流式追加、长文滚动、折叠和中断重开，验证焦点及设置页 |
| `--input` | 短暂获取焦点，验证托盘菜单外部点击、重复打开、失焦、热键注册、重新绑定、输入、Enter 呈现及 Esc 收起 |
| `--background` | 验证后台启动与关闭。临时创建托盘图标并注册系统事件 |
| `--ocr` | 用内存中绘制的中英文样图测试本机已安装的 Windows OCR 引擎，不访问真实桌面 |
| `--online` | 用固定样例 good 和 This is a short sentence. 访问有道，检查窗口结果及尺寸。无需私人密钥 |

还需在真实浏览器、PDF 阅读器及多台不同 DPI 显示器上扩展兼容性验证。DeepSeek 需要用户自己的有效密钥才能完成真实计费请求测试。

## 归属

Windows 安装与更新使用 [Velopack](https://github.com/velopack/velopack)，保留其 [MIT 许可和署名](./Velopack-LICENSE.txt)。

原项目 [Easydict](https://github.com/tisfeng/Easydict) 由 tisfeng 和贡献者开发，源文件包括 Copyright © 2022–2026 izual 等署名。早期版本基于 [Bob](https://github.com/1xiaocainiao/Bob)。本仓库的 Windows 移植和修改按 [GPL-3.0](../LICENSE) 提供。

图标对应上游 `App/Assets.xcassets/` 内的三种用途。

- `Resources/App.ico` 由 `logo.imageset/icon_ns_512x512@2x.png` 的白底黑白气泡图案转换为 16–256 像素多尺寸图标。Windows 使用原项目的静态图稿，无法直接应用 `App/Easydict-27.icon` 的 macOS 动态材质。
- `Resources/TrayBlack.ico` 和 `TrayWhite.ico` 取自 `menu-icon/square_menu_bar_icon.imageset/square.png` 的透明度蒙版。沿用 `App/EasydictApp.swift` 的默认单色样式，跟随 Windows 任务栏主题。
- `Resources/Selection.ico` 由 `blue-white-icon.imageset` 转换，仅供划词角标使用，见 `View/Window/PopButtonWindow.swift`。

README 中的 `docs/images/logo.png` 取自上述 logo 图集。查询窗口、截图设置页和托盘菜单配图使用 WPF 测试的固定例句、模拟结果与默认设置离屏渲染。配图未采集真实桌面或个人数据。

Youdao.png、Bing.png、Google.png、DeepSeek.png 来自同一资源目录下 service-icon 的对应图集。品牌标识权归各自权利人，使用仅为识别相应服务。

# 移植记录

基准为 [tisfeng/Easydict 2.31.0 预发布版](https://github.com/tisfeng/Easydict/tree/9522647520b39223de0f9be697c055a6679409a5/Easydict)。这个版本将查询流程迁入 Swift，便于逐项追踪。路径均相对上游 Easydict/。Windows 实现于 2026-12-27 开始，使用 .NET 10 和 WPF。

| 上游源码 | Windows 移植要点 |
| --- | --- |
| View/Query/Window/QueryWindow.swift、QueryWindowManager.swift | 同一浮窗承载输入和划词，失焦收起，支持固定。 |
| View/Query/Window/QueryWindowMetrics.swift、QueryWindowLayout.swift | 单列窗口和内容测高。以 420 DIP 为基准，最小宽 360，用户可以调宽。 |
| View/Query/Window/QueryWindowPlacement.swift、QueryWindowStreamingGrowth.swift | 右上角或鼠标附近，整批按需上移，流式分 40%、70% 两档，拖动或钉住后保持顶边。 |
| View/Query/Controls/QueryTitleBar.swift、LanguageBarView.swift | 顶部固定按钮及快捷入口，语言和交换按钮分区居中。 |
| View/Query/QueryTable.swift、Input/QueryInputToolbar.swift | 外侧各 10，纵向 7，语言栏 35，角半径 8，沿用图标按钮间距。 |
| View/Query/Results/ResultCardView.swift、ResultRowState.swift | 标题 28，折叠及等待时不保留正文空位。 |
| QueryColors.swift、Localizable.xcstrings | 直接依据浅深色值和中文文案。图形、字体采用 Windows 可用资源。 |
| View/Window/PopButtonWindow.swift | 23 × 23 的不激活角标，悬停触发。 |
| Service/Providers/Youdao、Service/Providers/DeepSeek | 核对词典、整句、翻译提示与流式响应。独立接入，不复用上游凭据。 |

原项目 [Easydict](https://github.com/tisfeng/Easydict) 由 tisfeng 和贡献者开发，源文件包括 Copyright © 2022–2026 izual 等署名。其早期版本基于 [Bob](https://github.com/1xiaocainiao/Bob)。本仓库保留上游 GPL-3.0，Windows 移植及修改按同一许可提供。

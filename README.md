# RainStrap

RainStrap 是由 Qyuki_QAQ 开发的 Windows Roblox 启动器。

[下载 v2.2 与查看更新说明](https://github.com/Qyuki0907/RainStrap/releases/tag/v2.2) · [问题反馈](https://github.com/Qyuki0907/RainStrap-Feedback/issues) · [我的爱发电主页](https://afdian.com/a/Qyuki)

## 公开源码

当前分支公开「游戏资源」下的四个模块。各模块依赖启动器的窗口、资源字典、配置存储等内部接口，无法单独编译成完整启动器。

| 模块 | 内容 |
| --- | --- |
| [画质性能](source/Graphics) | 画质预设、纹理、抗锯齿、DPI、帧率和内存管理 |
| [FFlag 设置](source/FFlagSettings) | 预设、驱动设置、Asset Warp、工作台和测试 |
| [FFlag 编辑器](source/FFlagEditor) | 标志表格、编辑对话框、白名单、JSON 草稿、配置档与历史 |
| [资源模组](source/Mods) | 资源目录、本地导入、社区列表、应用与还原、叠加层 |

FFlag 设置和编辑器共用工作台，画质和 FFlags 共用配置读写。共享实现只收录一次。

公开模块采用 [GNU GPL v3](LICENSE)，第三方代码按各自的许可使用。详见[许可与致谢](THIRD-PARTY-NOTICES.md)。旧版本的发布记录与原有许可保持不变。

RainStrap 由社区独立开发，与 Roblox Corporation 无隶属关系。

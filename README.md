# Rain Strap

Rain Strap 是由 Qyuki_QAQ 开发的 Windows Roblox 启动器，提供账号管理、画质设置和音乐播放器。

## 下载

从 [v1.3 发布页](https://github.com/Qyuki0907/RainStrap/releases/tag/v1.3) 下载 `RainStrap-v1.3.exe`。可用同页的 `SHA256SUMS.txt` 校验下载文件。

Windows 需要 .NET Framework 4.8 或更新版本。网易云与 QQ 音乐网页登录需要 Microsoft Edge WebView2 Runtime。升级时先退出 Rain Strap，再替换 EXE，保留同目录的 `RainStrapData`。

## 从源码构建

1. 安装 .NET Framework 4.8 与 MinGW-w64。将 MinGW-w64 的 `bin` 加入 PATH，或设置 `RAINSTRAP_MINGW` 指向该目录。
2. 在 Windows 命令提示符中进入 `source`，运行 `build.cmd`。首次构建会从 NuGet 下载并校验 WebView2 SDK。构建输出为 `source/RainStrap.exe`。
3. 可运行 `build.cmd --test` 执行核心自检，或运行 `build.cmd --ui-smoke` 执行界面测试。

## 许可

Rain Strap v1.3 的项目源码按 [GNU GPL v3](LICENSE) 发布（GPL-3.0-only）。第三方组件保留原许可证和版权声明。使用或分发修改版时，请遵循相应许可。详见 [第三方许可与致谢](THIRD-PARTY-NOTICES.md)。

Rain Strap 由社区独立开发，与 Roblox Corporation 无隶属关系。Roblox 和音乐平台的商标及素材归各自权利人所有。音乐内容和播放权限由对应平台提供。

[问题反馈](https://github.com/Qyuki0907/RainStrap/issues) · [我的爱发电主页](https://afdian.com/a/Qyuki)


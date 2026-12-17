# 晾图 · Liangtu for Windows

把截图挂在屏幕顶端，随手复制、拖放、标注、收进篮子，或长按夹子钉在桌面。

这是 Alejandro Buján 的 [Tendedero](https://github.com/alejandrobujan/tendedero) 的社区 Windows 移植版，使用独立名称和图标，并非原项目的官方 Windows 发行版。

## 下载 0.10.7

> **从 0.10.7 或更早版本升级**：这些发布包按原样迁移，内置更新仍指向旧 fork，查不到本仓库的新版本。请从[本仓库的发布页](https://github.com/shelter1995/liangtu/releases)手动下载新版。

- [Windows x64 安装程序](https://github.com/shelter1995/liangtu/releases/download/windows-v0.10.7/Liangtu-0.10.7-Setup-x64-r1.exe)：适合大多数用户，自带 .NET 桌面运行时，安装到当前用户目录。
- [Windows x64 便携 ZIP](https://github.com/shelter1995/liangtu/releases/download/windows-v0.10.7/Liangtu-0.10.7-Windows-x64-portable.zip)：完整解压后运行 Start.cmd 或 Liangtu.exe。
- [完整 Release 与 SHA-256 校验文件](https://github.com/shelter1995/liangtu/releases/tag/windows-v0.10.7)。

支持 Windows 10/11 x64，主要在 Windows 11 验证。安装包未签名，Windows 可能显示未知发布者；附带 SHA-256 用于完整性核对。没有原生 ARM64 版。

## 升级

升级前请保存编辑。设置和收件箱沿用原目录。0.8.2 及更早版本请直接使用第 3 种方式。

1. **在线检查**（已切换到本仓库更新源的后续版本）：从托盘打开“Windows 更新与升级”，点击“检查更新”。发现新版后点击“下载更新”，安装版自动下载 `Setup-x64-r*.exe`，便携版下载 `portable.zip`。
2. **本地导入**：在同一窗口点击“导入更新包”，选择下载好的完整 ZIP，无需解压。安装版选 `Installer-r*.zip`，便携版选 `portable.zip`。前两种方式都在校验通过后点击“退出并更新”。
3. **手动升级**：从托盘退出晾图。安装版直接运行新版 `Setup-x64-r*.exe`，便携版将新版 `portable.zip` 完整解压到原程序目录，覆盖旧文件。

## 日常使用

- 顶边悬停或 Ctrl+Alt+T 展开/收起；Ctrl+Alt+S 内置框选截图。两组快捷键可修改或清除。
- Win+Shift+S 继续由 Windows 截图工具处理。接管截图开启后接收系统图片和录屏；其他软件需开启“挂上复制的图片”，默认关闭。
- 单击复制原图，双击打开；长按图片进入标注，拖动分享；长按夹子450ms钉在桌面。拖动贴图移动、滚轮缩放；Esc/关闭或“挂回绳子”返回，独立篮子按钮用于收存。
- 图片篮子支持历史、搜索、多选、预览、挂回和保存副本。取下、容量淘汰不删除原文件；只有明确的回收站操作才删除。
- 图片和视频标注支持文字、画笔、荧光笔、箭头、形状及对象移动/缩放/旋转。视频还支持裁剪、元素时长和导出；保存后标注合成为像素，不是可跨次编辑的工程。
- 七套完整主题，包括棉麻画室与柔彩积木。0.10.7 让贴图/回挂边框连续过渡、工具栏单独淡入，并去掉多段固定等待；保留防闪烁的局部窗口交接。

绳子默认避让全屏应用。游戏勿扰会隐藏贴图、暂停自动展开和声音，仍接收图片；手动显示快捷键可主动唤出。截图位置有可靠选区时优先使用；第三方无选区时按剪贴板事件指针锚点推导，不能视为所有工具都返回了精确选区。

## 视频组件与数据

安装时可选下载 FFmpeg/FFprobe，包含镜像回退和固定 SHA-256 校验；也支持离线组件 ZIP。便携版不附带 FFmpeg，可复用本机或 tools/ 中的组件。没有组件时图片功能可用。详见[视频组件说明](https://github.com/shelter1995/liangtu/blob/main/installer/video-component-readme.txt)。

数据位于 `%LOCALAPPDATA%/Liangtu`，截图处理在本地完成，无账号、遥测或截图上传。检查/下载升级和安装视频组件需要联网。卸载默认保留数据，删除数据须明确选择。裁剪/保存可能替换原文件，保存前请确认。

## 源码与构建

Windows 源码直接位于本仓库 `main` 分支根目录。需要 Windows x64、.NET 8 SDK、PowerShell 7、Visual C++ Build Tools 与 Windows SDK。

```powershell
git clone https://github.com/shelter1995/liangtu.git
cd liangtu
pwsh -File test-safe.ps1
pwsh -File build.ps1
```

`src/Liangtu` 为 WPF 与 Windows 集成，`src/Liangtu.Core` 为布局/手势规则，`scripts` 为构建与验证，`installer` 为 Inno Setup 配置。安装器构建还需要 Inno Setup 放在 `.tools/InnoSetup`。原版 Swift 实现可在上游 Tendedero 仓库查看。

本轮486项受控回归通过，用户已确认本地版本效果；这不覆盖所有显卡、远程会话、Windows 10和物理混合DPI多屏。[0.10.7验证记录](https://github.com/shelter1995/liangtu/blob/main/docs/verification-v0.10.7.md)。报告问题时请说明版本、缩放、屏幕布局、复现步骤，分享截图或日志前检查私人内容。

保留原作者 MIT 许可证与名称/图标条款；打包保留 .NET、FFmpeg 等适用许可。晾图使用自己的品牌和生成素材。

## 项目来源与维护

晾图由 [shelter1995](https://github.com/shelter1995) 在本仓库独立维护。原始创意和 Windows 移植的源码基准来自 **Alejandro Buján** 的 [Tendedero](https://github.com/alejandrobujan/tendedero)，基于 v1.6.0、提交 `32a3e47187fdea7b2fd43b3ab5a913f0ed33724a`。来源和迁移记录见 [UPSTREAM.md](UPSTREAM.md)，后续维护流程见 [MAINTAINING.md](MAINTAINING.md)。

保留原作者版权声明和[许可证](LICENSE)。原项目名称与图标不包含在代码授权内；晾图使用独立名称和图标，不代表原作者官方发布或背书。

# 电子秤模拟器（Scale Simulator）

模拟一台串口电子秤：界面上直接调重量，按可配置的格式通过串口发出去，用于调试上位机 / 称重软件 / PLC，无需真机。

- **单文件**：`dist\ScaleSimulator.exe`（约 130 KB），双击即用，不装运行时、不带 dll
- **串口参数全可配**：端口 / 波特率 / 数据位 / 停止位 / 校验 / 流控 / 编码（ASCII、UTF-8、GBK、Big5、ANSI）
- **三种输出**：按键输出、连续输出（可设间隔）、稳定后输出
- **格式可配**：模板 + 变量（`{W}` `{GW}` `{TW}` `{S}` `{U}` `{T}` `{N}` `{D}` `{MAX}` `{CS}`），支持宽度、小数位、转义、XOR/Sum 校验和，内置 5 个预设
- **规格可配**：量程、分度值、单位（默认 5 kg / 0.01 g，可按常见台秤改成 30 kg / 1 g 等）
- **仿真真实**：一阶惯性加料、噪声、稳定判定、去皮/清零、超载提示
- **能建虚拟串口**：没有串口的电脑上，可在「设置 → 虚拟串口」里检测/安装/一键创建 com0com 端口对（不打包该驱动，只调用系统里已装的）
- **默认零落盘**：不写配置文件、不写注册表、不用临时目录，关掉就回到默认值；需要的话可勾「记住本次设置」（写到 exe 同目录的一个 json，随时可删）

![主界面](docs/assets/screenshot-main.png)

## 下载

不用编译，直接下现成的 exe（**v1.0，约 130 KB，单文件**）：

- 最新版：[ScaleSimulator.exe](https://github.com/chenglongchang/ScaleSimulator/releases/latest/download/ScaleSimulator.exe)
- 全部版本：[Releases](https://github.com/chenglongchang/ScaleSimulator/releases)

要求 Windows 10/11（自带 .NET Framework 4.8 运行时）。下载后双击即可，不装任何东西、不写配置文件。

## 快速开始

1. 双击 `dist\ScaleSimulator.exe`
2. 选端口（没有串口就看「格式预览」，或到「设置 → 虚拟串口」里建一对）
3. 拖滑块 / 在「目标重量」里输入数值
4. 点「打开串口」，再点「立即发送」或选「连续输出」

## 文档

- [使用说明](docs/使用说明.md)：界面、模板变量、编码、部署、常见问题
- [开发规划](docs/电子秤模拟器-开发规划.md)：技术选型、需求对照、实现与验收记录

## 源码与构建

```
src/ScaleSimulator/     C# WinForms（.NET Framework 4.8）
tools/build.ps1         用 csc 直接编译，产物 dist\ScaleSimulator.exe
tools/build-selftest.ps1 -Run   127 项自检（含 COM 回环、设置往返、com0com 解析）
tools/render-ui.cs      离线渲染界面到 PNG（不弹窗、不抢焦点）
tools/screenshot.ps1    抓取已运行窗口（PrintWindow，不抢焦点）
```

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1
```

依赖 .NET Framework 4.8 参考程序集（Windows 10/11 自带运行时）。开发期间本机 .NET SDK 缺失，构建脚本改用 Roslyn `csc.exe`，不依赖 `dotnet` 命令。

## 许可证

[MIT](LICENSE) © 2026 chenglongchang

程序里的「虚拟串口」功能只是调用系统上已安装的 [com0com](https://com0com.sourceforge.net/)（GPL）命令行工具，不打包、不分发其代码，因此本项目仍按 MIT 发布。


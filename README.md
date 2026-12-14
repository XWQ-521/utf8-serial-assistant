# UTF-8 串口调试助手（SSCOM 风格）

> 原生支持 UTF-8 / GBK 的串口调试工具。界面与操作习惯对齐 SSCOM 5.13.1，单文件 exe、绿色免安装、插拔自动重连。

![界面](docs/screenshot.png)

## 为什么做这个

用单片机打印中文日志的应该都遇到过：STM32 / ESP32 里写 `printf("电机已启动\r\n")`，串口助手上一片乱码。

原因是 **SSCOM 5.13.1 内部固定按 GB2312 解码，没有任何切换编码的开关**（翻遍 `sscom51.ini` 也没有编码相关配置项）。而现在的工程基本都用 UTF-8：

- Keil / MDK 默认 UTF-8 源文件，字符串常量就是 UTF-8 字节
- RT-Thread、ESP-IDF、Zephyr 默认 UTF-8
- Linux / VSCode / CubeIDE 默认 UTF-8

换 MobaXterm 可以，但它太重，而且每次连串口都要新建一个 Session，插拔一次就得重来一遍。

所以就写了这个：**界面照抄 SSCOM 的使用习惯，把编码做成可选项，顺手把插拔重连也做了。**

## 特性

- **收发编码可选**：UTF-8 / GBK / GB18030 / GB2312 / Big5 / UTF-16LE / ASCII / Latin-1
- **切换编码后历史数据按新编码重绘**：程序缓存原始字节，不用重新收发一遍就能确认到底是哪种编码
- **插拔自动重连**：USB 转串口拔掉后自动进入等待，插回来约 1 秒自动连上；换了 COM 号也能按设备名（如 `Silicon Labs CP210x`）认出来接回去
- HEX 显示 / HEX 发送、加时间戳、按包分包显示、自动换行
- 定时发送、发送文件（分块）、接收数据到文件
- 多字符串预设：常用指令存起来一键发
- 文本转 C 数组：直接生成 `0xE7,0x94,0xB5` 这种字节数组，贴进代码就能用
- 参数自动存 `serial_assist.ini`，退出保存、启动还原
- **单文件 exe**，约 230 KB，不写注册表、不需要安装

## 快速开始

1. 下载 `串口调试助手.exe`
2. 双击运行（不需要安装）
3. `端口号` 选 COMx，`波特率` 选 115200，点击 `打开串口`
4. `编码` 选 `UTF-8`（默认就是）

数据区左下角会显示 `S: 发送字节  R: 接收字节`，右下角显示当前串口状态。

## 快捷键

| 按键 | 功能 |
| --- | --- |
| Ctrl + Enter | 发送 |
| 菜单 通讯端口 | 打开 / 关闭 / 刷新端口 |
| 菜单 串口设置 → 插拔后自动重连 | 开 / 关自动重连 |
| 菜单 小工具 | 多字符串、文本转 C 数组、超时设置 |

## 自己编译

只依赖系统自带的 .NET Framework 编译器，不需要装 Visual Studio：

```bat
build.bat
```

或者手动一行：

```bat
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /optimize+ ^
  /codepage:65001 /win32icon:app.ico /r:System.Management.dll ^
  /out:"串口调试助手.exe" SerialAssist.cs
```

> 源码约 1300 行，单个 `.cs` 文件，WinForms 手写布局，没有设计器文件，改界面直接改 `BuildUI()`。

## 常见问题

**Q：双击没反应 / 提示缺少 .NET Framework？**
Windows 10 1903 之后和 Windows 11 都自带 .NET Framework 4.8，直接能跑。Win7 / Win8 需要先装 .NET Framework 4.0 或以上。

**Q：中文还是乱码？**
说明单片机发的是 GBK 字节，把 `编码` 下拉切成 `GBK` 即可，历史数据会自动重绘。反过来，如果你在 GBK 下看到乱码，说明板子发的是 UTF-8。

**Q：打开串口失败？**
端口被别的工具占用了（SSCOM、MobaXterm、另一个本程序实例）。先把它们关掉。

**Q：端口列表是空的？**
USB 转串口驱动没装好。CP210x 装 Silicon Labs 驱动，CH340 装 WCH 驱动，FT232 装 FTDI 驱动。设备管理器里能看到 `USB-SERIAL CH340 (COM5)` 这种带括号的项才算正常。

**Q：自动重连没生效？**
确认菜单 `串口设置 → 插拔后自动重连` 是勾选状态；另外只有**程序自己打开着的串口**才会自动重连，手动点了「关闭串口」不会。

## License

MIT

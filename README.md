# LxFluentBar · 洛雪音乐控制条

为 [洛雪音乐（lx-music-desktop）](https://github.com/lyswhut/lx-music-desktop) 打造的 Windows 桌面控制工具：
一个可自由布局的**悬浮控制条**，加上一条贴在任务栏上的**音乐信息条**。全部界面由 GDI+ 自绘，风格接近 Fluent Design，支持深浅主题、系统强调色、全屏自动避让。

> Windows 10 / 11 · .NET Framework 4.x · C# 5 · MIT License

***

## 目录

- [功能特性](#功能特性)
- [界面说明](#界面说明)
- [环境要求](#环境要求)
- [快速开始](#快速开始)
- [使用说明](#使用说明)
- [设置页](#设置页)
- [配置文件](#配置文件)
- [洛雪 OpenAPI 依赖](#洛雪-openapi-依赖)
- [项目结构](#项目结构)
- [构建与安装](#构建与安装)
- [技术实现](#技术实现)
- [已知限制](#已知限制)
- [常见问题](#常见问题)
- [作者与致谢](#作者与致谢)

***

## 功能特性

### 悬浮控制条

- 圆角半透明面板，显示封面、歌曲名、三行滚动歌词、进度条、控制栏、音量条
- 控制栏：上一曲 / 播放暂停 / 下一曲 / 收藏 / 音量（含静音）
- 点击/拖动进度条跳转播放位置，滚轮在音量区域调节音量
- 关闭歌词后自动切换为「歌手 + 歌曲名」的无歌词样式
- 歌词效果：长歌词横向滚动、卡拉 OK 式逐字填充、换行上下滑动动画（均可单独关闭）
- 支持六种停靠位置：左上 / 中上 / 右上 / 左下 / 中下 / 右下
- 自定义宽高，任意元素可单独关闭（关闭后留白，不重排布局）

### 任务栏音乐条

- 分层窗口绘制的透明信息条，视觉上贴合任务栏
- 显示封面、歌曲名、歌词（或无歌词时的歌名+歌手）、音频可视化、进度线、控制按钮
- 位置可选：任务栏左侧 / 居中 / 右侧
- 当前歌词同样支持横向滚动与卡拉 OK 式逐字高亮
- 音频可视化两种模式：
  - **实时**：采集洛雪音乐进程的音频频谱，随音乐跳动
  - **非实时**：播放时显示规律的波浪动画，暂停时全部归零
- 单击切换悬浮窗显示/隐藏，双击播放/暂停，滚轮调节音量

### 通用

- 主题跟随系统 / 强制黑色 / 强制白色，强调色跟随系统或自定义 HEX
- 整体缩放 0.5x – 2.0x（0.1x 步进），全局字号 8 – 24（1 步进）
- 全屏应用（游戏、视频）时自动取消置顶，退出全屏后恢复
- 搜索面板：悬浮窗右上角放大镜图标打开，位于悬浮窗上方（空间不足自动放下方）
  - 搜索歌曲、搜索并播放、打开/播放歌单（酷我/酷狗/QQ/网易/咪咕）
  - 全部通过 `lxmusic://` Scheme URL 调用，需洛雪音乐 v1.17.0 及以上
- 设置页实时预览，确定才保存，取消自动还原
- 托盘菜单：显示/隐藏、设置、关于、退出
- 单实例运行；与洛雪音乐快捷方式联动，从桌面/开始菜单启动时同时拉起控制条
- 洛雪音乐进程退出或 API 连续 5 秒不可用后自动退出

***

## 界面说明

```text
┌──────────────────────────────────────────────────────┐
│  ┌──────┐  歌曲名称                              ─   │
│  │      │  上一行歌词（淡）                          │
│  │ 封面 │  当前歌词（高亮，逐字/逐行滚动）            │
│  │      │  下一行歌词（淡）                          │
│  └──────┘  翻译歌词                                  │
│  ────────────────────────────────────────────────    │
│  01:23                                       03:45   │
│           ◀◀     ▶     ▶▶    ♡        🔊 ───────     │
└──────────────────────────────────────────────────────┘
```

任务栏音乐条：

```text
┌────────────────────────────────────────────────────┐
│ [封面] 歌名 / 歌手          ▁▃▅▇▅▃▁   ────  ◀ ▶ ▶▶ │
└────────────────────────────────────────────────────┘
```

***

## 环境要求

| 项目   | 要求                                                       |
| ---- | -------------------------------------------------------- |
| 操作系统 | Windows 10 / Windows 11（x64）                             |
| 运行时  | .NET Framework 4.x（系统自带）                                 |
| 播放器  | 洛雪音乐桌面版（lx-music-desktop），并开启「开放 API」                    |
| 编译   | Windows 自带的 `csc.exe`（.NET Framework 4.0.30319），无需安装 SDK |

洛雪音乐需在 **设置 → 其他 → 开放 API** 中开启服务，默认监听 `http://127.0.0.1:23330`。

***

## 快速开始

```powershell
# 1. 编译（生成 dist\LxFluentBar.exe）
powershell -ExecutionPolicy Bypass -File build.ps1

# 2. 安装并启动（复制到 %LOCALAPPDATA%\LxMusicFlyout，并接管 LX Music 快捷方式）
powershell -ExecutionPolicy Bypass -File install.ps1

# 3. 需要还原桌面/开始菜单快捷方式时
powershell -ExecutionPolicy Bypass -File restore-shortcuts.ps1
```

安装脚本会做三件事：

1. 结束旧进程，把 `dist\LxFluentBar.exe` 复制到 `%LOCALAPPDATA%\LxMusicFlyout\`
2. 把桌面和开始菜单的 `LX Music.lnk` 指向控制条，参数 `--with-lx`
3. 备份原始快捷方式到 `%LOCALAPPDATA%\LxMusicFlyout\backup\`

`--with-lx` 的含义：先启动洛雪音乐本体，再启动控制条。重复启动时由互斥量保证只运行一个控制条实例。

***

## 使用说明

### 悬浮窗

| 操作            | 效果               |
| ------------- | ---------------- |
| 点击进度条         | 跳转到对应位置          |
| 拖动进度条         | 连续 seek，松开后提交    |
| 滚轮（音量区域）      | 音量 ±2            |
| 点击音量图标        | 静音 / 取消静音        |
| 单击 ♡          | 收藏 / 取消收藏        |
| 点击 ◀ / ▶ / ▶▶ | 上一曲 / 播放暂停 / 下一曲 |
| 右上角 `—`       | 隐藏悬浮窗（托盘可再显示）    |
| 右键菜单          | 隐藏控制条 / 退出       |

> 窗口位置由设置页的「显示位置」决定，不支持拖动。

### 任务栏音乐条

| 操作        | 效果                  |
| --------- | ------------------- |
| 单击        | 显示 / 隐藏悬浮窗          |
| 双击        | 播放 / 暂停             |
| 点击 ◀ / ▶▶ | 上一曲 / 下一曲           |
| 滚轮        | 调节音量（合并 200ms 内的滚动） |

### 托盘图标

| 菜单项      | 说明                 |
| -------- | ------------------ |
| 显示/隐藏控制条 | 切换悬浮窗              |
| 设置…      | 打开设置页（单实例，已打开时只激活） |
| 关于…      | 版本与作者信息            |
| 退出       | 结束程序               |

左键单击托盘图标同样可以切换悬浮窗。

***

## 设置页

托盘右键 → **设置…**。所有改动**实时预览**，点「确定」才写入配置文件；点「取消」或关闭窗口会恢复到打开前的状态。API 地址例外：只有点「确定」才切换，避免输入过程中反复重连。

### 悬浮窗

| 选项                          | 说明                               |
| --------------------------- | -------------------------------- |
| 启用悬浮窗                       | 总开关，关闭后托盘切换也失效                   |
| 启用封面 / 歌曲名 / 歌词 / 进度条 / 控制栏 | 子项开关，关闭即留白                       |
| 宽度 / 高度                     | 单位 px，`0` 表示默认 430 × 204（缩放前基准值） |
| 显示位置                        | 左上 / 中上 / 右上 / 左下 / 中下 / 右下      |

### 音乐条

| 选项                          | 说明                         |
| --------------------------- | -------------------------- |
| 启用音乐条                       | 总开关                        |
| 启用背景                        | 是否绘制半透明圆角底板；关闭后完全透明        |
| 启用封面 / 歌曲名 / 歌词 / 进度条 / 控制栏 | 子项开关                       |
| 启用音频可视化                     | 频谱/波浪显示                    |
| 实时                          | 开启：真实频谱；关闭：规律波浪，暂停归零       |
| 宽度                          | 单位 px，`0` 表示默认 430；高度跟随任务栏 |
| 位置                          | 左侧 / 居中 / 右侧               |
| 平移                          | 锚定位置基础上水平平移，负数左移、正数右移（px），仅非拖动模式生效 |
| 悬浮窗跟随音乐条位置                 | 开启后悬浮窗吸附到音乐条上方（空间不足放下方），替代「显示位置」   |

### 更多自定义

| 选项        | 说明                                                 |
| --------- | -------------------------------------------------- |
| 颜色设置      | 跟随系统强调色，或自定义 `#RRGGBB`                             |
| 主题设置      | 跟随系统 / 黑色 / 白色                                     |
| 洛雪 API 地址 | 默认 `http://127.0.0.1:23330`                        |
| 整体缩放      | `-0.1x` / 当前值 / `+0.1x`，范围 0.5x – 2.0x，窗口尺寸与字体同步缩放 |
| 字体大小      | `-1` / 当前值 / `+1`，范围 8 – 24，对所有字体统一加减              |
| 恢复默认      | 重置界面为默认值（仍需「确定」才保存）                                |

### 歌词

| 选项 | 说明 |
| --- | --- |
| 滚动显示 | 歌词超出可用宽度时横向滚动（仅播放时） |
| 卡拉 OK 式高亮 | 按当前行时间进度逐字填充强调色，未播放部分半透明 |
| 上下滑动动画 | 悬浮窗换行时整块歌词连续滚动（旧行上移淡出、新行从下方移入，仅悬浮窗） |

主题与颜色变化会在 2 秒内自动刷新，设置页内则立即刷新。

***

## 配置文件

路径：`%LOCALAPPDATA%\LxMusicFlyout\settings.json`（UTF-8）

```json
{
  "FlyoutEnabled": true,
  "FlyoutArt": true,
  "FlyoutTitle": true,
  "FlyoutLyric": true,
  "FlyoutProgress": true,
  "FlyoutControls": true,
  "FlyoutWidth": 0,
  "FlyoutHeight": 0,
  "BarEnabled": true,
  "BarBackground": false,
  "BarArt": true,
  "BarTitle": true,
  "BarLyric": true,
  "BarVisualizer": true,
  "BarVisualizerRealtime": true,
  "BarProgress": true,
  "BarControls": true,
  "BarWidth": 0,
  "BarPosition": "left",
  "BarOffsetX": 0,
  "FlyoutFollowBar": false,
  "Position": "bottomLeft",
  "ColorMode": "system",
  "CustomColor": "#0078D4",
  "ThemeMode": "system",
  "ApiBaseUrl": "http://127.0.0.1:23330",
  "ZoomPercent": 100,
  "FontSize": 12,
  "LyricScroll": true,
  "LyricKaraoke": true,
  "FlyoutLyricSlide": true
}
```

字段说明：

| 字段            | 取值                                                                         |
| ------------- | -------------------------------------------------------------------------- |
| `Position`    | `topLeft` `topCenter` `topRight` `bottomLeft` `bottomCenter` `bottomRight` |
| `BarPosition` | `left` `center` `right`                                                    |
| `BarOffsetX`  | -4000 – 4000（px，负数左移、正数右移）                                         |
| `FlyoutFollowBar` | `true` `false`（悬浮窗是否跟随音乐条位置）                                   |
| `ColorMode`   | `system` `custom`                                                          |
| `ThemeMode`   | `system` `dark` `light`                                                    |
| `ZoomPercent` | 50 – 200                                                                   |
| `FontSize`    | 8 – 24                                                                     |

删除该文件即可恢复全部默认值。

日志：`%LOCALAPPDATA%\LxMusicFlyout\log.txt`（仅记录异常，单文件超过 64KB 会重置）。

***

## 洛雪 OpenAPI 依赖

控制条只使用洛雪音乐桌面版的本地 HTTP 接口，默认地址 `http://127.0.0.1:23330`。需要启用的字段集合：

```text
status,name,singer,albumName,lyricLineText,duration,progress,picUrl,volume,mute,collect
```

使用的接口：

| 接口                                        | 用途                      |      |
| ----------------------------------------- | ----------------------- | :--- |
| `GET /status?filter=...`                  | 拉取当前播放状态（SSE 不可用时的兜底轮询） |      |
| `GET /subscribe-player-status?filter=...` | SSE 事件流，主通道             |      |
| `GET /lyric-all`                          | 获取 LRC 原文与翻译            |      |
| `GET /play` `GET /pause`                  | 播放 / 暂停                 |      |
| `GET /skip-prev` `GET /skip-next`         | 上一曲 / 下一曲               |      |
| `GET /seek?offset=秒`                      | 跳转进度                    |      |
| `GET /volume?volume=0-100`                | 设置音量                    |      |
| `GET /mute?mute=true`                     | false                   | 静音开关 |
| `GET /collect` `GET /uncollect`           | 收藏 / 取消收藏               |      |

通信策略：

1. 优先通过 SSE（`text/event-stream`）接收增量事件；
2. 若 2.5 秒没有 SSE 事件，改用 `/status` 每 300ms 轮询兜底；
3. 连接持续失败 5 秒后程序自动退出，避免留下无用的悬浮条。

***

## 项目结构

```text
LxFluentBar/
├─ build.ps1                 # 调用 csc 编译到 dist\
├─ install.ps1               # 安装、接管快捷方式并启动
├─ restore-shortcuts.ps1     # 还原桌面/开始菜单快捷方式
├─ make-icon.ps1             # 生成 assets\app.ico
├─ app.manifest              # DPI 感知等清单
├─ assets\app.ico            # 程序图标
├─ dist\LxFluentBar.exe      # 编译产物
└─ src\
   ├─ Program.cs             # 入口、单实例、--with-lx
   ├─ TrayContext.cs         # 托盘、菜单、SSE/轮询调度、设置应用
   ├─ FlyoutForm.cs          # 悬浮控制条（自绘 + 交互）
   ├─ TaskbarWidget.cs       # 任务栏音乐条（分层窗口）
   ├─ Settings.cs            # 配置模型与持久化
   ├─ SettingsForm.cs        # 设置页（实时预览）
   ├─ SearchForm.cs          # 搜索/歌单面板（悬浮窗上方）
   ├─ Scheme.cs              # lxmusic:// Scheme URL 构造与调用
   ├─ AboutForm.cs           # 关于页
   ├─ LxApi.cs               # 洛雪 HTTP 客户端（状态/SSE/指令）
   ├─ Lyrics.cs              # LRC 解析与时间轴定位
   ├─ AudioSpectrum.cs       # 音频频谱采集（仅洛雪进程）
   ├─ Theme.cs               # 主题、强调色、全屏检测
   └─ AssemblyInfo.cs        # 程序集信息
```

***

## 构建与安装

### 编译

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

编译参数要点：

- 编译器：`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- 目标：`/target:winexe /platform:anycpu /optimize+ /codepage:65001`
- 引用：`System.Windows.Forms`、`System.Drawing`、`System.Web.Extensions`
- 若缺少图标会先调用 `make-icon.ps1` 生成

源码使用 **C# 5** 语法（兼容系统自带编译器），不使用字符串插值、空条件运算符、`nameof` 等新特性。

### 安装

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

安装位置：`%LOCALAPPDATA%\LxMusicFlyout\LxFluentBar.exe`

卸载：先运行 `restore-shortcuts.ps1` 还原快捷方式，再删除上述目录即可。

***

## 技术实现

- **悬浮窗**：`FormBorderStyle.None` + DWM 圆角（Win11）/ 圆角 Region 兜底（Win10），全部元素用 GDI+ 绘制，双缓冲
- **任务栏条**：`WS_EX_LAYERED` 分层窗口 + `UpdateLayeredWindow` 逐像素透明，`WS_EX_NOACTIVATE` 不抢焦点；通过 `FindWindow("Shell_TrayWnd")` 获取任务栏矩形对齐
- **置顶与全屏**：`SetWindowPos` 直接设置 `HWND_TOPMOST`（规避 `TopMost` 属性偶发失效），配合重试；全屏检测到后主动取消置顶
- **音频可视化**：`AudioSpectrum` 通过 WASAPI 采集洛雪音乐进程的输出并做频带聚合；采集不可用时退化为占位动画
- **状态同步**：SSE 主通道 + HTTP 轮询兜底，统一 `PlayerStatus` 快照推送到两个窗口
- **歌词**：解析 LRC 时间轴，按播放进度定位当前行，展示上一行/当前行/下一行与翻译
- **主题**：读取注册表系统主题与强调色，`ThemePalette` 生成配色并自动修正过亮/过暗以保证对比度
- **配置**：`System.Web.Script.Serialization` 读写 UTF-8 JSON，缺字段与越界值自动容错

***

## 已知限制

- 任务栏条是独立的置顶窗口，不是真正的任务栏控件；任务栏自动隐藏/切换显示器时可能有短暂位移
- 多显示器场景固定使用主显示器工作区
- 音频采集仅针对洛雪音乐进程，其他播放器不会产生频谱
- 任务栏条高度跟随任务栏，整体缩放主要作用于宽度与内部元素
- 与洛雪音乐的连接中断超过 5 秒会自动退出（设计行为）

***

## 常见问题

**Q：悬浮窗或音乐条不出现？**
确认洛雪音乐已启动，并在「设置 → 其他 → 开放 API」中开启服务；检查 `http://127.0.0.1:23330/status` 是否可访问。若修改过端口，请在设置页填写正确地址。

**Q：程序启动后很快自动退出？**
说明与洛雪 API 的连接连续失败超过 5 秒。确认洛雪在运行、端口正确，或查看 `%LOCALAPPDATA%\LxMusicFlyout\log.txt`。

**Q：双击桌面图标后没有反应？**
快捷方式已被改写为启动控制条；若控制条已在运行，只会尝试拉起洛雪音乐。可运行 `restore-shortcuts.ps1` 还原。

**Q：歌词和播放进度对不上？**
确认洛雪能正常获取到该歌曲的歌词文件；部分现场版/纯音乐没有时间轴歌词，会退化为无歌词样式。

**Q：关闭歌词后界面变空？**
这是预期行为：关闭歌词会切换到「歌手 + 歌曲名」的紧凑样式。若同时关闭歌曲名，则该区域留白。

**Q：任务栏条被其他窗口遮挡？**
它会在定时器中重新置顶。若被系统 UWP 界面覆盖，可切换一次悬浮窗或重启控制条。

***

## 作者与致谢

- **作者**：Moore
- **AI 协作**：Trae · DeepSeek-V4.1-Flash
- **技术支持**：洛雪音乐 HTTP 控制 API
- 界面风格参考 Fluent Design，灵感来自 FluentFlyout 等社区项目

***

## License

MIT License。可自由使用、修改与分发，请保留作者信息。

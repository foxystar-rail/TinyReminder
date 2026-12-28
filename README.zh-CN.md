[English](README.md) | **简体中文**

# TinyReminder · 自定义壁纸的桌面悬浮倒计时

> 把喜欢的壁纸裁成一块贴在桌面上的倒计时：到点提醒，完成自动记账。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-0C54C2)
![status](https://img.shields.io/badge/status-active-success)

一个轻量的 Windows 桌面小工具：**把倒计时摆在桌面上**，倒计时完成弹出提醒，并在你点下「标记完成」时顺手记一笔账。

---

## 一眼看看

| 大框悬浮条（展开） | 折叠小长条 |
| :---: | :---: |
| <img src="docs/screenshots/01-floating-bar.png" width="290" alt="大框悬浮条"> | <img src="docs/screenshots/02-folded-bar.png" width="290" alt="折叠小长条"> |

| 大框取景（1:1 壁纸） | 小框长条取景（折叠用） |
| :---: | :---: |
| <img src="docs/screenshots/03-crop-big.png" width="300" alt="大框取景"> | <img src="docs/screenshots/04-crop-small.png" width="300" alt="小框长条取景"> |

| 记账本 | 托盘菜单 |
| :---: | :---: |
| <img src="docs/screenshots/05-ledger.png" width="560" alt="记账本"> | <img src="docs/screenshots/06-tray-menu.png" width="210" alt="托盘菜单"> |

*（展示图为英文版界面；本仓库源码当前为中文界面。）*

---

## 功能说明

### 1. 桌面悬浮倒计时

- **置顶圆角悬浮条**：文字直接叠在壁纸上，没有白色文字卡片遮挡；文字带轻微白色柔光，深浅壁纸都能看清。
- **拖动与拉伸**：任意位置按住即可拖动；上 / 下 / 左 / 右四条边与四个角都能拉伸（已按系统 DPI 换算，鼠标 1:1 跟手）。
- **比例锁定**：`1:1 方块`、`4:3 横版`、`3:4 竖版`、`16:9 宽屏`、`9:16 竖屏`、`自由拉伸` 六种可选。
- **自定义壁纸**：选任意图片作为背景，统一转存为原图；每次换图 / 改比例都会从原图重新裁剪出两张图——
  - `background_cropped.png`：大框壁纸（展开时使用）
  - `background_cropped_small.png`：小框长条壁纸（折叠时使用，不压缩原图）
- **可视化双框取景**：在原图上直接拖动白色取景框、拖四角缩放、滚轮缩放原图看细节；「大框」与「小框长条」各自独立保存，含实时大框 / 小框预览、一键居中 / 重置。
- **预设底色**：磨砂白、樱花粉、薄荷绿、浅天蓝、米黄 5 种，不选图片也能直接用。
- **图片白色遮罩**：滑杆调节壁纸上的白色蒙层强度，越低越能看清壁纸，文字仍保持清晰。
- **折叠小长条**：点 `—` 收成 40 DIP 高的简洁长条，只留任务名 + 紧凑倒计时 + 展开按钮；展开 / 折叠状态自动记忆。
- 支持「始终置顶在所有窗口最前」开关。

### 2. 任务与到点提醒

- **两种时间输入，自动补全**：
  - 目标时间：`20:00`、`2026-12-27 20:00`、`今天 08:30`、`明天 08:30`
  - 倒计时时长：`30m`、`2h`、`1天`、`1小时30分钟`，或直接输入纯数字（按分钟算）
  - 两个输入框会同步换算，实时预览对应的目标时间与剩余倒计时；若填写的 `HH:MM` 已过，会自动滚到明天并给出可一键「改回今天」的提示。
- **重复规则**：单次、每天、每周、自定义周期（每隔 N 分钟重复一次）。
- **提醒方式**：弹窗、提示音、系统通知，三项可分别开关。
- **到点弹窗**：置顶显示，可「标记完成」（主按钮）、「延后 5 分钟」「延后 10 分钟」「自定义延后」；`Esc` 仅关闭弹窗。
- **悬浮条快捷操作**：`暂停 / 继续`、`+5分`、`⋯` 菜单（编辑任务…、延后 5 分钟、延后 10 分钟、自定义延后…、标记完成、暂停 / 继续、删除任务）。
- **到点高亮**：临近与到期时任务名、状态变色提示，到期伴随闪烁。
- **休眠 / 解锁补触发**：电脑睡眠唤醒或锁屏解锁后，错过的提醒会补上（幂等去重，逾期超过 60 分钟不再轰炸弹窗）。

### 3. 完成即记账

- 到点提醒弹窗里的「标记完成」，与悬浮条 `⋯` 菜单里的「标记完成」**共用同一套逻辑**：
  1. 先写入 `ledger.json`：任务名快照、开始时间（原定目标时间）、完成时间、本次实际耗时；
  2. 再处置任务：**一次性任务**完成后自动删除；**重复任务**自动推进到下一周期并保留。
- 直接点「删除任务」**不记账**，避免误删被当成完成。
- 同一任务同一周期的记账按 `(TaskId, ScheduledAt)` 幂等去重，不会重复入账。
- **记账本**（托盘菜单 → 记账本…）：
  - 按日期切换：`◀` / `▶` 前一天、后一天、`今天`、日历选择；
  - 搜索式任务筛选：可输入关键字搜索，下拉列表按使用次数从多到少排序；双击任意一行直接筛出同名任务；
  - `起始月` + 月份下拉：从所选月份 1 日起查看至今的全部记录；
  - 表格列：`任务`、`开始时间`、`完成时间`、`完成花的时间`，顶部显示当前筛选下的「共 N 笔」；
  - **导出文本**：把当前筛选结果导出为 `.txt`（UTF-8 BOM、Tab 分隔，可直接粘贴到记事本 / Excel），默认导出当天；首行是标题，末行是「共 N 笔」，文件名如 `记账本_2026-12-27.txt` 或 `记账本_2026-11起.txt`。
- 记账本只做查看、筛选与导出，不改动悬浮窗里的任务；账目只增不删（任务删除后流水仍然保留）。

### 4. 托盘与后台

- 启动后**自动显示悬浮条**；同一时间只允许运行一个实例。
- 单击（左键）托盘图标：把悬浮条拉到最前；右键只弹出菜单，不会把悬浮条拉出来。
- 再次双击程序图标：唤醒已在后台运行的实例并显示悬浮条。
- 托盘菜单：`显示 / 隐藏悬浮条`、`添加任务…`、`记账本…`、`开机自启`、`退出`。
- 悬浮条右上角 `×` 只是隐藏到托盘，不会退出程序。

### 5. 数据保存

所有数据都保存在本机 `%LOCALAPPDATA%\TinyReminder\`，不联网、不上传：

| 文件 | 内容 |
| --- | --- |
| `tasks.json` | 任务列表（目标时间、重复规则、暂停状态等） |
| `settings.json` | 窗口位置 / 尺寸 / 比例 / 壁纸路径 / 取景框 / 折叠状态等 |
| `ledger.json` | 完成记账流水 |
| `background_original.png` | 当前壁纸原图 |
| `background_cropped.png` | 大框裁剪图 |
| `background_cropped_small.png` | 折叠小长条裁剪图 |
| `error.log` | 未捕获异常日志（仅在出错时生成） |

---

## 从源码运行

环境要求：Windows 10 / 11 x64、[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```bash
# 克隆
git clone https://github.com/foxystar-rail/TinyReminder.git
cd TinyReminder

# 运行（开发）
dotnet run -c Release

# 发布单文件（依赖已安装的 .NET 8 桌面运行时，体积约 0.4 MB）
dotnet publish -c Release -o output

# 发布自包含单文件（目标机器无需安装 .NET，压缩后约 68 MB）
dotnet publish -c Release -p:SelfContained=true -p:EnableCompressionInSingleFile=true -o output/selfcontained
```

## 项目结构

```
TinyReminder/
├─ App.xaml / App.xaml.cs        托盘、单实例、开机自启、异常日志、提醒调度
├─ Models/
│  ├─ TaskItem.cs                任务模型（绝对时间戳 TargetAt、重复规则、状态与倒计时文案）
│  ├─ AppSettings.cs             设置模型（尺寸、比例、壁纸、大 / 小取景框、折叠状态）
│  └─ LedgerEntry.cs             账目模型（任务名快照、开始 / 完成时间、耗时）
├─ Services/
│  ├─ TimeParser.cs              目标时间 / 倒计时解析与格式化
│  ├─ TaskStore.cs               tasks.json / settings.json 读写
│  ├─ LedgerStore.cs             ledger.json 读写（按 TaskId + ScheduledAt 幂等去重）
│  ├─ ReminderEngine.cs          每秒到期检查、重复推进、延后 / 暂停 / 完成、补触发
│  ├─ SoundService.cs            提示音
│  └─ ImageCropService.cs        原图转存、大框 / 小框取景裁剪
├─ Views/
│  ├─ FloatingBar.xaml(.cs)      悬浮条：拖动、拉伸、折叠、任务切换、壁纸展示
│  ├─ BackgroundWindow.xaml(.cs) 背景与外观：预设、比例、选图、可视化双框取景
│  ├─ TaskEditorWindow.xaml(.cs) 添加 / 编辑任务（时间与倒计时双向换算）
│  ├─ ReminderPopup.xaml(.cs)    到点提醒弹窗
│  ├─ LedgerWindow.xaml(.cs)     记账本：日期 / 起始月 / 任务筛选 / 导出文本
│  ├─ SnoozeWindow.xaml(.cs)     自定义延后
│  └─ PauseLabelConverter.cs     暂停 / 继续按钮文案
├─ Assets/                       应用图标
└─ docs/screenshots/             展示截图
```

---

## 说明

- 这是一个自用的轻量桌面小工具，专注于倒计时、到点提醒和完成记账。
- 目前仅提供源码构建方式；后续如发布可执行文件会放在 Releases。

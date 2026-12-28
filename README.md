**English** | [简体中文](README.zh-CN.md)

# TinyReminder · Customizable Wallpaper Floating Countdown

> Turn your favorite wallpaper into a floating countdown that sits on your Windows desktop — reminds you when it's time, and logs a ledger entry when you're done.

![platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-0C54C2)
![status](https://img.shields.io/badge/status-active-success)

A lightweight Windows desktop widget: **puts your countdown front and center on the desktop**, pops up a reminder when the countdown finishes, and logs a ledger entry when you hit **Mark Done**.

---

## At a Glance

| Floating bar (expanded) | Folded mini bar |
| :---: | :---: |
| <img src="docs/screenshots/01-floating-bar.png" width="290" alt="Expanded floating bar"> | <img src="docs/screenshots/02-folded-bar.png" width="290" alt="Folded mini bar"> |

| Big-frame crop (1:1 wallpaper) | Small-frame crop (for folded bar) |
| :---: | :---: |
| <img src="docs/screenshots/03-crop-big.png" width="300" alt="Big-frame crop editor"> | <img src="docs/screenshots/04-crop-small.png" width="300" alt="Small-frame crop editor"> |

| Ledger | Tray menu |
| :---: | :---: |
| <img src="docs/screenshots/05-ledger.png" width="560" alt="Ledger window"> | <img src="docs/screenshots/06-tray-menu.png" width="210" alt="Tray menu"> |

*(Screenshots are from an English UI build; the source code in this repository currently ships a Chinese UI.)*

---

## Features

### 1. Desktop Floating Countdown

- **Always-on-top rounded bar**: text sits directly on the wallpaper — no white card behind it; a subtle white glow keeps text readable on both light and dark images.
- **Drag & resize**: drag from anywhere on the bar; resize from all four edges and four corners (DPI-aware, so the cursor tracks 1:1).
- **Aspect ratio lock**: `1:1`, `4:3`, `3:4`, `16:9`, `9:16`, or `Free resize`.
- **Custom wallpaper**: pick any image as the background; the original is stored once, and two crops are generated from it whenever the image or ratio changes:
  - `background_cropped.png` — big-frame wallpaper (used when expanded)
  - `background_cropped_small.png` — small-frame wallpaper (used when folded, no squashing of the original image)
- **Visual dual-frame crop editor**: drag the white crop box on the original image, resize it from the corner handles, and scroll to zoom the original for detail. The **Big frame** and **Small frame** are saved independently, each with a live preview, plus one-click Center / Reset buttons.
- **5 preset backgrounds**: Frost White, Sakura Pink, Mint Green, Sky Blue, Cream — usable without picking an image.
- **White overlay slider**: controls a white tint over the wallpaper; lower means a clearer view of the image while text stays readable.
- **Folded mini bar**: click `—` to collapse into a compact 40-DIP-tall bar showing only the task name, a compact countdown and the expand button; the expanded/folded state is remembered.
- Optional **Always on top of all windows** toggle.

### 2. Tasks & Due Reminders

- **Two ways to set the time, auto-synced**:
  - Target time: `20:00`, `2026-12-27 20:00`, `today 08:30`, `tomorrow 08:30`
  - Countdown duration: `30m`, `2h`, `1d`, `1h30m`, or a plain number (treated as minutes)
  - Both fields convert into each other with a live preview of the target time and remaining countdown. If an `HH:MM` time has already passed today, it rolls over to tomorrow and offers a one-click "switch back to today" hint.
- **Repeat rules**: once, daily, weekly, or a custom interval (every N minutes).
- **Reminder channels**: popup, sound, and system notification — each can be toggled independently.
- **Due popup**: always on top, with **Mark Done** as the primary action, plus Snooze 5 min / Snooze 10 min / Custom snooze; `Esc` only closes the popup.
- **Floating bar quick actions**: `Pause / Resume`, `+5 min`, and a `⋯` menu (Edit task…, Snooze 5 min, Snooze 10 min, Custom snooze…, Mark Done, Pause / Resume, Delete task).
- **Due highlighting**: task name and status change color when a task is due soon or overdue, and flash when it hits zero.
- **Sleep / unlock catch-up**: reminders missed while the PC was asleep or locked are fired after resume/unlock, with idempotent deduplication (overdue by more than 60 minutes skips the popup to avoid a spam burst).

### 3. Finish & Auto Ledger

- **Mark Done** in the due popup and **Mark Done** in the floating bar's `⋯` menu share the exact same flow:
  1. Write to `ledger.json` first: task name snapshot, start time (the scheduled target time), completion time, and actual time spent.
  2. Then handle the task: a **one-time task** is deleted after completion; a **repeating task** advances to its next cycle and stays.
- Clicking **Delete task** does **not** create a ledger entry, so accidental deletions never look like completed work.
- Ledger entries are deduplicated per task cycle by `(TaskId, ScheduledAt)` — no double entries.
- **Ledger window** (Tray menu → Ledger…):
  - Date navigation: `◀` / `▶` previous/next day, `Today`, and a date picker.
  - Searchable task filter: type a keyword to filter, the dropdown is sorted by usage count (most used first), and double-clicking any row filters to that task name.
  - **Start month** + month dropdown: view everything from the 1st of the chosen month through today.
  - Columns: `Task`, `Started`, `Completed`, `Time spent`; an `N entries` count reflects the current filter.
  - **Export text**: exports the current filtered result as a `.txt` file (UTF-8 with BOM, tab-separated — paste straight into Notepad or Excel). Defaults to the current day; the first line is a title and the last line is `N entries`. File names look like `ledger_2026-12-27.txt` or `ledger_from_2026-11.txt`.
- The ledger window only views, filters, and exports — it never touches tasks in the floating bar; ledger entries are append-only (they remain even after a task is deleted).

### 4. Tray & Background Behavior

- The floating bar is **shown automatically on launch**; only one instance can run at a time.
- **Left-click** the tray icon to bring the floating bar to the front; **right-click** only opens the menu and does not pull the bar out.
- Launching the exe again while it is already running wakes the existing instance and shows the bar.
- Tray menu: `Show / Hide floating bar`, `Add task…`, `Ledger…`, `Start with Windows`, `Exit`.
- The `×` button on the bar only hides it to the tray — it does not quit the app.

### 5. Data Storage

Everything stays local under `%LOCALAPPDATA%\TinyReminder\` — no network, no uploads:

| File | Contents |
| --- | --- |
| `tasks.json` | Task list (target time, repeat rule, pause state, etc.) |
| `settings.json` | Window position / size / aspect ratio / wallpaper path / crop frames / folded state |
| `ledger.json` | Completed-task ledger entries |
| `background_original.png` | Original wallpaper image |
| `background_cropped.png` | Big-frame crop |
| `background_cropped_small.png` | Small-frame crop for the folded bar |
| `error.log` | Unhandled exception log (only created when an error occurs) |

---

## Build from Source

Requirements: Windows 10 / 11 x64 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
# Clone
git clone https://github.com/foxystar-rail/TinyReminder.git
cd TinyReminder

# Run (development)
dotnet run -c Release

# Publish single-file exe (requires the .NET 8 Desktop Runtime on the target machine, ~0.4 MB)
dotnet publish -c Release -o output

# Publish self-contained single-file exe (no .NET install needed on the target, ~68 MB compressed)
dotnet publish -c Release -p:SelfContained=true -p:EnableCompressionInSingleFile=true -o output/selfcontained
```

## Project Structure

```
TinyReminder/
├─ App.xaml / App.xaml.cs        Tray icon, single instance, auto-start, error logging, reminder scheduling
├─ Models/
│  ├─ TaskItem.cs                Task model (absolute TargetAt timestamp, repeat rule, status & countdown text)
│  ├─ AppSettings.cs             Settings model (size, ratio, wallpaper, big/small crop frames, folded state)
│  └─ LedgerEntry.cs             Ledger model (task name snapshot, start / completion time, elapsed time)
├─ Services/
│  ├─ TimeParser.cs              Target-time / duration parsing and formatting
│  ├─ TaskStore.cs               tasks.json / settings.json persistence
│  ├─ LedgerStore.cs             ledger.json persistence (idempotent per TaskId + ScheduledAt)
│  ├─ ReminderEngine.cs          Per-second due checks, repeat rollover, snooze / pause / complete, catch-up
│  ├─ SoundService.cs            Reminder sound
│  └─ ImageCropService.cs        Original-image import, big / small frame cropping
├─ Views/
│  ├─ FloatingBar.xaml(.cs)      Floating bar: drag, resize, fold, task switching, wallpaper display
│  ├─ BackgroundWindow.xaml(.cs) Background & appearance: presets, ratio, image picker, dual-frame crop editor
│  ├─ TaskEditorWindow.xaml(.cs) Add / edit task (target time and duration auto-conversion)
│  ├─ ReminderPopup.xaml(.cs)    Due reminder popup
│  ├─ LedgerWindow.xaml(.cs)     Ledger: date / start month / task filter / text export
│  ├─ SnoozeWindow.xaml(.cs)     Custom snooze dialog
│  └─ PauseLabelConverter.cs     Pause / Resume button label converter
├─ Assets/                       App icon
└─ docs/screenshots/             Showcase screenshots
```

---

## Notes

- This is a personal, lightweight desktop widget focused on countdowns, due reminders, and a completion ledger.
- Only source builds are provided for now; prebuilt executables may be published to Releases in the future.

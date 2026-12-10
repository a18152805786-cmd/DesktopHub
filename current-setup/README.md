# Current setup — the copy in daily use

Snapshot taken on 2026-12-10 from the DesktopHub that is actually running on the
maintainer's PC. Nothing here was anonymised: paths, desktop item names and
display labels are the real ones.

## What is running

| | |
|---|---|
| Executable | `Code\Desktop Frames\bin\Release\net8.0-windows7.0\Desktop Frames.exe` |
| File version | 2.7.8.358 (Release, net8.0-windows7.0) |
| Built | 2026-09-25 12:30, from commit `441b883` (current `main`) |
| Runtime | framework-dependent: needs the .NET 8 Desktop Runtime (x64) |

The ready-to-run build, with this profile already in place, is attached to the
GitHub release `desktophub-2026.12.10` as `DesktopHub-2.7.8.358-in-use-20261210.zip`.

## Why this folder exists

Until now the repository held only the source. A fresh build starts with an
empty profile: no groups, no auto-organize rules, no layout. The copy in daily
use has been tuned since August, and none of that was in the repository. The
files below are that profile.

## Files

```text
current-setup\
├─ ProfileOptions.json                    next to the exe: active profile = Default
├─ Profiles\Default\
│  ├─ options.json                        all settings (auto-organize on, SpotSearch Ctrl+Tab, ...)
│  ├─ auto_organize.json                  7 rules: documents, PPT, PDF, spreadsheets, images, archives, installers
│  ├─ frames.json                         empty: no classic frames are used, only native desktop groups
│  ├─ native-desktop-layout-metadata.json which desktop item belongs to which group (127 items)
│  ├─ native-desktop-display-schemes.json one layout per display, switched automatically
│  ├─ native-desktop-group-anchors.2560x1600@144.json   laptop screen (150%)
│  ├─ native-desktop-group-anchors.2560x1440@96.json    home monitor (100%)
│  └─ native-desktop-group-anchors.before-display-schemes.json   backup from 2026-09-24, before per-display layouts
└─ runtime-audit\                         reports the running app wrote next to the exe (latest 2026-12-03)
```

Groups in use: 科研 · 学习 (`RESEARCH_STUDY`), 办公 · 文档 (`OFFICE_DOCUMENTS`),
AI · 开发 (`AI_DEV`), 日常工具 (`DAILY_TOOLS`), 游戏 (`GAMES`),
系统 · 临时 (`SYSTEM_TEMP`), 待整理 (`UNASSIGNED`).

## Restoring this setup on a build

1. Exit DesktopHub from the tray icon.
2. Copy `ProfileOptions.json` and the `Profiles` folder into the folder that
   holds `Desktop Frames.exe`, replacing what is there.
3. Start DesktopHub again, then right-click a group header and choose
   "刷新桌面布局".

The paths in `auto_organize.json` and `native-desktop-layout-metadata.json` point
at `C:\Users\71966\Desktop`. On another account or PC, edit them first, or the
rules and group assignments will not match anything.

## Refreshing this snapshot

```powershell
$bin = 'Code\Desktop Frames\bin\Release\net8.0-windows7.0'
Copy-Item "$bin\ProfileOptions.json" current-setup\ -Force
Copy-Item "$bin\Profiles\Default\*.json" current-setup\Profiles\Default\ -Force
Copy-Item "$bin\audit\*" current-setup\runtime-audit\ -Force
```

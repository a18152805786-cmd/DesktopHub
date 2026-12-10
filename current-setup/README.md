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

Until 2026-12-10 the repository held only the source. A build from it starts
with an empty profile, and an empty profile looks like plain Desktop Frames:
a "新建框" frame and a Startup Tips note, no desktop groups (their headers are
restored at start-up from `audit\ui-phase5-5-layout-plan.json`, which a fresh
build does not have), auto-organize off. That is what the friend's install kit
shipped on 2026-12-05, which is why it looked nothing like the copy in use.

Since then a Release or Debug build copies this folder next to the exe
(`SeedCurrentSetup` in `Desktop Frames.csproj`): `ProfileOptions.json`,
`Profiles\`, and `runtime-audit\` as `audit\`. It only does so when the output
has no `Profiles\Default\options.json` yet, so rebuilding over a profile that
is in use never overwrites it.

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
at `C:\Users\71966\Desktop`. On another account or PC, replace them with that
desktop's path first (the install kit does this during install), or the rules
and group assignments will not match anything. The saved layout plan will not
match another desktop either; DesktopHub then lays the groups out again for
the desktop it finds.

## Refreshing this snapshot

```powershell
$bin = 'Code\Desktop Frames\bin\Release\net8.0-windows7.0'
Copy-Item "$bin\ProfileOptions.json" current-setup\ -Force
Copy-Item "$bin\Profiles\Default\*.json" current-setup\Profiles\Default\ -Force
Copy-Item "$bin\audit\*" current-setup\runtime-audit\ -Force
```

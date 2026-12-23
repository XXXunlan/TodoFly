# TodoFly

[简体中文](README.md) · **English**

A Windows 11 tray flyout for Todoist. Press **Ctrl + Alt + J** to check today’s plans, finish a task or jot down a new one. The current app interface is in Simplified Chinese.

[Download the installer](https://github.com/XXXunlan/TodoFly/releases/latest/download/TodoFly-Setup.exe) · [Releases](https://github.com/XXXunlan/TodoFly/releases) · [Tests](TESTING.md) · [GPL-3.0-only](LICENSE)

**[New in 1.6.0](https://github.com/XXXunlan/TodoFly/releases/tag/v1.6.0)** · Scroll past the end of the list to see later tasks, group your agenda by calendar week, and edit titles and notes in the flyout. Settings save automatically. Task edits sync when you click **保存修改** (Save changes).

<p>
  <img src="docs/light.png" width="318" alt="Light task list">
  <img src="docs/completion.gif" width="335" alt="Completing a task in dark mode">
</p>

**You have six seconds to undo a check-off.** The row folds away and a countdown appears above the input field. Click 撤销 or press Ctrl + Z to restore it. TodoFly waits until the countdown expires before sending the completion to Todoist, so you can undo recurring tasks too. The timer continues while the panel is closed. Undo works newest first, including when Windows animations are off.

## Install

Local date detection is on by default. On sync it can write dates to existing undated Todoist tasks. See the rules below.

1. Run `TodoFly-Setup.exe` on Windows 11 x64. The unsigned per-user installer includes the .NET 10 runtime and enables launch at sign-in on first install. Run the new installer over an existing installation to keep your account and preferences.
2. Copy your [personal API token](https://www.todoist.com/help/todoist/integrations/find-your-api-token-Jpzx9IIlB) from Todoist Settings › Integrations › Developer. Paste it into the connection window and click 验证并连接. Keep the token out of issues and screenshots.
3. If the tray icon is hidden, turn on TodoFly in Windows Settings › Personalization › Taskbar › Other system tray icons.

| Action | Result |
| --- | --- |
| Click the icon or press Ctrl + Alt + J | Toggle the flyout. Press Esc or click outside to dismiss it. |
| Click a circle | Complete a task after the six-second undo window. Todoist schedules the next occurrence of recurring tasks. |
| Click 无日期 in the header | Show three undated tasks at the top. Expand to see all or click the header button again to hide them. The app remembers this choice. |
| Click a title | Edit the task, date, time or priority, or open it in Todoist. Permanent deletion requires a second click. |
| Type in the bottom field and press Enter | Quick Add using the language configured in Todoist. Try “Read chapter 3 tomorrow at 9am p2”. |
| Press F5 | Sync now. |
| Right-click the tray icon | Open settings. 常规 covers appearance, sync, shortcuts and startup. 任务 controls filters and date detection. 插件 manages mounted plugins. 账户 contains account actions, updates and exit. Changes are saved automatically. |

The default view covers overdue items, today, tomorrow and the rest of the next seven days. Timed tasks become overdue when their time passes. All-day tasks become overdue the next day. The app uses the scheduled date first and the deadline as a fallback. Editing the date changes the schedule only.

### Browse the agenda

Right-click the tray icon and open **设置 › 任务** (Settings › Tasks). To see the rest of this week's assignments on one card, set **显示范围** (Range) to **截至本周日** (Through Sunday) and **日期分组** (Grouping) to **按周 · 周一至周日** (Monday through Sunday). Overdue tasks stay separate. Use the project filter to narrow the list to one course.

- **显示范围** sets the initial date range. Choose this Sunday, next Sunday, the end of the month, all dates or a custom 1–365 days starting tomorrow.
- **日期分组** groups tasks by week (Monday through Sunday), day or month. The default **近期优先** separates today and tomorrow and groups later tasks in seven-day intervals. Project and priority filters still apply.
- **Keep scrolling at the bottom**. A light scroll springs back. About three consecutive wheel notches reveal the next period with tasks, skipping empty weeks or months. Reopen the flyout to restore the saved range. The current-panel badge follows the expanded list.
- Rows show the weekday, date and time. Hover over a title or open its details to see the project. Enable **列表显示项目名称** to show projects in the list.

<img src="docs/agenda-pull.gif" width="318" alt="A light scroll springs back, then continued scrolling reveals later tasks"> <img src="docs/agenda.png" width="318" alt="Calendar weeks with the next week expanded">

### Edit a task

Click a task to open its details. Titles wrap automatically. Notes expand up to six lines and scroll within the field after that. Click **保存修改** (Save changes) to sync edits to Todoist, or go back to discard them. To make titles and notes read-only, turn off **设置 › 任务 › 详情页允许修改任务内容**.

<img src="docs/editor-focus.png" width="318" alt="Editing multiline notes in light mode"> <img src="docs/edit.png" width="318" alt="Task details in dark mode">

### Tray badge

Right-click the tray icon and choose a badge scope under **常规 › 托盘计数范围**. The count updates immediately. Hover over the icon for the scope and exact count. The icon shows a check mark at zero or when numbers are disabled, and 99+ above 99.

| Badge scope | Open tasks counted |
| --- | --- |
| 今天及逾期 (default) | Today and overdue, with project and priority filters |
| 仅今天 | Today only, including tasks whose time has passed today, with the same filters |
| 当前面板 | All tasks in the filtered panel, including collapsed items and undated tasks when enabled |
| 全部有日期任务 | All tasks with a scheduled date or deadline across the account, regardless of filters |
| 全部未完成任务 | All open tasks across the account, including undated tasks, regardless of filters |

## Local date detection

Type `Reading group 12.17 20:00` to preview the detected time. Todoist Quick Add gets the original input first. On sync, TodoFly checks titles of tasks with neither a scheduled date nor a deadline, including tasks created in other clients. It writes only the detected date and time.

- Supported forms include `12.17`, `12/17`, `12月17号`, `2026-12-17`, `下午三点半` and `20:00`. Month comes first. When the year is omitted, the app uses the creation year and rolls forward a year if the date is more than seven days before creation.
- Chinese relative phrases such as 明天 and 下周一 are anchored to the local creation date and only used for recently created tasks, up to two calendar days old. The parser skips multiple dates, common prices, versions, URLs and invalid dates. Bare numbers like `12.17` are interpreted as dates and can be ambiguous.
- Each sync fills up to ten dates. Once TodoFly has observed a date, clearing it suppresses re-detection for the same title while the local cache is retained.
- To turn off local detection, disable **自动补全日期** under **设置 › 任务**. The change takes effect immediately. No third-party language model receives your tasks.

## Plugins

TodoFly loads plugins from `%LOCALAPPDATA%\TodoFly\plugins\<plugin-id>\`. Plugins can add task actions and trigger external syncs during manual refresh. Only install plugins from sources you trust.

- **Install & uninstall**: Open 设置 › 插件 and choose 加载插件 (选择 plugin.json)…, or place a folder containing `plugin.json` and its `.dll` entry into the plugins directory. Click 卸载 on a plugin card to unload and delete it cleanly.
- **One-click THU-Homework linking**: After loading the [THU-Homework](https://github.com/XXXunlan/THU-Homework) 0.7.0+ Edge extension, click **一键联动 TodoFly** in the extension (launches the `todofly://link?ext=...` confirmation view) or open 设置 › 插件 › 联动清华作业清单…. On confirmation, TodoFly downloads the plugin and native host from GitHub Releases, verifies SHA-256 against `SHA256SUMS.txt`, registers Native Messaging for the current user, and can find or create the private `课程作业` project automatically.
- **Instant toggle**: Turning a plugin off hides its row and detail action buttons and restores the default priority indicator immediately without restarting TodoFly.
- **Isolation & safety**: Plugins load from memory into a collectible `AssemblyLoadContext` (never locking files on disk), runtime errors are isolated per plugin, and action links use HTTPS by default. The THU Homework adapter can also open a Tyche OJ task over HTTP. TodoFly checks the exact server, port, path and two numeric IDs.
- **SDK**: Plugin contracts live in `sdk/TodoFly.Plugins` (installed alongside TodoFly at `%LOCALAPPDATA%\Programs\TodoFly\sdk\TodoFly.Plugins.dll`). Implement `ITodoFlyPlugin` to decorate matching tasks or hook into manual refresh (↻ / F5).

<details>
<summary>Undated tasks, date preview and settings</summary>

<img src="docs/undated.png" width="318" alt="Undated tasks"> <img src="docs/date-preview.png" width="318" alt="Date preview">
<img src="docs/settings.png" width="318" alt="General settings"> <img src="docs/agenda-settings.png" width="318" alt="Weekly grouping settings">

</details>

## Privacy and updates

TodoFly connects directly to [Todoist API v1](https://developer.todoist.com/api/v1/). Incremental sync runs every 60 seconds by default, with an on-demand refresh when opening the flyout. Windows DPAPI protects the token, cache, pending completions and preferences under `%LOCALAPPDATA%\TodoFly`. After an interrupted shutdown, the app checks pending completions against the next sync before submitting them. Failed completions return to the list. If a new task is unconfirmed, refresh before resubmitting.

Use 设置 › 账户 › 断开连接 to clear the local account and cache. Run a newer installer to update in place. Uninstall from Windows Settings › Apps › Installed apps. Removing the app does not delete your cloud tasks.

## Build

Use Windows 11 x64, the .NET 10 SDK and PowerShell 7. The app uses C#, WPF, DWM and the Windows notification area. Setup uses the .NET Framework compiler included with Windows.

```powershell
git clone https://github.com/XXXunlan/TodoFly.git
cd TodoFly
dotnet build src -c Release
dotnet run --project tests -c Release
.\build.ps1
```

The installer is written to `artifacts\TodoFly-Setup.exe`. The standalone build is in `artifacts\release\`. See [TESTING.md](TESTING.md) for the test commands, artwork and preview generation.

## Repository history

On December 21, 2026, we consolidated the Git history into a single initial commit based on v1.3.2. We updated the documentation and source archive only. The application code, build scripts and published installer are unchanged. Copies obtained under the MIT license remain available for use under those terms.

## License

Copyright © 2026 Xunlan

Starting with v1.3.2, TodoFly is licensed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`). You may use, modify and redistribute TodoFly under those terms. TodoFly comes without warranty.

Each [release](https://github.com/XXXunlan/TodoFly/releases) includes the corresponding source and build scripts. When distributing binaries, provide the corresponding source as described in GPL section 6 and retain the license, copyright and third-party notices. The bundled .NET components retain their own licenses, listed in `ThirdPartyNotices.txt`.

TodoFly is an independent client, unaffiliated with Doist.

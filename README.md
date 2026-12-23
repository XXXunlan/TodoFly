# TodoFly

**简体中文** · [English](README.en.md)

Windows 11 上的轻量 Todoist 托盘组件。按 **Ctrl + Alt + J** 看一眼今天的安排，勾掉完成的任务，或顺手记下下一件事。

[下载安装包](https://github.com/XXXunlan/TodoFly/releases/latest/download/TodoFly-Setup.exe) · [更新记录](https://github.com/XXXunlan/TodoFly/releases) · [测试说明](TESTING.md) · [GPL-3.0-only](LICENSE)

<p>
  <img src="docs/light.png" width="318" alt="浅色任务列表">
  <img src="docs/completion.gif" width="335" alt="深色模式下的勾选动画">
</p>

**勾选后有 6 秒可以撤销。** 任务行先收起，面板底部会显示倒计时。点击「撤销」或按 Ctrl + Z 即可恢复。倒计时结束后，组件才把完成操作提交给 Todoist。关闭面板不影响倒计时，连续完成的任务可以从最近一项开始依次撤销。Windows 关闭动画时仍可撤销。

## 开始使用

默认开启本地日期识别，同步时会为已有的无日期任务补日期并写回 Todoist。规则和关闭方式见下文。

1. 在 Windows 11 x64 上运行 `TodoFly-Setup.exe`。安装包自带 .NET 10 运行时，按当前用户安装，默认登录时启动。本地编译的安装包未签名。
2. 从 Todoist「设置 › 集成 › 开发者」复制[个人 API Token](https://www.todoist.com/help/todoist/integrations/find-your-api-token-Jpzx9IIlB)，在组件的连接窗口中验证。请勿将 Token 发到 Issue 或截图中。
3. 如果图标藏在折叠区，打开 Windows「设置 › 个性化 › 任务栏 › 其他系统托盘图标」，开启 TodoFly。

| 操作 | 效果 |
| --- | --- |
| 单击托盘图标或按 Ctrl + Alt + J | 展开或收起。按 Esc 或点击外部也可收起 |
| 点击任务左侧圆圈 | 收起任务，6 秒后提交。重复任务由 Todoist 安排下一次 |
| 点击右上角「无日期」 | 在顶部显示前 3 项，可以展开查看全部。再点一次隐藏，组件会记住这一选择 |
| 点击标题 | 查看详情，修改日期、本地时间和优先级、永久删除任务（需二次点击确认），或在 Todoist 中打开 |
| 底部输入框按 Enter | 快速添加。试试「明天 9 点开会 p2」，解析语言取决于 Todoist 账户设置 |
| F5 或刷新按钮 | 立即同步 |
| 右键单击图标 | 打开设置，可更改快捷键、主题、排序、显示范围、筛选条件和自启动，也可退出 |

默认显示已逾期、今天、明天及未来七天内的其他任务。无日期任务默认隐藏。

右键单击托盘图标，在「常规 › 托盘计数范围」选择统计方式，点击「保存设置」立即生效。将鼠标悬停在图标上可以查看统计范围和准确数量。零项或关闭「托盘显示任务数量」时显示对勾，超过 99 项时显示 99+。

| 托盘计数范围 | 统计哪些未完成任务 |
| --- | --- |
| 今天及逾期（默认） | 符合项目和优先级筛选的今天及逾期任务 |
| 仅今天 | 同样应用筛选，包含今天已过时间的任务，排除昨天及更早的任务 |
| 当前面板 | 跟随日期范围、项目、优先级和无日期开关，包含折叠项 |
| 全部有日期任务 | 整个账户中有安排日期或最终期限的任务，忽略面板筛选 |
| 全部未完成任务 | 整个账户的未完成任务，包含无日期任务，忽略面板筛选 |

程序按本机时区处理跨日。具体时间已过的任务归入逾期，全天任务到次日才算逾期。优先使用安排日期 `due`，只有最终期限 `deadline` 时按期限显示。详情页只修改安排日期，复杂的重复规则可在 Todoist 中编辑。

## 日期识别

输入「读书会 12.17 晚上 8 点」时，输入框会预览 `12/17 20:00`。Todoist 的快速添加会先处理原文。同步时，组件再检查没有安排日期和最终期限的任务标题，包括其他客户端创建的任务。它只补写日期和时间，保留原标题、项目与优先级。

- 支持 `12.17`、`12/17`、`12月17号`、`2026-12-17` 以及 `下午三点半`、`20:00` 等时间写法。日期省略年份时，以任务创建年份为准。月日比创建日早超过 7 天时顺延到下一年。
- 「明天」「下周一」等相对日期只用于最近两天创建的任务，以本机时区下的创建日为基准。多个日期、常见价格、版本号、网址和无效日期会跳过。数字写法仍可能有歧义，例如单独写 `12.17` 会按日期理解。
- 每轮最多补全 10 条。组件见过某个日期后，如果你清除日期且标题不变，本机不会反复补回。此记录保存在加密缓存中。
- 选择「设置 › 任务 › 自动补全日期」可以关闭本地识别。组件不会把任务交给第三方模型。

## 插件扩展

TodoFly 支持通过独立插件目录（`%LOCALAPPDATA%\TodoFly\plugins\<插件ID>\`）动态挂载扩展功能，仅影响本机界面展示，不会修改云端任务或向云端写入额外备注。

- **安装与卸载**：在「设置 › 插件」点击「加载插件 (选择 plugin.json)…」，或直接将包含 `plugin.json` 与入口 `.dll` 的文件夹放入插件目录；点击插件卡片右下角「卸载」即可立即卸载并清理本机插件目录。
- **一键联动清华作业清单**：安装 [THU-Homework](https://github.com/XXXunlan/THU-Homework) 0.7.0+ Edge 扩展后，直接点击扩展页的「一键联动 TodoFly」（通过 `todofly://link?ext=...` 唤起确认页），或在「设置 › 插件 › 联动清华作业清单…」中选择扩展目录。确认后 TodoFly 会从 GitHub Release 下载并严格校验 SHA-256，自动安装插件与本机桥接程序，并可自动查找或新建私人项目「课程作业」。
- **即时开关**：关闭插件开关后，任务行与详情页的扩展按钮立即隐藏并恢复默认优先级标识，无需重启 TodoFly。
- **安全与隔离**：插件通过可回收的 `AssemblyLoadContext` 从内存加载（不锁定磁盘文件），异常不会影响主程序；插件跳转默认只允许 HTTPS。清华作业插件可额外打开 Tyche OJ 的 HTTP 作业页，主程序严格校验固定地址、端口、路径和两个数字编号。
- **开发接口**：公共接口定义在 `sdk/TodoFly.Plugins`（安装版位于 `%LOCALAPPDATA%\Programs\TodoFly\sdk\TodoFly.Plugins.dll`），实现 `ITodoFlyPlugin` 即可按任务自定义隐藏优先级、行内快捷按钮、详情页跳转入口以及手动刷新（↻ / F5）联动钩子。

<details>
<summary>查看无日期面板、日期预览和设置</summary>

<img src="docs/undated.png" width="318" alt="展开无日期任务"> <img src="docs/date-preview.png" width="318" alt="识别日期和时间">
<img src="docs/settings.png" width="318" alt="常规设置"> <img src="docs/rules.png" width="318" alt="任务规则">

</details>

## 数据与更新

TodoFly 直接调用 [Todoist API v1](https://developer.todoist.com/api/v1/)，默认每 60 秒增量同步，展开时按需刷新。断网时保留缓存。待撤销的完成操作会加密保存在本机，若程序意外退出，会在重新连接时核对后继续。若提交失败，任务会恢复到列表。若添加结果未确认，请先刷新核对以免重复创建。

程序用当前 Windows 用户的 DPAPI 加密授权、缓存、同步游标及偏好，保存在 `%LOCALAPPDATA%\TodoFly`。选择「设置 › 账户 › 断开连接」会清除本地授权和缓存。

再次运行新版安装包即可更新，默认保留原有账户、设置及自启动选择。Windows「设置 › 应用 › 已安装的应用」中可卸载 TodoFly，并清除本地数据。卸载不会删除云端任务。

## 本地构建

使用 Windows 11 x64、.NET 10 SDK 和 PowerShell 7。项目采用 C#、WPF、Windows 通知区域和 DWM。安装器使用系统的 .NET Framework C# 编译器。

```powershell
git clone https://github.com/XXXunlan/TodoFly.git
cd TodoFly
dotnet build src -c Release
dotnet run --project tests -c Release
.\build.ps1
```

安装包位于 `artifacts\TodoFly-Setup.exe`，独立运行版位于 `artifacts\release\`。测试、图标与预览生成见 [TESTING.md](TESTING.md)。

## 仓库历史

2026 年 12 月 21 日，我们将 Git 历史整理为一个初始提交，以 v1.3.2 为起点。此次整理只更新了说明文档和源码压缩包，应用代码、构建脚本和已发布的安装包均未改变。此前按 MIT 许可获得的副本仍可按原条款使用。

## 许可证

Copyright © 2026 Xunlan

自 v1.3.2 起，TodoFly 采用 [GNU 通用公共许可证第 3 版](LICENSE)（仅限第 3 版，`GPL-3.0-only`）。你可以按许可证条款使用、修改和再分发本软件。本软件不提供担保。

每个[发布版本](https://github.com/XXXunlan/TodoFly/releases)均提供对应源码和构建脚本。再分发二进制文件时，请按 GPL 第 6 条提供对应源码，并保留许可证、版权和第三方声明。随附的 .NET 组件适用各自的许可，详见 `ThirdPartyNotices.txt`。

TodoFly 是独立的开源客户端，与 Doist 无隶属关系。

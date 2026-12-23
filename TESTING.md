# TodoFly 测试

请在 Windows 11 x64 上，从仓库根目录执行。若机器上正在运行 TodoFly，窗口测试仍会使用自己的临时数据目录和模拟 HTTP 响应。

| 命令 | 范围 |
| --- | --- |
| `dotnet run --project tests -c Release` | 100+ 项离线测试，覆盖托盘计数、旧设置兼容、标题日期识别、时区/跨日/排序/筛选、DPAPI 缓存、网络异常、限流、命令确认、72 种坐标组合，以及插件挂载、URL 安全校验、异常隔离、即时启停与无锁卸载 |
| `dotnet run --project tests -c Release -- --ui` | 创建真实 WPF 窗口和临时托盘图标。用模拟数据测试主题、尺寸、添加、编辑、只读开关、6 秒撤销、无日期状态记忆、光标位置、日期预览、重复点击、失败恢复、Esc 和焦点切换 |
| `dotnet run --project tests -c Release -- --ui --editor` | 单独检查浅色编辑器的占位文字、光标对齐、长标题换行、多行备注滚动、焦点切换及返回时不提交。深色与模拟同步检查包含在完整的 `--ui` 测试中。 |
| `dotnet run --project tests -c Release -- --ui --agenda` | 在隔离窗口中验证设置自动保存、无效快捷键和写入失败回退、星期和日期的文字对比度、自定义天数校验、七天范围、轻滚回弹、连续滚动延伸、反向取消、惯性保护、自然周、跳过空周、托盘联动及滚动位置。加上 `--preview` 可在 `artifacts/pull` 导出 60 帧动效预览。 |
| `dotnet run --project tests -c Release -- --ui-plugins` | 在隔离数据目录挂载插件，验证任务行右侧独立提交按钮、隐藏默认 P3 标识、清华插件的 OJ 行按钮与详情按钮打开同一作业、普通手动任务不受影响、详情页跳转按钮、设置页「插件」即时开关与截图渲染 |
| `dotnet run --project tests -c Release -- --ui --timer` | 在界面测试后额外等待 63 秒，验证后台增量同步 |
| `dotnet run --project tests -c Release -- --ui --preview` | 将隔离窗口直接渲染为 PNG 序列，保存在 `artifacts/sequence`。窗口截图在 `artifacts` 目录下，不读取桌面像素 |
| `dotnet run --project tests -c Release -- --icon` | 使用应用内的矢量图案重新生成 `src/app.ico` |

窗口测试还会向测试窗口单独发送任务栏重建和恢复通知，验证图标仍存在、重复注册、图标丢失以及数量不变时的恢复。测试不会重启 Explorer 或让电脑进入睡眠。

### 连接真实环境的测试

- `--shell` 会实际操作已经运行的 TodoFly 图标，并在使用默认快捷键时触发该组合键。运行前请关闭面板，并确认快捷键由 TodoFly 注册。
- `--check-dates` 只读拉取当前账户，在独立临时缓存中比较日期。命令行只显示标识摘要及日期，不打印任务标题。
- `--live` 读取当前 Windows 账户保存的真实 Todoist 授权，拉取任务、项目并更新本地缓存。
- **只有显式追加 `--write` 才执行真实写入测试。** 该测试会在收件箱创建一条带随机标记的任务，修改日期、时间和优先级，然后完成该任务，并在账户中留下完成记录。建议使用专门的测试账户。运行真实同步测试前请先退出常驻实例，避免多个进程同时写缓存。

### 预览动图

从仓库根目录运行带 `--preview` 的窗口测试，开启系统动画并保持面板可见。安装 FFmpeg 后可用以下命令将预览帧编码为 GIF。

```powershell
ffmpeg -y -framerate 30 -i artifacts/sequence/frame%02d.png -filter_complex "color=c=0xE6E9EF:s=622x1060:r=30[bg];[bg][0:v]overlay=(W-w)/2:(H-h)/2:shortest=1:format=rgb,scale=410:-1:flags=lanczos,tpad=start_duration=0.65:start_mode=clone:stop_mode=clone:stop_duration=1.1,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle" -loop 0 docs/completion.gif
```

### 当前覆盖范围

开发机实测为 Windows 11、单屏 2560 × 1600、150% 缩放。多屏和其他缩放比例仅验证了坐标算法。浅色和深色通过应用设置切换，未修改系统主题。撤销、失败恢复和日期写入边界用隔离数据验证。真实账户的日期检查请使用 `--check-dates`，避免重复提交。

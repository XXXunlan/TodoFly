using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using TodoFly;

internal static partial class Tests
{
    static string SamplePluginManifest()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sample-plugin", "plugin.json");
        if (!File.Exists(path)) throw new Exception("Missing compiled sample plugin at " + path);
        return path;
    }

    static void Plugins()
    {
        var savedVault = Vault.Home;
        var savedLocal = PluginManager.LocalAppDataOverride;
        var sandbox = Path.Combine(Path.GetFullPath("artifacts"), "plugin-test-" + Guid.NewGuid().ToString("N"));
        Vault.Home = Path.Combine(sandbox, "TodoFly");
        PluginManager.LocalAppDataOverride = Path.Combine(sandbox, "Local");
        try
        {
            // URL safety validation
            Check(PluginManager.IsSafeHttpsUrl("https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/tijiao?wlkcid=1&xszyid=2"), "https url allowed");
            Check(!PluginManager.IsSafeHttpsUrl("http://example.com"), "http rejected");
            const string ojUrl = "http://166.111.236.164:6080/tyche/#!html/Task.html&gid=44&tid=101";
            Check(PluginManager.IsAllowedActionUrl("thu-homework", ojUrl), "THU Tyche task link");
            Check(!PluginManager.IsAllowedActionUrl("other", ojUrl) &&
                  !PluginManager.IsAllowedActionUrl("thu-homework", ojUrl + "&next=1") &&
                  !PluginManager.IsAllowedActionUrl("thu-homework", ojUrl.Replace("6080", "8080")) &&
                  !PluginManager.IsAllowedActionUrl("thu-homework", ojUrl + "\n"), "OJ exception bound to adapter and exact route");
            Check(!PluginManager.IsSafeHttpsUrl("file:///C:/Windows/system32/cmd.exe"), "file scheme rejected");
            Check(!PluginManager.IsSafeHttpsUrl("javascript:alert(1)"), "javascript scheme rejected");
            Check(!PluginManager.IsSafeHttpsUrl("https://user:pass@example.com/"), "userinfo rejected");
            Check(!PluginManager.IsSafeHttpsUrl("https://example.com/\r\nbad"), "control chars rejected");

            // Prefs plugin toggle & legacy compatibility
            var legacy = JsonSerializer.Deserialize<Prefs>("""{"Days":5}""")!;
            Check(legacy.IsPluginEnabled("sample-adapter") && legacy.DisabledPluginSet().Count == 0, "legacy prefs enable plugins by default");
            var disabledPrefs = legacy.WithPluginEnabled("sample-adapter", false);
            Check(!disabledPrefs.IsPluginEnabled("sample-adapter") && disabledPrefs.DisabledPluginSet().Contains("sample-adapter"), "disable plugin in prefs");
            var reenabledPrefs = disabledPrefs.WithPluginEnabled("sample-adapter", true);
            Check(reenabledPrefs.IsPluginEnabled("sample-adapter") && reenabledPrefs.DisabledPlugins == null, "re-enable clears empty disabled array");

            // Prepare DPAPI local state file for SampleAdapter to read through IPluginHost.UnprotectCurrentUser
            var stateDir = Path.Combine(PluginManager.LocalAppDataOverride, "SamplePlugin");
            Directory.CreateDirectory(stateDir);
            File.WriteAllBytes(Path.Combine(stateDir, "state.dat"),
                ProtectedData.Protect(Encoding.UTF8.GetBytes("DPAPI 状态正常"), null, DataProtectionScope.CurrentUser));

            using var mgr = new PluginManager();
            var installed = mgr.InstallFromManifest(SamplePluginManifest(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            Check(installed.Manifest.Id == "sample-adapter" && installed.State == PluginState.Active, "install and mount plugin from manifest");
            Check(installed.Status == "DPAPI 状态正常", "plugin decrypted host DPAPI state");

            var now = new DateTime(2026, 12, 22, 12, 0, 0);
            var hwP3 = new Row(new Entry("1", "例课｜作业一", "p1", 2, "2026-12-23T23:59:00", "来源：示例\n同步标识：sample:hw1"), now.AddDays(1), "课程作业", 2);
            var hwP1 = new Row(new Entry("2", "例课｜加急作业", "p1", 4, "2026-12-23T23:59:00", "同步标识：sample:hw2"), now.AddDays(1), "课程作业", 2);
            var manualP3 = new Row(new Entry("3", "买参考书", "p1", 2, "2026-12-23", "普通手动任务"), now.AddDays(1), "课程作业", 2);
            var unsafeRow = new Row(new Entry("4", "恶意链接测试", "p1", 2, "2026-12-23", "trigger:unsafe-url"), now.AddDays(1), "个人", 2);
            var throwingRow = new Row(new Entry("5", "异常隔离测试", "p1", 2, "2026-12-23", "trigger:throw"), now.AddDays(1), "个人", 2);

            var dec1 = mgr.Decorate(hwP3);
            Check(dec1 != null && dec1.HidePriority && dec1.RowAction?.Url == "https://example.edu.cn/submit/hw1" && dec1.DetailActions.Count == 1, "decorates matching P3 task and hides P3");
            var dec2 = mgr.Decorate(hwP1);
            Check(dec2 != null && !dec2.HidePriority && dec2.RowAction?.Label == "去提交", "preserves manual P1 priority while keeping submit button");
            Check(mgr.Decorate(manualP3) == null, "leaves ordinary manual P3 task untouched");
            Check(mgr.Decorate(unsafeRow) == null, "blocks unsafe non-https plugin urls");
            Check(mgr.Decorate(throwingRow) == null, "isolates runtime exception thrown by plugin");

            // Disable immediately unloads and hides decoration
            Check(mgr.SetEnabled("sample-adapter", false), "disable plugin");
            Check(mgr.List().Single().State == PluginState.Disabled, "disabled state reported");
            Check(mgr.Decorate(hwP3) == null, "disabled plugin immediately stops decorating tasks");

            // Disabled plugin is skipped during manual refresh
            var modeFile = Path.Combine(stateDir, "refresh-mode.txt");
            var logFile = Path.Combine(stateDir, "refresh.log");
            File.WriteAllText(modeFile, "ok");
            var skippedRefresh = mgr.RefreshAllAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            Check(skippedRefresh.Triggered == 0 && !File.Exists(logFile), "disabled plugin is not triggered on refresh");

            // Re-enable immediately mounts again and participates in RefreshAllAsync
            Check(mgr.SetEnabled("sample-adapter", true), "re-enable plugin");
            Check(mgr.Decorate(hwP3)?.RowAction?.Label == "去提交", "re-enabled plugin resumes decorating");

            var statusSeen = new List<string>();
            var okRefresh = mgr.RefreshAllAsync(s => statusSeen.Add(s), CancellationToken.None).GetAwaiter().GetResult();
            Check(okRefresh.Triggered == 1 && okRefresh.Failed == 0 && okRefresh.Info == "已刷新示例插件" && statusSeen.Contains("正在刷新示例插件…"), "active plugin refresh succeeds and reports busy status");

            File.WriteAllText(modeFile, "fail");
            var failRefresh = mgr.RefreshAllAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            Check(failRefresh.Triggered == 1 && failRefresh.Failed == 1 && failRefresh.Warning == "示例刷新失败", "plugin refresh failure reported cleanly");

            File.WriteAllText(modeFile, "throw");
            var throwRefresh = mgr.RefreshAllAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            Check(throwRefresh.Triggered == 1 && throwRefresh.Failed == 1 && throwRefresh.Warning != null, "plugin refresh exception isolated");
            File.Delete(modeFile);

            // Uninstall deletes plugin directory immediately without file lock (memory-stream loaded DLL!)
            var installedDir = Path.Combine(PluginManager.PluginsRoot, "sample-adapter");
            Check(Directory.Exists(installedDir), "installed plugin directory exists");
            Check(mgr.Uninstall("sample-adapter") && !Directory.Exists(installedDir), "uninstall removes directory cleanly without file lock");
            Check(mgr.List().Count == 0 && mgr.Decorate(hwP3) == null, "uninstalled plugin removed from registry");

            // Reject invalid manifest id (path traversal)
            var badDir = Path.Combine(sandbox, "bad-plugin");
            Directory.CreateDirectory(badDir);
            var badManifest = Path.Combine(badDir, "plugin.json");
            File.WriteAllText(badManifest, """{"id":"../escape","name":"Bad","version":"1.0","description":"","entry":"x.dll","type":"X"}""");
            bool rejected = false;
            try { mgr.InstallFromManifest(badManifest, new HashSet<string>()); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "rejects path traversal plugin id");

            // If sibling THU-Homework plugin build is present, test real THU-Homework plugin end-to-end too!
            var thuManifest = Path.GetFullPath(Path.Combine("..", "THU-Homework", "output", "build", "plugin", "thu-homework", "plugin.json"));
            if (File.Exists(thuManifest))
            {
                var thuDir = Path.Combine(PluginManager.LocalAppDataOverride, "THU-Homework");
                Directory.CreateDirectory(thuDir);
                var linksJson = """
                {
                  "version": 1,
                  "updatedAt": 1766391360000,
                  "byKey": {
                    "oj:101": { "site": "oj", "courseId": "44", "sourceId": "101" },
                    "wl:9001": { "site": "learn", "courseId": "c_algo", "sourceId": "9001", "submitId": "xs_9001", "updatedAt": 1766391360000 },
                    "wl:9002": { "site": "learn", "courseId": "c_econ", "sourceId": "9002", "submitId": null, "updatedAt": 1766391360000 },
                    "yk:10001:每日一题": { "site": "rain", "courseId": "10001", "sourceId": "20001", "submitId": "20001", "updatedAt": 1766391360000 }
                  },
                  "byTaskId": {
                    "t_stripped": "wl:9001"
                  }
                }
                """;
                File.WriteAllBytes(Path.Combine(thuDir, "links.dat"),
                    ProtectedData.Protect(Encoding.UTF8.GetBytes(linksJson), null, DataProtectionScope.CurrentUser));

                var thuInfo = mgr.InstallFromManifest(thuManifest, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                Check(thuInfo.Manifest.Id == "thu-homework" && thuInfo.State == PluginState.Active, "real THU-Homework plugin mounts cleanly");

                var learnDirect = new Row(new Entry("t1", "算法｜作业一", "p1", 2, "2026-12-24T23:59:00", "来源：网络学堂\n截止（北京时间）：2026-12-24 23:59\n同步标识：wl:9001\n同步标识：oj:55\n手写备注"), now, "课程作业", 2);
                var learnList = new Row(new Entry("t2", "经济｜报告", "p1", 2, "2026-12-24", "同步标识：wl:9002"), now, "课程作业", 2);
                var learnNoIdx = new Row(new Entry("t3", "旧作业｜未索引", "p1", 2, "2026-12-24", "同步标识：wl:9999"), now, "课程作业", 2);
                var rainDirect = new Row(new Entry("t4", "线代｜每日一题", "p1", 2, "2026-12-24T23:59:00", "来源：雨课堂\n截止（北京时间）：2026-12-24 23:59\n同步标识：yk:10001:每日一题"), now, "课程作业", 2);
                var rainFallback = new Row(new Entry("t5", "微积分｜预习", "p1", 2, "2026-12-24", "同步标识：yk:8888:预习"), now, "课程作业", 2);
                var byTaskIdOnly = new Row(new Entry("t_stripped", "算法｜作业一", "p1", 2, "2026-12-24", "用户删掉了同步标识行"), now, "课程作业", 2);

                var d1 = mgr.Decorate(learnDirect);
                Check(d1 != null && d1.HidePriority && d1.RowAction?.Url == "https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/tijiao?wlkcid=c_algo&xszyid=xs_9001", "THU plugin Learn direct submit URL with OJ & handwritten notes");
                Check(d1!.DetailActions.Single().Label == "前往网络学堂提交", "THU plugin Learn detail label");
                foreach (var notes in new[] { "同步标识：oj:101", "同步标识：wl:9001\n同步标识：oj:101" })
                {
                    var oj = mgr.Decorate(new Row(new Entry("oj1", "程设｜作业", "p1", 2, "2026-12-24", notes), now, "课程作业", 2));
                    Check(oj?.RowAction?.Url == ojUrl && oj.HidePriority && oj.RowAction.Label == "去 OJ" &&
                          oj.RowAction.AccentDark == "CED2D8" && oj.DetailActions.Single().Url == ojUrl, "THU gray OJ action for standalone or merged homework");
                }

                var d2 = mgr.Decorate(learnList);
                Check(d2?.RowAction?.Url == "https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/beforePageList?wlkcid=c_econ", "THU plugin Learn course list fallback");

                var d3 = mgr.Decorate(learnNoIdx);
                Check(d3?.RowAction?.Url == "https://learn.tsinghua.edu.cn/f/wlxt/index/course/student/", "THU plugin Learn home fallback when unindexed");

                var d4 = mgr.Decorate(rainDirect);
                Check(d4 != null && d4.HidePriority && d4.RowAction?.Url == "https://pro.yuketang.cn/ai-workspace/lms-graph/10001/exercise/20001?is_chapter=1", "THU plugin Rain direct exercise URL");
                Check(d4!.DetailActions.Single().Label == "前往荷塘雨课堂提交", "THU plugin Rain detail label");

                var d5 = mgr.Decorate(rainFallback);
                Check(d5?.RowAction?.Url == "https://pro.yuketang.cn/v2/web/studentLog/8888", "THU plugin Rain studentLog fallback directly from sync marker");

                var d6 = mgr.Decorate(byTaskIdOnly);
                Check(d6?.RowAction?.Url == "https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/tijiao?wlkcid=c_algo&xszyid=xs_9001", "THU plugin falls back to taskId index when marker edited out");

                Check(mgr.Decorate(manualP3) == null, "THU plugin never touches manual P3 task in 课程作业");

                // Test THU plugin RefreshAsync with offline pipe + live mock Named Pipe bridge!
                var testPipe = "TodoFly.Test.ThuBridge." + Guid.NewGuid().ToString("N");
                var prevPipeEnv = Environment.GetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE");
                Environment.SetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE", testPipe);
                try
                {
                    var offlineRes = mgr.RefreshAllAsync(null, CancellationToken.None).GetAwaiter().GetResult();
                    Check(offlineRes.Triggered == 0 && offlineRes.Failed == 0 && offlineRes.Info == "未连上 Edge 扩展", "THU plugin refresh degrades cleanly when Edge bridge offline");

                    string? receivedPipeReq = null;
                    using var pipeServer = new NamedPipeServerStream(testPipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    var serverTask = Task.Run(async () =>
                    {
                        await pipeServer.WaitForConnectionAsync();
                        using var reader = new StreamReader(pipeServer, new UTF8Encoding(false), false, 1024, leaveOpen: true);
                        using var writer = new StreamWriter(pipeServer, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                        receivedPipeReq = await reader.ReadLineAsync();
                        // Simulate THU-Homework updating links.dat with newly discovered submitId during refresh!
                        var updatedLinks = """
                        {
                          "version": 1,
                          "updatedAt": 1766391999000,
                          "byKey": {
                            "wl:9002": { "site": "learn", "courseId": "c_econ", "sourceId": "9002", "submitId": "xs_9002_new", "updatedAt": 1766391999000 }
                          },
                          "byTaskId": {}
                        }
                        """;
                        File.WriteAllBytes(Path.Combine(thuDir, "links.dat"),
                            ProtectedData.Protect(Encoding.UTF8.GetBytes(updatedLinks), null, DataProtectionScope.CurrentUser));
                        await writer.WriteLineAsync("""{"ok":true,"synced":true,"items":1,"error":null}""");
                    });

                    var liveRes = mgr.RefreshAllAsync(null, CancellationToken.None).GetAwaiter().GetResult();
                    serverTask.GetAwaiter().GetResult();
                    Check(receivedPipeReq != null && receivedPipeReq.Contains("\"action\":\"refresh\""), "THU plugin sent refresh command over Named Pipe");
                    Check(liveRes.Triggered == 1 && liveRes.Failed == 0 && liveRes.Info == "已刷新清华作业", "THU plugin refresh succeeded via bridge");
                    var refreshedDec = mgr.Decorate(learnList);
                    Check(refreshedDec?.RowAction?.Url == "https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/tijiao?wlkcid=c_econ&xszyid=xs_9002_new", "THU plugin reloaded fresh links.dat immediately after refresh");
                }
                finally
                {
                    Environment.SetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE", prevPipeEnv);
                }

                Check(mgr.Uninstall("thu-homework"), "THU plugin uninstalls cleanly");
            }
        }
        finally
        {
            Vault.Home = savedVault;
            PluginManager.LocalAppDataOverride = savedLocal;
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }
}

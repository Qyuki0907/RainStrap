using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class ProcessIdentityChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            string root = Path.Combine(fixture, "identity logs"); Directory.CreateDirectory(root);
            var start = DateTime.UtcNow.AddMinutes(-10); start = new DateTime(start.Ticks - start.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            var first = Client(1001, start); var second = Client(1002, start.AddSeconds(1));
            var one = Crash(first, root, "ABC"); var two = Crash(second, root, "DEF");
            string path = RobloxProcessIdentity.MatchLog(first, one, root), other = RobloxProcessIdentity.MatchLog(second, two, root);
            Check(path != null && other != null && RobloxProcessIdentity.Arguments(one.CommandLine).Length == 2, "含空格和中文的日志路径按 Windows 参数规则解析", results);
            Check(RobloxProcessIdentity.MatchLog(second, one, root) == null, "日志仅关联崩溃处理器的真实父 PID，不按最新文件猜测", results);
            var invalid = Crash(first, root, "ABC"); invalid.SessionId++;
            Check(RobloxProcessIdentity.MatchLog(first, invalid, root) == null, "拒绝其他 Windows 会话的账号日志", results);
            invalid = Crash(first, root, "ABC"); invalid.ImagePath = @"C:\other\RobloxCrashHandler.exe";
            Check(RobloxProcessIdentity.MatchLog(first, invalid, root) == null, "拒绝不同客户端目录的崩溃处理器", results);
            invalid = Crash(first, root, "ABC"); invalid.Started = first.Started - 1;
            Check(RobloxProcessIdentity.MatchLog(first, invalid, root) == null, "拒绝 PID 复用前的崩溃处理器", results);
            invalid = Crash(first, Path.GetDirectoryName(root), "ABC");
            Check(RobloxProcessIdentity.MatchLog(first, invalid, root) == null, "日志路径必须位于 Roblox 日志根目录", results);
            invalid = Crash(first, root, "ABC"); invalid.CommandLine += " " + WindowsArguments.QuoteArgument("--attachment=attachment_" + Path.GetFileName(other) + "=" + other);
            Check(RobloxProcessIdentity.MatchLog(first, invalid, root) == null, "多个候选日志有歧义时不绑定账号", results);
            string line = Line(start.AddSeconds(5), 101);
            Check(RobloxProcessIdentity.ParseUserId(line, first.Started) == 101, "官方 GameJoinLoadTime 遥测提取实际登录用户 ID", results);
            Check(RobloxProcessIdentity.ParseUserId("[FLog::Output] " + line, first.Started) == 0 && RobloxProcessIdentity.ParseUserId(line.Replace("GameJoinLoadTime", "Output"), first.Started) == 0 && RobloxProcessIdentity.ParseUserId("userid:999,", first.Started) == 0, "拒绝普通脚本输出、嵌入文本及其他玩家 ID", results);
            Check(RobloxProcessIdentity.ParseUserId(Line(start.AddMinutes(-1), 101), first.Started) == 0 && RobloxProcessIdentity.ParseUserId(Line(DateTime.UtcNow.AddHours(1), 101), first.Started) == 0 && RobloxProcessIdentity.ParseUserId(Line(start, 0), first.Started) == 0, "拒绝过期、未来及零用户 ID", results);
            File.WriteAllText(path, line + "\n", new UTF8Encoding(false)); File.WriteAllText(other, Line(start.AddSeconds(6), 202) + "\n", new UTF8Encoding(false));
            var reader = new RobloxProcessIdentity();
            var identities = reader.ReadLinked(new[] { second, first }, new[] { one, two }, root, CancellationToken.None);
            Check(identities.Single(item => item.Key == first.Key).UserId == 101 && identities.Single(item => item.Key == second.Key).UserId == 202, "两个相近启动的客户端乱序枚举仍分别对应各自账号", results);
            var collision = Crash(second, root, "DEF"); collision.CommandLine = one.CommandLine;
            Check(reader.ReadLinked(new[] { first, second }, new[] { one, collision }, root, CancellationToken.None).All(item => item.UserId == 0), "同一日志被两个不同父 PID 声明时拒绝双方，避免账号串号", results);
            reader.ReadLinked(new[] { first, second }, new[] { one, two }, root, CancellationToken.None);
            File.AppendAllText(path, Line(start.AddSeconds(9), 303));
            Check(reader.ReadLinked(new[] { first }, new[] { one }, root, CancellationToken.None)[0].UserId == 101, "增量读取不把未写完的遥测行当成账号切换", results);
            File.AppendAllText(path, "\n");
            Check(reader.ReadLinked(new[] { first }, new[] { one }, root, CancellationToken.None)[0].UserId == 303, "追加完整遥测后更新同一进程的新账号，不重复扫描旧日志", results);
            File.WriteAllText(path, "waiting\n");
            Check(reader.ReadLinked(new[] { first }, new[] { one }, root, CancellationToken.None)[0].UserId == 0, "日志截断重建后清除旧身份，等待新账号日志", results);
            File.Delete(path);
            Check(reader.ReadLinked(new[] { first }, new[] { one }, root, CancellationToken.None)[0].UserId == 0, "日志被删除时安全降级，不错误继承账号", results);
            File.WriteAllText(path, line + "\n");
            var reused = Client(first.ProcessId, start.AddSeconds(30));
            Check(reader.ReadLinked(new[] { reused }, new[] { one }, root, CancellationToken.None)[0].UserId == 0 && !RobloxProcessIdentity.IsCurrent(first), "复用的 PID 不读取旧日志，已退出进程不能接受迟到资料", results);
            using (var controller = new MemoryController()) {
                var account = new PublicRobloxAccount { Id = 101, Username = "Auto", DisplayName = "自动账号" };
                Check(controller.BindAutomatic(first.Key, account) && controller.IsAutomatic(first.Key), "自动账号绑定记录来源", results);
                controller.Bind(first.Key, new PublicRobloxAccount { Id = 999 });
                Check(!controller.BindAutomatic(first.Key, account) && controller.AccountFor(first.Key).Id == 999 && !controller.IsAutomatic(first.Key), "迟到的自动结果不能覆盖手动关联", results);
                controller.ClearAutomatic(first.Key); Check(controller.AccountFor(first.Key).Id == 999, "自动识别暂失效时保留用户手动备注", results);
                controller.ResumeAutomatic(first.Key); Check(controller.BindAutomatic(first.Key, account), "恢复自动识别清除手动备注并重新绑定", results);
                controller.PruneAccounts(new[] { reused });
                Check(controller.AccountFor(first.Key) == null && !controller.IsAutomatic(first.Key), "退出后清理无内存限制的账号记录，防止会话残留", results);
                controller.Dispose(); Check(!controller.BindAutomatic(first.Key, account), "关闭启动器后拒绝迟到的账号结果", results);
            }
            using (var canceled = new CancellationTokenSource()) {
                canceled.Cancel(); bool stopped = false; try { reader.ReadLinked(new[] { first }, new[] { one }, root, canceled.Token); } catch (OperationCanceledException) { stopped = true; }
                Check(stopped, "离开内存页面可取消后台识别", results);
            }
        }

        private static MemoryClient Client(int pid, DateTime start) { return new MemoryClient { ProcessId = pid, SessionId = 7, Started = start.ToFileTimeUtc(), ImagePath = @"C:\客户端\RobloxPlayerBeta.exe" }; }
        private static RobloxCrashLog Crash(MemoryClient client, string root, string suffix)
        {
            string name = "0.746.0.7461267_" + DateTime.FromFileTimeUtc(client.Started).AddSeconds(2).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + "_Player_" + suffix + "_last.log";
            return new RobloxCrashLog { ProcessId = client.ProcessId + 1, ParentId = client.ProcessId, SessionId = client.SessionId, Started = client.Started + 3 * TimeSpan.TicksPerSecond, ImagePath = @"C:\客户端\RobloxCrashHandler.exe", CommandLine = "RobloxCrashHandler.exe " + WindowsArguments.QuoteArgument("--attachment=attachment_" + name + "=" + Path.Combine(root, name)) };
        }
        private static string Line(DateTime timestamp, long id) { return timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + ",34.230839,87e8,6 [FLog::GameJoinLoadTime] Report game_join_loadtime: placeid:123, join_time:1.2, userid:" + id + ","; }
        private static void Check(bool condition, string message, List<string> results) { if (!condition) throw new InvalidOperationException("账号识别检查失败：" + message); results.Add("PASS " + message); }

        // Explicit read-only diagnostics: no launch, memory policy, preferences or credentials are touched.
        internal static int LiveCheck(string output)
        {
            try {
                var clients = MemoryController.Enumerate(); var reader = new RobloxProcessIdentity();
                var identities = reader.Discover(clients, CancellationToken.None); var profiles = new ProcessAccountProfiles(); var report = new List<object>();
                foreach (var identity in identities) {
                    var client = clients.Single(item => item.Key == identity.Key);
                    var account = identity.UserId > 0 ? profiles.GetAsync(identity.UserId, CancellationToken.None).GetAwaiter().GetResult() : null;
                    report.Add(new { pid = client.ProcessId, current = RobloxProcessIdentity.IsCurrent(client), userId = identity.UserId, username = account == null ? null : account.Username, displayName = account == null ? null : account.DisplayName, avatarBytes = account == null || account.Avatar == null ? 0 : account.Avatar.Length, status = identity.Status });
                }
                string path = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, new JavaScriptSerializer().Serialize(report), new UTF8Encoding(false)); return 0;
            }
            catch { return 1; }
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace RainStrap
{
    internal sealed class LaunchCommand
    {
        public bool OpenApp { get; set; }
        public bool PlanOnly { get; set; }
        public string Game { get; set; }
        public string Output { get; set; }
    }

    internal static class CommandLineLauncher
    {
        public static int Run(string[] args)
        {
            LaunchCommand command;
            string error;
            if (!TryParse(args, out command, out error)) return Fail(error, 2);
            if (command.PlanOnly)
            {
                string playerPath = RobloxLocator.FindLatestPlayer();
                if (playerPath == null) throw new FileNotFoundException("未检测到 Roblox 本地客户端，请先安装官方客户端。");
                ProcessStartInfo start = NativeLauncher.BuildStartInfo(playerPath, command.Game, false);
                string output = command.Output ?? Path.Combine(Path.GetTempPath(), "RainStrap-launch-plan.json");
                output = Path.GetFullPath(output);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var data = new { FileName = start.FileName, Arguments = start.Arguments, WorkingDirectory = start.WorkingDirectory, UseShellExecute = start.UseShellExecute, Started = false };
                File.WriteAllText(output, new JavaScriptSerializer().Serialize(data), new UTF8Encoding(false));
                Console.WriteLine("启动计划已写入：" + output + "；没有启动任何进程。");
                return 0;
            }
            string message = command.OpenApp ? NativeLauncher.OpenApp() : NativeLauncher.StartGame(command.Game);
            Console.WriteLine(message);
            return 0;
        }

        internal static bool TryParse(string[] args, out LaunchCommand command, out string error)
        {
            command = null; error = null;
            if (args == null || args.Length == 0) { error = "缺少启动命令。"; return false; }
            bool openApp = String.Equals(args[0], "--open-app", StringComparison.OrdinalIgnoreCase);
            bool launch = String.Equals(args[0], "--launch", StringComparison.OrdinalIgnoreCase);
            bool plan = String.Equals(args[0], "--plan", StringComparison.OrdinalIgnoreCase);
            if (!openApp && !launch && !plan) { error = "未知命令：" + args[0]; return false; }
            string game = null, output = null;
            for (int index = 1; index < args.Length; index++)
            {
                string flag = args[index];
                if (String.Equals(flag, "--profile", StringComparison.OrdinalIgnoreCase))
                { error = "本地客户端使用其自身登录状态，--profile 不能切换雨中心浏览器账号；未执行启动。"; return false; }
                bool isGame = String.Equals(flag, "--game", StringComparison.OrdinalIgnoreCase);
                bool isOutput = String.Equals(flag, "--output", StringComparison.OrdinalIgnoreCase);
                if ((!isGame && !isOutput) || (isOutput && !plan) || openApp)
                { error = "此命令不接受参数：" + flag; return false; }
                if ((isGame && game != null) || (isOutput && output != null))
                { error = "参数重复：" + flag; return false; }
                if (index + 1 >= args.Length || String.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                { error = "参数缺少值：" + flag; return false; }
                string value = args[++index];
                if (isGame) game = value; else output = value;
            }
            if (!openApp && game == null) { error = "需要 --game <游戏ID或官方链接>。"; return false; }
            string native;
            if (!openApp && !GameAddress.TryNativeLink(game, out native))
            { error = "游戏地址无效；请使用数字 ID、普通官方游戏链接或受支持的 roblox://experiences/start 深层链接。"; return false; }
            command = new LaunchCommand { OpenApp = openApp, PlanOnly = plan, Game = game, Output = output };
            return true;
        }

        private static int Fail(string message, int code)
        {
            const string usage = "RainStrap.exe --launch --game <游戏ID或链接>\nRainStrap.exe --open-app\nRainStrap.exe --plan --game <游戏ID或链接> [--output <JSON文件>]";
            Console.Error.WriteLine(message + Environment.NewLine + usage);
            AppMessage.Show(message + "\n\n用法：\n" + usage, "Rain Strap · 命令行参数", MessageBoxButton.OK, MessageBoxImage.Information);
            return code;
        }
    }
}

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
namespace RainStrap {
internal static class ModApplyService {
 internal static async Task<string> RunAsync(string target,bool restore){try{return await Task.Run(()=>restore?ModStore.Restore(target):ModStore.Apply(target));}catch(UnauthorizedAccessException){using(var identity=WindowsIdentity.GetCurrent())if(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))throw;}
 string client=ModStore.FindClient(target);if(!Standard(client,target))throw new UnauthorizedAccessException("模组目录需要写入权限；自动授权只支持官方标准安装目录。");string exe=AppPaths.LauncherExecutable;Process child;try{child=Process.Start(new ProcessStartInfo(exe,"--mods "+target+" "+(restore?"restore":"apply")){UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(exe)});}catch(Win32Exception ex){if(ex.NativeErrorCode==1223)throw new OperationCanceledException("已取消管理员授权。");throw;}if(child==null)throw new InvalidOperationException("未启动资源应用程序。");using(child){await Task.Run(()=>child.WaitForExit());if(child.ExitCode!=0)throw new InvalidOperationException("资源处理失败，请查看管理员窗口的提示。");}return restore?"已恢复当前版本原始资源。":"资源已应用到 "+target+" 当前版本。";}
 internal static int RunElevated(string[] args){try{if(args.Length!=3||(args[1]!="Player"&&args[1]!="Studio")||(args[2]!="apply"&&args[2]!="restore"))throw new ArgumentException("资源操作参数无效。");if(!Standard(ModStore.FindClient(args[1]),args[1]))throw new InvalidDataException("只支持官方标准客户端安装目录。");if(args[2]=="restore")ModStore.Restore(args[1]);else ModStore.Apply(args[1]);return 0;}catch(Exception ex){AppMessage.Show(ex.Message,"Rain Strap · 资源模组",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}}
 private static bool Standard(string client,string target){if(String.IsNullOrWhiteSpace(client)||!File.Exists(client)||Path.GetFileName(client)!=(target=="Player"?"RobloxPlayerBeta.exe":"RobloxStudioBeta.exe"))return false;string full=Path.GetFullPath(client);foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){if(String.IsNullOrEmpty(root))continue;string prefix=Path.Combine(root,"Roblox","Versions")+Path.DirectorySeparatorChar;if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;string[] parts=full.Substring(prefix.Length).Split(Path.DirectorySeparatorChar);if(parts.Length!=2||!parts[0].StartsWith("version-"))continue;ModStore.NoLinks(Path.GetPathRoot(full),full);return true;}return false;}
}
}

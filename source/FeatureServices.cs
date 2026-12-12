using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
namespace RainStrap {
internal static class FeaturePaths {
 internal static readonly string Mods=Path.Combine(AppPaths.Resources,"Mods"), Profiles=Path.Combine(AppPaths.RainStrapData,"FFlagProfiles");
 internal static void Open(string path) { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo("explorer.exe",WindowsArguments.QuoteArgument(path)){UseShellExecute=true}); }
}
internal static class FFlagProfileStore {
 internal static string[] Allowed { get { return FlagAllowlist.Names(); } }
 internal static string Save(string name,string json){return Save(FeaturePaths.Profiles,name,json);}
 internal static string Save(string folder,string name,string json){FastFlagStore.ValidateJson(json); string path=Path.Combine(folder,NormalizeName(name)+".json"); Directory.CreateDirectory(folder); if(File.Exists(path))File.Copy(path,path+".previous",true); File.WriteAllText(path,json,new UTF8Encoding(false)); return path;}
 internal static string Load(string name){return Load(FeaturePaths.Profiles,name);}
 internal static string Load(string folder,string name){string json=File.ReadAllText(Path.Combine(folder,NormalizeName(name)+".json"),Encoding.UTF8); FastFlagStore.ValidateJson(json); return json;}
 internal static string[] Names(){return Directory.Exists(FeaturePaths.Profiles)?Directory.GetFiles(FeaturePaths.Profiles,"*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(x=>x).ToArray():new string[0];}
 internal static string[] Unverified(string json){return FastFlagStore.Parse(json).Keys.Where(x=>!Allowed.Contains(x,StringComparer.Ordinal)).ToArray();}
 internal static string Clean(string json,out int removed){var result=new Dictionary<string,object>();removed=0;foreach(var pair in FastFlagStore.Parse(json)){if(Allowed.Contains(pair.Key,StringComparer.Ordinal))result[pair.Key]=pair.Value;else removed++;}return new JavaScriptSerializer().Serialize(result);}
 private static string NormalizeName(string value){value=(value??"").Trim();if(value.Length==0||value.Length>48||value.IndexOfAny(Path.GetInvalidFileNameChars())>=0||value.EndsWith("."))throw new ArgumentException("配置档名称无效（1～48 字符）。");return value;}
}
internal static class CaptureBlocker {
 private const string Signature="Rain Strap capture block v1";
 internal static string Target(string kind){if(kind!="Screenshots"&&kind!="Videos")throw new ArgumentException("未知媒体目录。");return Path.Combine(Environment.GetFolderPath(kind=="Screenshots"?Environment.SpecialFolder.MyPictures:Environment.SpecialFolder.MyVideos),"Roblox");}
 internal static bool SetBlocked(string kind,bool blocked){return SetPathBlocked(Target(kind),blocked);}
 internal static bool IsBlocked(string kind){return OwnsMarker(Target(kind));}
 internal static bool OwnsMarker(string path){return File.Exists(path)&&new FileInfo(path).Length<128&&File.ReadAllText(path)==Signature;}
 internal static bool SetPathBlocked(string target,bool blocked){
 string backup=target+" (Rain Strap Backup)";
 if(File.Exists(target)&&!OwnsMarker(target))throw new IOException("目标位置存在其他文件，未修改。");
 if(blocked){if(OwnsMarker(target))return true;Directory.CreateDirectory(Path.GetDirectoryName(target));
 if(Directory.Exists(target)){if(Directory.Exists(backup)||File.Exists(backup))throw new IOException("备份位置已存在，未移动媒体目录。");Directory.Move(target,backup);}
 try{File.WriteAllText(target,Signature);File.SetAttributes(target,FileAttributes.ReadOnly|FileAttributes.Hidden);}catch{if(!File.Exists(target)&&Directory.Exists(backup)&&!Directory.Exists(target))Directory.Move(backup,target);throw;}return true;}
 if(OwnsMarker(target)){File.SetAttributes(target,FileAttributes.Normal);File.Delete(target);}
 if(Directory.Exists(backup)){if(Directory.Exists(target)||File.Exists(target))throw new IOException("恢复位置已被占用；媒体仍保存在备份目录。");Directory.Move(backup,target);}return false;}
}
internal sealed class AutoRejoinController {
 private string logPath,remainder="",joinedTarget;private long offset;private bool armed;private DateTime lastAttempt=DateTime.MinValue;
 internal void Reset(){armed=false;logPath=null;joinedTarget=null;remainder="";}
 internal static bool IsDisconnect(string line){return Regex.IsMatch(line,@"\[FLog::Network\] Sending disconnect with reason: (1|277)(?!\d)");}
 internal void Observe(bool enabled,string fallback,Action<string> report){
 if(!enabled){Reset();return;}string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Roblox","logs");if(!Directory.Exists(folder))return;
 string newest=Directory.EnumerateFiles(folder,"*_Player_*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();if(newest==null)return;
 if(!armed){logPath=newest;offset=new FileInfo(newest).Length;armed=true;return;}
 if(newest!=logPath){logPath=newest;offset=0;remainder="";joinedTarget=null;}
 using(var stream=new FileStream(newest,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
 if(stream.Length<offset){offset=0;remainder="";}if(stream.Length-offset>262144){offset=stream.Length-262144;remainder="";}stream.Position=offset;
 using(var reader=new StreamReader(stream,Encoding.UTF8)){string text=remainder+reader.ReadToEnd();offset=stream.Position;int end=text.LastIndexOf('\n');if(end<0){remainder=text;return;}remainder=text.Substring(end+1);
 foreach(string line in text.Substring(0,end).Split('\n')){
 Match match=Regex.Match(line,@"! Joining game '([0-9a-fA-F\-]{36})' place ([0-9]+)");Guid server;
 if(match.Success&&Guid.TryParse(match.Groups[1].Value,out server))joinedTarget="roblox://experiences/start?placeId="+match.Groups[2].Value+"&gameInstanceId="+server;
 if(!IsDisconnect(line)||DateTime.UtcNow-lastAttempt<TimeSpan.FromSeconds(30))continue;
 if(RobloxLocator.RunningCount()>1){report("多个客户端运行中，跳过自动重连以免混用账号。");continue;}string target=joinedTarget??fallback;if(String.IsNullOrWhiteSpace(target)){report("断线重连缺少游戏目标。");continue;}lastAttempt=DateTime.UtcNow;report(NativeLauncher.StartGame(target));}}}}
}
}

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
}

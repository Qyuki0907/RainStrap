using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace RainStrap {
internal sealed class ModPackage {public string Id{get;set;}public string Name{get;set;}public string Target{get;set;}public bool Enabled{get;set;}public string Kind{get;set;}public long ImportedUtc{get;set;}public override string ToString(){return(Enabled?"● ":"○ ")+Name+" · "+Target;}}
internal sealed class ModWrite {public string Relative{get;set;}public bool Existed{get;set;}public string AppliedHash{get;set;}}
internal static class ModStore {
 internal static string StoreRoot = FeaturePaths.Mods;
 private static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=16777216};
 internal static List<ModPackage> List(){var list=new List<ModPackage>();if(!Directory.Exists(StoreRoot))return list;foreach(string folder in Directory.GetDirectories(StoreRoot)){string path=Path.Combine(folder,"package.json");if(File.Exists(path)){var p=Json.Deserialize<ModPackage>(File.ReadAllText(path));if(p!=null&&p.Id==Path.GetFileName(folder))list.Add(p);}}return list.OrderBy(x=>x.Id).ToList();}
 internal static string Folder(ModPackage p){Guid id;if(!Guid.TryParseExact(p.Id,"N",out id))throw new InvalidDataException("模组 ID 无效。");return Path.Combine(StoreRoot,p.Id);}
 internal static void Save(ModPackage p){File.WriteAllText(Path.Combine(Folder(p),"package.json"),Json.Serialize(p),new UTF8Encoding(false));}
 internal static string SafeRelative(string value)
 {
     value=value.Replace('/',Path.DirectorySeparatorChar);
     if(Path.IsPathRooted(value)||value.Split(Path.DirectorySeparatorChar).Any(segment =>
         segment.Length==0||segment.EndsWith(".")||segment.EndsWith(" ")||
         segment.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
         System.Text.RegularExpressions.Regex.IsMatch(segment,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
         throw new InvalidDataException("模组包含非法路径。");
     if(ModAssets.SkyPaths.Contains(value,StringComparer.OrdinalIgnoreCase))return value;
     string extension=Path.GetExtension(value).ToLowerInvariant();
     if(value.StartsWith("ExtraContent\\textures\\",StringComparison.OrdinalIgnoreCase)&&new[]{".png",".jpg",".jpeg",".dds",".ktx"}.Contains(extension))return value;
     if(!value.StartsWith("content"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("模组文件必须位于 content 目录或受支持的纹理目录。");
     if(!new[]{".png",".jpg",".jpeg",".dds",".ktx",".ogg",".wav",".mp3",".ttf",".otf",".json"}.Contains(extension))throw new InvalidDataException("不支持此资源类型："+extension);
     return value;
 }
 private static ModPackage New(string name,string target){if(target!="Player"&&target!="Studio"&&target!="Both")throw new ArgumentException("请选择 Player 或 Studio。");var p=new ModPackage{Id=Guid.NewGuid().ToString("N"),Name=name,Target=target,Enabled=true,ImportedUtc=DateTime.UtcNow.Ticks};Directory.CreateDirectory(Folder(p));return p;}
 internal static ModPackage ImportFiles(string name, string target, string kind, IDictionary<string, byte[]> files)
 {
     if(files.Count==0)throw new InvalidDataException("压缩包没有资源。");
     foreach(string path in files.Keys)SafeRelative(path);
     var package=New(name,target);
     package.Kind=kind;
     foreach(var file in files){
         string destination=Path.Combine(Folder(package),SafeRelative(file.Key));
         Directory.CreateDirectory(Path.GetDirectoryName(destination));
         File.WriteAllBytes(destination,file.Value);
     }
     Save(package);
     return package;
 }
 internal static ModPackage ImportZip(string source,string target){
 var files=new List<string>();long total=0;using(var zip=ZipFile.OpenRead(source)){foreach(var entry in zip.Entries){if(entry.FullName.EndsWith("/"))continue;string rel=SafeRelative(entry.FullName);if(files.Contains(rel,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("模组包含重复路径。");files.Add(rel);total+=entry.Length;if(files.Count>2000||total>134217728)throw new InvalidDataException("模组超过 2000 文件或 128 MB。");}if(files.Count==0)throw new InvalidDataException("压缩包没有资源。");var p=New(Path.GetFileNameWithoutExtension(source),target);foreach(var entry in zip.Entries){if(entry.FullName.EndsWith("/"))continue;string dest=Path.Combine(Folder(p),SafeRelative(entry.FullName));Directory.CreateDirectory(Path.GetDirectoryName(dest));entry.ExtractToFile(dest);}Save(p);return p;}}
 internal static ModPackage ImportAsset(string source,string target,string kind){
 if(new FileInfo(source).Length>16777216)throw new InvalidDataException("自定义资源不能超过 16 MB。");string ext=Path.GetExtension(source).ToLowerInvariant();string[] paths;
 if(kind=="Cursor"||kind=="ShiftLock"){if(ext!=".png")throw new InvalidDataException("光标需要 PNG 图片。");using(var s=File.OpenRead(source)){var image=System.Windows.Media.Imaging.BitmapDecoder.Create(s,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);if(image.Frames[0].PixelWidth>512||image.Frames[0].PixelHeight>512)throw new InvalidDataException("光标尺寸不得超过 512 像素。");}paths=kind=="Cursor"?new[]{"content/textures/Cursors/KeyboardMouse/ArrowCursor.png","content/textures/Cursors/KeyboardMouse/ArrowFarCursor.png"}:new[]{"content/textures/MouseLockedCursor.png"};}
 else if(kind=="Sound"){if(ext!=".ogg")throw new InvalidDataException("死亡音效需要 OGG。");using(var r=new BinaryReader(File.OpenRead(source)))if(new string(r.ReadChars(4))!="OggS")throw new InvalidDataException("OGG 文件头无效。");paths=new[]{"content/sounds/ouch.ogg"};}
 else{if(ext!=".ttf"&&ext!=".otf")throw new InvalidDataException("字体需要 TTF 或 OTF。");using(var r=new BinaryReader(File.OpenRead(source))){byte[] h=r.ReadBytes(4);if(h.Length!=4||!(h.SequenceEqual(new byte[]{0,1,0,0})||Encoding.ASCII.GetString(h)=="OTTO"))throw new InvalidDataException("字体文件头无效。");}paths=new[]{"content/fonts/RainCustom"+ext};}
 var p=New(kind+" · "+Path.GetFileNameWithoutExtension(source),target);foreach(string rel in paths){string dest=Path.Combine(Folder(p),SafeRelative(rel));Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(source,dest);}Save(p);return p;}
 internal static async Task<ModPackage> DownloadAsync(string url,string target,CancellationToken token,string name=null){Uri uri;if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!String.IsNullOrEmpty(uri.UserInfo))throw new ArgumentException("请填写 HTTPS ZIP 直链。");string temp=Path.Combine(Path.GetTempPath(),"RainMod-"+Guid.NewGuid().ToString("N")+".zip");var req=WebRequest.CreateHttp(uri);req.UserAgent="RainStrap/1.9";
 try{using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){timeout.CancelAfter(60000);using(timeout.Token.Register(req.Abort))using(var response=await req.GetResponseAsync()){if(response.ResponseUri.Scheme!="https")throw new InvalidDataException("下载重定向必须使用 HTTPS。");if(response.ContentLength>67108864)throw new InvalidDataException("下载不得超过 64 MB。");using(var input=response.GetResponseStream())using(var output=File.Create(temp)){byte[] buffer=new byte[65536];int n;long total=0;while((n=await input.ReadAsync(buffer,0,buffer.Length,timeout.Token))>0){total+=n;if(total>67108864)throw new InvalidDataException("下载不得超过 64 MB。");await output.WriteAsync(buffer,0,n,timeout.Token);}}}}token.ThrowIfCancellationRequested();var p=ImportZip(temp,target);p.Name=name??Path.GetFileNameWithoutExtension(uri.AbsolutePath);if(String.IsNullOrWhiteSpace(p.Name))p.Name="下载的资源包";Save(p);return p;}finally{if(File.Exists(temp))File.Delete(temp);}}
 internal static string FindClient(string target){if(target=="Player")return RobloxLocator.FindLatestPlayer();var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)};var paths=new List<string>();foreach(string r in roots){string v=Path.Combine(r,"Roblox","Versions");if(Directory.Exists(v))foreach(string d in Directory.GetDirectories(v,"version-*")){string p=Path.Combine(d,"RobloxStudioBeta.exe");if(File.Exists(p))paths.Add(p);}}return paths.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();}
 internal static void EnsureStopped(){foreach(string name in new[]{"RobloxPlayerBeta","RobloxStudioBeta"})foreach(var p in Process.GetProcessesByName(name))using(p)throw new InvalidOperationException("请先关闭 Roblox Player 和 Studio。");}
 internal static string Apply(string target){EnsureStopped();string client=FindClient(target);if(client==null)throw new FileNotFoundException("未找到 "+target+"，请先安装官方客户端。");return ApplyTo(Path.GetDirectoryName(client),List().Where(x=>(x.Target==target||x.Target=="Both")&&x.Enabled).ToList());}
 internal static string ApplyTo(string root,List<ModPackage> packages){RestoreAt(root);int count=0;foreach(var p in packages.OrderBy(package=>package.ImportedUtc)){string folder=Folder(p);foreach(string source in ResourceFiles(p)){string relative=source.Substring(folder.Length+1);Write(root,relative,File.ReadAllBytes(source));count++;}
 string font=Directory.Exists(Path.Combine(folder,"content","fonts"))?Directory.GetFiles(Path.Combine(folder,"content","fonts"),"RainCustom.*").FirstOrDefault():null;
 string families=Path.Combine(root,"content","fonts","families");if(font!=null&&Directory.Exists(families))foreach(string path in Directory.GetFiles(families,"*.json")){var family=Json.DeserializeObject(File.ReadAllText(path))as IDictionary<string,object>;object faces;if(family==null||!family.TryGetValue("faces",out faces)||!(faces is object[]))continue;foreach(var f in(object[])faces){var face=f as IDictionary<string,object>;if(face!=null)face["assetId"]="rbxasset://fonts/"+Path.GetFileName(font);}Write(root,path.Substring(root.Length+1),Encoding.UTF8.GetBytes(Json.Serialize(family)));count++;}}
 return "已应用 "+packages.Count+" 个模组 / "+count+" 个资源。网页启动同一版本也会读取；客户端更新后需重新应用。";}
 internal static IEnumerable<string> ResourceFiles(ModPackage package)
 {
     string folder=Folder(package); NoLinks(StoreRoot,folder);
     foreach(string path in Walk(folder))
         if(!String.Equals(path,Path.Combine(folder,"package.json"),StringComparison.OrdinalIgnoreCase))yield return path;
 }
 private static IEnumerable<string> Walk(string folder)
 {
     foreach(string file in Directory.GetFiles(folder)){NoLinks(folder,file);yield return file;}
     foreach(string directory in Directory.GetDirectories(folder)){NoLinks(folder,directory);foreach(string file in Walk(directory))yield return file;}
 }
  internal static void NoLinks(string root,string path){root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;path=Path.GetFullPath(path);if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("资源路径越界。");string current=root;foreach(string segment in path.Substring(root.Length).Split(Path.DirectorySeparatorChar)){current=Path.Combine(current,segment);if((File.Exists(current)||Directory.Exists(current))&&(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("资源路径包含链接。");}}
 private static string BackupRoot(string root){return Path.Combine(root,"RainStrapModBackup");}
 internal static string Hash(byte[] data){using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(data));}
 private static void Write(string root,string relative,byte[] bytes){relative=SafeRelative(relative);string dest=Path.Combine(root,relative),backup=BackupRoot(root),journal=Path.Combine(backup,"journal.json");NoLinks(root,dest);NoLinks(root,journal);Directory.CreateDirectory(backup);var records=File.Exists(journal)?Json.Deserialize<List<ModWrite>>(File.ReadAllText(journal)):new List<ModWrite>();var item=records.FirstOrDefault(x=>String.Equals(x.Relative,relative,StringComparison.OrdinalIgnoreCase));if(item==null){item=new ModWrite{Relative=relative,Existed=File.Exists(dest)};if(item.Existed){string b=Path.Combine(backup,relative);Directory.CreateDirectory(Path.GetDirectoryName(b));File.Copy(dest,b);}records.Add(item);}item.AppliedHash=Hash(bytes);File.WriteAllText(journal,Json.Serialize(records));Directory.CreateDirectory(Path.GetDirectoryName(dest));File.WriteAllBytes(dest,bytes);}
 internal static string Restore(string target){EnsureStopped();string path=FindClient(target);if(path==null)throw new FileNotFoundException("未找到客户端。");RestoreAt(Path.GetDirectoryName(path));return "已恢复当前版本的原始资源。";}
 internal static void RestoreAt(string root){string b=BackupRoot(root),j=Path.Combine(b,"journal.json");NoLinks(root,j);if(!File.Exists(j))return;var records=Json.Deserialize<List<ModWrite>>(File.ReadAllText(j));foreach(var r in records){string dest=Path.Combine(root,SafeRelative(r.Relative));NoLinks(root,dest);NoLinks(root,Path.Combine(b,r.Relative));if(File.Exists(dest)&&Hash(File.ReadAllBytes(dest))!=r.AppliedHash)throw new IOException("资源被其他程序修改，已保留："+r.Relative);if(r.Existed&&!File.Exists(Path.Combine(b,r.Relative)))throw new IOException("原资源备份缺失："+r.Relative);}foreach(var r in records){string dest=Path.Combine(root,r.Relative);if(r.Existed)File.Copy(Path.Combine(b,r.Relative),dest,true);else if(File.Exists(dest))File.Delete(dest);}Directory.Delete(b,true);}
}
}


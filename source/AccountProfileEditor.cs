using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
namespace RainStrap {
internal static class AccountProfileEditor {
 internal static void Update(string[] ids,string name,bool remove){Update(AppPaths.RainCenterSettings,ids,name,remove);}
 internal static void Update(string path,string[] ids,string name,bool remove,long? publicUserId=null){
 name=(name??"").Trim();if(ids==null||ids.Length==0)throw new ArgumentException("请先勾选账号。");
 if(!remove&&(ids.Length!=1||name.Length==0||name.Length>40))throw new ArgumentException("重命名需勾选一个账号，并在上方填写 1～40 字符的新别名。");
 using(AtomicJsonFile.AcquireLock(path)){byte[] expected=File.ReadAllBytes(path);var json=new JavaScriptSerializer();var doc=json.DeserializeObject(Encoding.UTF8.GetString(expected).TrimStart('\uFEFF'))as IDictionary<string,object>;object raw;if(doc==null||!doc.TryGetValue("Accounts",out raw)||!(raw is object[]))throw new InvalidDataException("账号配置格式无效，原文件未修改。");var list=new List<object>((object[])raw);var selected=new List<IDictionary<string,object>>();foreach(var item in list){var p=item as IDictionary<string,object>;object id,alias;if(p==null||!p.TryGetValue("Id",out id)||!p.TryGetValue("Name",out alias))throw new InvalidDataException("账号记录格式无效。");if(ids.Contains(Convert.ToString(id)))selected.Add(p);else if(!remove&&String.Equals(Convert.ToString(alias),name,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("已存在同名账号。");}if(selected.Count!=ids.Length)throw new InvalidDataException("账号列表已变化，请刷新后重试。");if(remove)list.RemoveAll(x=>selected.Contains(x as IDictionary<string,object>));else {
     selected[0]["Name"] = name;
     if (publicUserId > 0) selected[0]["PublicUserId"] = publicUserId.Value;
     else if (publicUserId.HasValue) selected[0].Remove("PublicUserId");
 }
 doc["Accounts"]=list;AtomicJsonFile.Write(path,json.Serialize(doc),expected,true);}
 }
}
}

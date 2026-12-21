using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Web.Script.Serialization;
using Obj=System.Collections.Generic.Dictionary<string,object>;

class Problem:Exception {public Problem(string s):base(s){}}
class Account {
 public string Id,Email,Plan,Label,Group,Data,Quota,Updated;
 public Usage Snapshot;
 public void CopyUsage(Account source){
  Snapshot=source.Snapshot;Quota=source.Quota;Updated=source.Updated;
 }
 public void Record(Usage value){
  Snapshot=value;
  Updated=Usage.Local(value.Checked);
  Quota=string.Join("\n",value.Lines(0));
 }
 public string Name {get{return string.IsNullOrEmpty(Label)?Email:Label;}}
 public static Account Parse(byte[] raw){
  try{
   var j=Store.Json(Encoding.UTF8.GetString(raw).TrimStart('\uFEFF'));
   var t=(Obj)j["tokens"];
   if(Store.Val(j,"auth_mode")!="chatgpt" || Store.Val(j,"OPENAI_API_KEY")!="" || Store.Val(t,"refresh_token")=="" || Store.Val(t,"access_token")=="") throw new Exception();
   string p=((string)t["id_token"]).Split('.')[1].Replace('-','+').Replace('_','/');
   var c=Store.Json(Encoding.UTF8.GetString(Convert.FromBase64String(p.PadRight((p.Length+3)/4*4,'='))));
   string mail=Store.Val(c,"email"), id=Store.Val(t,"account_id"),sub=Store.Val(c,"sub");
   if(mail==""||id==""||sub=="")throw new Exception();
   var info=c.ContainsKey("https://api.openai.com/auth")?c["https://api.openai.com/auth"] as Obj:null;
   return new Account{Email=mail,Id=sub+"|"+id,Plan=Store.Val(info,"chatgpt_plan_type").ToUpperInvariant(),Data=Convert.ToBase64String(raw)};
  }catch{throw new Problem("未能识别此登录。仅支持使用 ChatGPT 登录并保存在文件中的 Codex 账号。");}
 }
}
class Store {
 public string Home,Root,Live,Vault;
 public List<Account> Items=new List<Account>();
 public static Obj Json(string s){return new JavaScriptSerializer().Deserialize<Obj>(s);}
 public static string Val(Obj o,string k){return o!=null&&o.ContainsKey(k)?Convert.ToString(o[k]):"";}
 public Store(string home,string root){
  Home=home;Root=root;Live=Path.Combine(home,"auth.json"); Vault=Path.Combine(root,"accounts.dpapi");
 }
 public static Store Local(){
  string home=Environment.GetEnvironmentVariable("CODEX_HOME");
  if(string.IsNullOrEmpty(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
  return new Store(home,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexAccounts"));
 }
 public static void PrivateDir(string dir){
  var acl=new DirectorySecurity();
  acl.SetAccessRuleProtection(true,false);
  acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
  var di=Directory.CreateDirectory(dir,acl);
  if((di.Attributes&FileAttributes.ReparsePoint)!=0)throw new Problem("数据目录是链接，已停止操作。");
  di.SetAccessControl(acl);
 }
 public void Load(){
  Items=File.Exists(Vault)?new JavaScriptSerializer().Deserialize<List<Account>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Vault),null,DataProtectionScope.CurrentUser))):new List<Account>();
 }
 public static void Atomic(string path,byte[] bytes){
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   var a=new FileSecurity();a.SetAccessRuleProtection(true,false);
   a.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.FullControl,AccessControlType.Allow));
   using(var f=new FileStream(tmp,FileMode.CreateNew,FileSystemRights.FullControl,FileShare.None,4096,FileOptions.WriteThrough,a)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
   if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public void Save(){
  PrivateDir(Root);
  Atomic(Vault,ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(Items)),null,DataProtectionScope.CurrentUser));
 }
 public Account Find(string id){return Items.FirstOrDefault(a=>a.Id==id);}
 public Account Current(){return File.Exists(Live)?Account.Parse(File.ReadAllBytes(Live)):null;}
 public Account Merge(Account fresh){
  var old=Find(fresh.Id);
  if(old==null){Items.Add(fresh);return fresh;}
  old.Data=fresh.Data;old.Email=fresh.Email;if(fresh.Plan!="")old.Plan=fresh.Plan;return old;
 }
 public void Switch(string expected,string target){
  var dest=Find(target);
  if(dest==null||target==expected)throw new Problem("请重新选择账号。");
  byte[] next=Convert.FromBase64String(dest.Data);
  if(Account.Parse(next).Id!=target)throw new Problem("目标账号校验失败。请重新添加。");
  var now=Current();
  if((now==null?null:now.Id)!=expected)throw new Problem("当前登录已变化，请刷新后重试。");
  if(now!=null)Merge(now);
  Save();Load();
  if(now!=null && Find(expected).Data!=now.Data)throw new Problem("原账号备份校验失败。");
  var check=Current();
  if((check==null?null:check.Data)!=(now==null?null:now.Data))throw new Problem("登录文件正在变化，请稍后重试。");
  Atomic(Live,next);
  if(Current().Data!=dest.Data)throw new Problem("登录文件已变化，请重新检查当前账号。");
 }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Obj=System.Collections.Generic.Dictionary<string,object>;

partial class Client {
 public const string Family="OpenAI.Codex_2p2nqsd0c76g0";
 public static string Folder(){
  using(var r=Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")){
   if(r!=null)foreach(string n in r.GetSubKeyNames().Where(v=>Regex.IsMatch(v,@"^OpenAI\.Codex_[0-9.]+_(x64|arm64)__2p2nqsd0c76g0$")).OrderByDescending(v=>new Version(v.Split('_')[1]))){
    string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps",n,"app");
    if(File.Exists(Path.Combine(dir,@"resources\codex.exe")))return dir;
   }
  }
  throw new Problem("找不到本机的 Microsoft Store 版 Codex，请检查安装。");
 }
 static Process Start(string home,string args){
  var psi=new ProcessStartInfo(Path.Combine(Folder(),@"resources\codex.exe"),args);
  psi.UseShellExecute=false;psi.CreateNoWindow=true;psi.RedirectStandardInput=true;psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;
  psi.StandardOutputEncoding=Encoding.UTF8;psi.WorkingDirectory=home;
  foreach(string k in psi.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("CODEX_")||k=="OPENAI_API_KEY").ToList())psi.EnvironmentVariables.Remove(k);
  psi.EnvironmentVariables["CODEX_HOME"]=home;
  var p=Process.Start(psi);p.BeginErrorReadLine();return p;
 }
 static void End(Process p){try{p.StandardInput.Close();if(!p.WaitForExit(1500)){p.Kill();p.WaitForExit(3000);}}catch{}}
 public static Account Login(Store s,CancellationToken ct){
  Store.PrivateDir(s.Root);
  string tmp=Path.Combine(s.Root,"signin-"+Guid.NewGuid().ToString("N"));
  Store.PrivateDir(tmp);
  try{
   File.WriteAllText(Path.Combine(tmp,"config.toml"),"cli_auth_credentials_store = \"file\"\r\n");
   using(var p=Start(tmp,"login")){
    try{
     p.BeginOutputReadLine();
     var sw=Stopwatch.StartNew();
     while(!p.WaitForExit(250)){ct.ThrowIfCancellationRequested();if(sw.Elapsed.TotalMinutes>5)throw new Problem("登录超时，请重新添加。");}
     if(p.ExitCode!=0||!File.Exists(Path.Combine(tmp,"auth.json")))throw new Problem("登录未完成。请检查浏览器、网络或其他正在进行的登录。");
     return Account.Parse(File.ReadAllBytes(Path.Combine(tmp,"auth.json")));
    }finally{End(p);}
   }
  }finally{
   for(int i=0;i<10;i++){try{Directory.Delete(tmp,true);break;}catch(IOException){Thread.Sleep(200);}}
   if(Directory.Exists(tmp))throw new Problem("临时登录目录清理失败，请检查数据目录中的 signin- 文件夹。");
  }
 }
 static Obj Rpc(Process p,int id,string method,object param){
  p.StandardInput.WriteLine(new JavaScriptSerializer().Serialize(new {id=id,method=method,@params=param}));
  string line;
  while((line=p.StandardOutput.ReadLine())!=null){
   Obj j=Store.Json(line);if(Store.Val(j,"id")!=id.ToString()||j.ContainsKey("method"))continue;
   if(j.ContainsKey("error")){
    string msg=Store.Val(j["error"] as Obj,"message");
    if(Regex.IsMatch(msg,"401|expired|unauthorized|invalid_grant|reused|revoked",RegexOptions.IgnoreCase))throw new Problem("登录可能已失效，请在官方客户端重新登录。");
    throw new Problem("服务暂未返回额度。请检查网络或登录状态。");
   }
   return (Obj)j["result"];
  }
  throw new Problem("本机 Codex 服务已退出，请重试。");
 }
 public static Usage Quota(string home,Account a){
  using(var p=Start(home,"app-server --listen stdio://")){
   try{
    var job=Task.Run(delegate{
     Rpc(p,1,"initialize",new {clientInfo=new{name="local_account_view",title="Account View",version="1.0"},capabilities=new{}});
     p.StandardInput.WriteLine("{\"method\":\"initialized\",\"params\":{}}");
     var acc=Rpc(p,2,"account/read",new {refreshToken=false})["account"] as Obj;
     if(acc==null||Store.Val(acc,"type")!="chatgpt"||!string.Equals(Store.Val(acc,"email"),a.Email,StringComparison.OrdinalIgnoreCase))throw new Problem("官方服务的当前登录与文件不一致，请检查客户端。");
     var res=Rpc(p,3,"account/rateLimits/read",new {excludeResetCreditDetails=true});
     if(Store.Val(res,"accountId")!=""&&!a.Id.EndsWith("|"+Store.Val(res,"accountId")))throw new Problem("服务返回了其他工作区的额度，已忽略。");
     var q=(Obj)res["rateLimits"];
     return Usage.FromResponse(q,Store.Val(res,"ordinaryUsageAllowed")=="False",Usage.Now());
    });
    if(Task.WhenAny(job,Task.Delay(30000)).GetAwaiter().GetResult()!=job)throw new Problem("额度查询超时，请稍后重试。");
    return job.GetAwaiter().GetResult();
   }finally{End(p);}
  }
 }
}

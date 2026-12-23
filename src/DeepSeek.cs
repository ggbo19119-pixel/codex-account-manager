using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

class DeepAccount {
 public string Name,Key,Checked;
 public DeepResult Result;
}
class DeepResult {
 public bool? is_available {get;set;}
 public DeepMoney[] balance_infos {get;set;}
 public static DeepResult Parse(string body){
  var data=new JavaScriptSerializer().Deserialize<DeepResult>(body);
  if(data==null||!data.is_available.HasValue||data.balance_infos==null)throw new FormatException();
  foreach(var b in data.balance_infos){
   if(b==null||(b.currency!="CNY"&&b.currency!="USD"))throw new FormatException();
   foreach(string s in new[]{b.total_balance,b.granted_balance,b.topped_up_balance}){
    decimal amount;
    if(!decimal.TryParse(s,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount))throw new FormatException();
   }
  }
  return data;
 }
 public static async Task<DeepResult> Fetch(string key){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
  using(var client=new HttpClient(handler)){
   client.Timeout=TimeSpan.FromSeconds(20);client.MaxResponseContentBufferSize=65536;
   client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
   using(var res=await client.GetAsync("https://api.deepseek.com/user/balance")){
    int status=(int)res.StatusCode;
    if(status==401||status==403)throw new Problem("密钥无效或无权限，请编辑账号并更换密钥。");
    if(status==429)throw new Problem("请求过于频繁，请稍后再试。");
    if(!res.IsSuccessStatusCode)throw new Problem("官方接口返回 HTTP "+status+"，未更新记录。");
    return Parse(await res.Content.ReadAsStringAsync());
   }
  }
 }
}
class DeepMoney {
 public string currency {get;set;} public string total_balance {get;set;} public string granted_balance {get;set;} public string topped_up_balance {get;set;}
}
class DeepVault {
 readonly string root,path;
 public List<DeepAccount> accounts=new List<DeepAccount>();
 public DeepVault(string dir){
  root=dir;path=Path.Combine(dir,"deepseek.dpapi");
  if(File.Exists(path))accounts=new JavaScriptSerializer().Deserialize<List<DeepAccount>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)));
 }
 public void Save(List<DeepAccount> items){
  Store.PrivateDir(root);
  byte[] raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(items));
  try{Store.Atomic(path,ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser));accounts=items;}
  finally{Array.Clear(raw,0,raw.Length);}
 }
}
partial class Manager {
 DeepVault deepVault;
 bool deepLoadFailed;
 void ChooseAccountType(){
  var panel=new StackPanel{Margin=new Thickness(22)};
  var picker=new Window{Owner=w,Title="添加账号",Width=380,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=w.FontFamily,Content=panel,Background=Brushes.White};
  string selected=null;
  panel.Children.Add(Text("选择账号类型",17,"#21354D"));
  var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,18,0,0)};
  panel.Children.Add(row);
  row.Children.Add(DeepButton("Codex",()=>{selected="codex";picker.DialogResult=true;}));
  row.Children.Add(DeepButton("DeepSeek API",()=>{selected="deepseek";picker.DialogResult=true;},true));
  if(picker.ShowDialog()!=true)return;
  if(selected=="codex")Add();
  else if(deepLoadFailed)Status("无法读取 DeepSeek 账号库，请检查文件权限或 Windows 用户。",true);
  else EditDeep(null);
 }
 void RenderDeepCards(StackPanel cards){
  if(deepLoadFailed){cards.Children.Add(Text("无法读取 DeepSeek 账号库。",13,"#A34725",8));return;}
  if(deepVault==null)return;
  foreach(var account in deepVault.accounts.OrderBy(x=>x.Name)){
   var row=new DockPanel();
   cards.Children.Add(new Border{Background=Brushes.White,BorderBrush=ColorOf("#DCE3ED"),BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(12),Padding=new Thickness(20,17,20,17),Margin=new Thickness(0,0,4,12),Child=row});
   var actions=new StackPanel{Orientation=Orientation.Horizontal,Width=146,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
   actions.Children.Add(ActionButton("编辑",()=>EditDeep(account)));
   actions.Children.Add(ActionButton("查询",()=>QueryDeep(account),true));
   var balance=new StackPanel{Width=270,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(balance,Dock.Right);row.Children.Add(balance);
   if(account.Result==null)balance.Children.Add(Text("尚未查询余额",13,"#627388"));
   else{
    bool ok=account.Result.is_available==true;
    balance.Children.Add(Text((ok?"余额可用":"余额不足")+"  ·  "+account.Checked,12,ok?"#05765F":"#A34725"));
    foreach(var money in account.Result.balance_infos){
     balance.Children.Add(Text(money.currency+" 总余额 "+money.total_balance,14,"#21354D",4));
     var breakdown=Text("充值 "+money.topped_up_balance+"  ·  赠送 "+money.granted_balance,12,"#627388",3);
     breakdown.ToolTip=breakdown.Text;
     balance.Children.Add(breakdown);
    }
   }
   var identity=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
   row.Children.Add(identity);
   identity.Children.Add(Text("已保存    /    DeepSeek API",12,"#596E87"));
   var name=Text(account.Name,16,"#14283D",6);
   name.FontWeight=FontWeights.SemiBold;
   name.ToolTip=account.Name;
   identity.Children.Add(name);
  }
 }
 async void QueryDeep(DeepAccount account){
  if(busy)return;
  Lock(true,"正在查询 DeepSeek 官方余额…");
  try{
   var data=await DeepResult.Fetch(account.Key);
   var list=deepVault.accounts.ToList();
   list[list.IndexOf(account)]=new DeepAccount{Name=account.Name,Key=account.Key,Result=data,
    Checked=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};
   deepVault.Save(list);
   Render();
   Status("已更新「"+account.Name+"」的余额。同一 DeepSeek 账户下的密钥共享余额。");
  }catch(Problem ex){Status(ex.Message,true);}
  catch(TaskCanceledException){Status("查询超时，已保留上次记录。",true);}
  catch(HttpRequestException){Status("连接 DeepSeek 失败，请检查网络。",true);}
  catch{Status("读取或保存余额失败，已保留上次记录。",true);}
  finally{Lock(false);}
 }

 Button DeepButton(string name,Action action,bool primary=false){
  var b=new Button{Content=name,Style=(Style)w.FindResource(typeof(Button)),Margin=new Thickness(6,0,0,0),Padding=new Thickness(12,7,12,7)};
  if(primary){b.Background=b.BorderBrush=ColorOf("#2358BD");b.Foreground=Brushes.White;}
  b.Click+=delegate{action();};return b;
 }
 void EditDeep(DeepAccount a){
   var vault=deepVault;
   var panel=new StackPanel{Margin=new Thickness(22)};
   var form=new Window{Title=a==null?"添加 DeepSeek API 账号":"编辑 DeepSeek API 账号",Owner=w,Width=425,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel,FontFamily=w.FontFamily,FontSize=14,Background=Brushes.White};
   panel.Children.Add(Text("账号备注",14,"#21354D"));
   var label=new TextBox{Text=a==null?"":a.Name,MaxLength=30,Padding=new Thickness(8),Margin=new Thickness(0,6,0,0)};
   panel.Children.Add(label);
   panel.Children.Add(Text(a==null?"DeepSeek API Key":"新 API Key（留空保留原密钥）",14,"#21354D",15));
   var pass=new PasswordBox{Padding=new Thickness(8),Margin=new Thickness(0,6,0,0)};
   panel.Children.Add(pass);
   var hint=Text("密钥用 Windows DPAPI 加密，仅存于当前用户的电脑。",12,"#526783",10);
   hint.TextWrapping=TextWrapping.Wrap;panel.Children.Add(hint);
   var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,20,0,0)};
   panel.Children.Add(bar);
   if(a!=null)bar.Children.Add(DeepButton("移除",delegate{
    if(MessageBox.Show(form,"从本机移除此密钥和余额记录？这不会撤销平台密钥。","移除账号",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    try{vault.Save(vault.accounts.Where(x=>x!=a).ToList());form.DialogResult=true;}catch{hint.Text="移除失败，请检查文件权限。";}
   }));
   bar.Children.Add(DeepButton("取消",()=>form.Close()));
   bar.Children.Add(DeepButton("保存",delegate{
    string name=label.Text.Trim(),key=pass.Password.Trim();
    if(a!=null&&key=="")key=a.Key;
    if(name==""||name.StartsWith("sk-",StringComparison.OrdinalIgnoreCase)||name==key){hint.Text="请填写账号备注，不要将密钥写入备注。";return;}
    if(key.Length<10||key.Any(c=>c<33||c>126)){hint.Text="请填写有效的 DeepSeek API Key。";return;}
    if(vault.accounts.Any(x=>x!=a&&(x.Key==key||x.Name==name))){hint.Text="此备注或密钥已存在。";return;}
    var item=new DeepAccount{Name=name,Key=key};
    if(a!=null&&key==a.Key){item.Result=a.Result;item.Checked=a.Checked;}
    var list=vault.accounts.ToList();if(a==null)list.Add(item);else list[list.IndexOf(a)]=item;
    try{vault.Save(list);form.DialogResult=true;}catch{hint.Text="保存失败，请检查文件权限。";}
   },true));
   if(form.ShowDialog()==true){Render();Status("DeepSeek 账号列表已更新。");}
   pass.Clear();
   }
}

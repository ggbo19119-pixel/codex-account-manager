using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Text.RegularExpressions;
using Forms=System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Diagnostics;
using System.Text;

partial class Manager {
 Window w;
 Store db;
 Account live;
 Forms.NotifyIcon tray;
 bool quitting,busy,demo;
 readonly List<Action<long>> quotaViews=new List<Action<long>>();
 void TickUsage(){
  long now=Usage.Now();
  foreach(var update in quotaViews)update(now);
 }
 void BindUsage(StackPanel panel,Account a,bool active){
  var u=a.Snapshot??Usage.FromLegacy(a.Updated,a.Quota,Usage.Now());
  string last=null;
  Action<long> update=delegate(long now){
   bool estimated=u!=null&&u.Expired(now);
   string stamp=u==null?a.Updated:Usage.Local(u.Checked);
   string head=string.IsNullOrEmpty(stamp)?"暂无记录":"上次查询 "+stamp+(estimated?"   ·   含本地估算":"");
   var lines=u!=null?u.Lines(now).ToArray():(a.Quota??(active?"点击右上方查询当前额度":"切换后可手动查询")).Split('\n');
   string content=head+"\n"+string.Join("\n",lines);
   if(last==content)return;
   last=content;panel.Children.Clear();
   panel.Children.Add(Text(head,12,estimated?"#955411":"#627388"));
   foreach(string line in lines){
    var t=Text(line,13,line.Contains("预计")?"#955411":active?"#076954":"#354B61",4);
    panel.Children.Add(t);
   }
   panel.ToolTip=estimated?"已到上次记录的重置时间。预计值未联网核实，不代表账号一定可用。\n上次查询结果\n"+string.Join("\n",u.Lines(0)):content;
  };
  quotaViews.Add(update);update(Usage.Now());
 }
 CancellationTokenSource cancel;
 string current {get{return live==null?null:live.Id;}}
 T Get<T>(string key){return (T)w.FindName(key);}
 Button Btn(string name){return Get<Button>(name);}
 static Brush ColorOf(string c){return (Brush)new BrushConverter().ConvertFromString(c);}
 static TextBlock Text(string t,int size,string color,int top=0){
  return new TextBlock{Text=t,FontSize=size,Foreground=ColorOf(color),Margin=new Thickness(0,top,0,0),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
 }
 void Status(string t,bool alert=false){var v=Get<TextBlock>("Status");v.Text=t;v.Foreground=ColorOf(alert?"#B04226":"#425873");}
 bool Ask(string s){return MessageBox.Show(w,s,"Codex 账号管理器",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)==MessageBoxResult.OK;}
 delegate bool EnumCallback(IntPtr h,IntPtr data);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback f,IntPtr data);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int n);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 const string WakeName=@"Local\CodexAccounts_Wake_v2";
 int activation;
 async void Show(){
  if(quitting)return;
  int generation=++activation;
  TickUsage();w.Show();
  if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
  var h=new WindowInteropHelper(w).Handle;
  if(!Forms.Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle((int)w.Left,(int)w.Top,90,32)))){
   w.Left=SystemParameters.WorkArea.Left+Math.Max(0,(SystemParameters.WorkArea.Width-w.ActualWidth)/2);
   w.Top=SystemParameters.WorkArea.Top+Math.Max(0,(SystemParameters.WorkArea.Height-w.ActualHeight)/2);
  }
  w.Topmost=true;
  w.Activate();var popup=GetLastActivePopup(h);
  SetForegroundWindow(IsWindowVisible(popup)?popup:h);
  await Task.Delay(1800);
  if(generation==activation&&!quitting)w.Topmost=false;
 }
 static void WakeExisting(){
  for(int n=0;n<16;n++){
   IntPtr found=IntPtr.Zero;int pid=0;
   EnumWindows(delegate(IntPtr h,IntPtr data){
    var title=new StringBuilder(80);
    if(GetWindowText(h,title,80)==0||!title.ToString().StartsWith("Codex 账号管理器"))return true;
    int id;GetWindowThreadProcessId(h,out id);
    try{using(var other=Process.GetProcessById(id)){
     if(other.ProcessName!="CodexAccounts"||other.Id==Process.GetCurrentProcess().Id)return true;
     found=h;pid=id;return false;
    }}catch{return true;}
   },IntPtr.Zero);
   if(pid!=0)AllowSetForegroundWindow(pid);
   EventWaitHandle signal;
   if(EventWaitHandle.TryOpenExisting(WakeName,out signal)){using(signal)signal.Set();return;}
   if(found!=IntPtr.Zero){
    ShowWindowAsync(found,9);
    SetWindowPos(found,new IntPtr(-1),0,0,0,0,0x4043);
    SetForegroundWindow(found);
    Thread.Sleep(1600);
    SetWindowPos(found,new IntPtr(-2),0,0,0,0,0x4013);
    return;
   }
   Thread.Sleep(120);
  }
  MessageBox.Show("未找到管理器窗口。请从系统托盘退出旧版管理器后重试。","Codex 账号管理器");
 }
 static string Error(Exception e){
  if(e is Problem)return e.Message;
  if(e is OperationCanceledException)return "已取消操作。";
  if(e is UnauthorizedAccessException)return "没有文件访问权限。请使用当前 Windows 用户运行。";
  if(e is System.Security.Cryptography.CryptographicException)return "无法解密账号库。请使用原 Windows 用户，原文件已保留。";
  return "操作未完成，请检查文件权限、客户端和网络。("+e.GetType().Name+")";
 }
 void Guard(Action act){
  if(busy)return;
  try{act();}catch(Exception e){try{Reload();}catch{}Status(Error(e),true);}
 }
 void Reload(){
  db.Load();
  var a=db.Current();
  if(a!=null){
   if(db.Find(a.Id)!=null)a=db.Merge(a);
   else if(live!=null&&live.Id==a.Id)a.CopyUsage(live);
  }
  live=a;Render();
 }
 void Lock(bool state,string message=""){
  busy=state;
  Get<StackPanel>("Actions").IsEnabled=Btn("Launch").IsEnabled=Get<StackPanel>("Cards").IsEnabled=!state;
  Btn("Cancel").Visibility=state&&cancel!=null?Visibility.Visible:Visibility.Collapsed;
  Btn("HideBtn").Visibility=state&&cancel!=null?Visibility.Collapsed:Visibility.Visible;
  if(message!="")Status(message);
 }
 void Save(Account a){
  var fresh=db.Current();
  if(fresh==null||fresh.Id!=a.Id)throw new Problem("当前登录已变化，请点击刷新。");
  fresh.CopyUsage(a);db.Merge(fresh);db.Save();Reload();Status("当前账号已加密保存。现在可以添加其他账号。");
 }
 void Remove(Account a){
  if(!Ask("从本机账号库移除「"+a.Name+"」？\n\n仅删除管理器保存的副本，不会退出官方客户端。"))return;
  db.Items.Remove(a);db.Save();Reload();Status("已移除保存的账号副本。");
 }
 void Edit(Account a){
  var panel=new StackPanel{Margin=new Thickness(23)};
  var d=new Window{Owner=w,Title="编辑账号",Width=400,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel,FontFamily=w.FontFamily,FontSize=14,Background=Brushes.White};
  panel.Children.Add(Text(a.Email,14,"#087664"));
  panel.Children.Add(Text("备注名称",13,"#46546B",18));
  var label=new TextBox{Text=a.Label??"",MaxLength=40,Padding=new Thickness(7),Margin=new Thickness(0,5,0,0)};
  panel.Children.Add(label);panel.Children.Add(Text("分组",13,"#46546B",12));
  var group=new TextBox{Text=a.Group??"",MaxLength=18,Padding=new Thickness(7),Margin=new Thickness(0,5,0,0)};
  panel.Children.Add(group);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,22,0,0)};
  var del=new Button{Content="移除副本",Foreground=ColorOf("#AD3E29"),Style=(Style)w.FindResource(typeof(Button))};
  var yes=new Button{Content="保存修改",IsDefault=true,Margin=new Thickness(110,0,0,0),Style=del.Style};
  bool remove=false;
  del.Click+=delegate{remove=true;d.Close();};yes.Click+=delegate{d.DialogResult=true;};
  bar.Children.Add(del);bar.Children.Add(yes);panel.Children.Add(bar);
  if(d.ShowDialog()==true){a.Group=group.Text.Trim();a.Label=label.Text.Trim();db.Save();Reload();Status("已保存备注和分组。");}
  else if(remove)Remove(a);
 }
 async void Add(){
  if(busy||!Ask("即将打开官方登录页。请选择另一个 ChatGPT 账号。\n\n登录成功后，管理器将用当前 Windows 用户的 DPAPI 加密保存登录凭据。当前桌面账号保持不变。"))return;
  cancel=new CancellationTokenSource();
  Lock(true,"请在浏览器完成登录。若浏览器未打开，可取消后检查默认浏览器。");
  try{
   Account a=await Task.Run(()=>Client.Login(db,cancel.Token));cancel.Token.ThrowIfCancellationRequested();
   var now=db.Current();
   if(now!=null&&now.Id==a.Id)throw new Problem("登录的是当前账号。请在浏览器切换到另一个账号后重试。");
   if(db.Find(a.Id)!=null&&!Ask("账号 "+a.Email+" 已存在。是否更新其登录凭据？")){Status("已放弃更新。");return;}
   db.Merge(a);db.Save();Reload();Status("已保存 "+a.Email+"。点击「切换」即可使用。");
  }catch(Exception e){try{Reload();}catch{}Status(Error(e),true);}
  finally{cancel.Dispose();cancel=null;Lock(false);}
 }
 async void Refresh(){
  if(busy)return;Lock(true,"正在通过本机 Codex 查询当前账号额度…");
  try{
   Reload();
   if(live==null){Status("当前未登录。可以添加新账号，或切换到已保存的账号。");return;}
   Usage result=await Task.Run(()=>Client.Quota(db.Home,live));
   var fresh=db.Current();if(fresh==null||fresh.Id!=current)throw new Problem("账号已变化，请重新刷新。");
   if(db.Find(current)!=null)live=db.Merge(fresh);
   live.Record(result);
   if(db.Find(current)!=null)db.Save();
   Render();Status(db.Find(current)==null?"当前额度已查询。点击「保存当前」可保留此记录。":"当前额度已查询。各账号到期时会在本地更新预计值。");
  }catch(Exception e){Status(Error(e),true);}
  finally{Lock(false);}
 }
 async void OpenClient(){
  if(busy)return;
  Lock(true,"正在启动 ChatGPT 并检查窗口…");
  try{await Client.LaunchAsync();Status("已检测到 ChatGPT 窗口。");}
  catch(Exception e){Status(Error(e),true);}
  finally{Lock(false);}
 }
 async void Switch(Account a){
  if(busy)return;
  string before=current;
  if(!Ask("切换至 "+a.Name+"（"+a.Email+"）？\n\n请先保存工作并结束运行中的任务。确认后，管理器会将 ChatGPT 切到前台，用 Ctrl+Q 正常退出，保存当前登录，切换后自动重新打开。\n\n切换时请暂时不要操作键盘。本地项目、历史和设置共用。"))return;
  bool switched=false,wasOpen=false,changed=false;
  cancel=new CancellationTokenSource();Lock(true,"正在检查 ChatGPT 窗口…");
  string msg=null;
  try{
  try{
   Client.Folder();
   var actual=db.Current();
   if((actual==null?null:actual.Id)!=before)throw new Problem("当前登录已变化，请刷新。");
   db.Load();
   if(db.Find(a.Id)==null||db.Find(a.Id).Data!=a.Data)throw new Problem("保存的登录已变化，请重试。");
   wasOpen=Client.Inspect().Desktop;
   w.Topmost=false;
   await Client.QuitAsync(cancel.Token,t=>Status(t),delegate{
    Show();
    return MessageBox.Show(w,"ChatGPT 未能正常退出。是否强制结束这个 ChatGPT 窗口所属的主进程并继续切换？\n\n未保存的内容可能丢失，运行中的任务会中断。若有确认框或仍在工作，请选「否」。","确认强制退出 ChatGPT",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
   });
   cancel.Token.ThrowIfCancellationRequested();
   var state=Client.Inspect();
   if(state.Desktop||state.Cli)throw new Problem("客户端已重新打开，已停止切换。");
   Btn("Cancel").Visibility=Visibility.Collapsed;
   db.Switch(before,a.Id);changed=true;Reload();
   Status("已切换登录，正在自动启动 ChatGPT 并检查窗口…");
   await Client.LaunchAsync();
   await Task.Delay(1400);
   var now=db.Current();
   if(now==null||now.Id!=a.Id)throw new Problem("客户端启动后的登录与目标不一致，请核对账号。");
   switched=true;
  }catch(Exception e){msg=Error(e);}
  if(msg!=null){
   try{Reload();}catch{}
   if(!changed&&wasOpen){
    try{
     Btn("Cancel").Visibility=Visibility.Collapsed;
     await Task.Delay(600);
     if(!Client.Inspect().Desktop){Status("正在重新打开原客户端…");await Client.LaunchAsync();}
    }catch{msg+=" 可点击「打开客户端」重试。";}
   }
   Status((changed?"登录文件已更新。":"")+msg,true);
  }
  }finally{cancel.Dispose();cancel=null;Lock(false);}
  if(switched)Status("已重新打开 ChatGPT。额度按上次记录在本地更新。");
 }
 Button ActionButton(string title,Action act,bool primary=false){
  var b=new Button{Content=title,Padding=new Thickness(12,7,12,7),Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center};
  if(primary){b.Background=b.BorderBrush=ColorOf("#087A68");b.Foreground=Brushes.White;}
  b.Click+=delegate{Guard(act);};return b;
 }
 void Render(){
  quotaViews.Clear();
  var cards=Get<StackPanel>("Cards");cards.Children.Clear();
  var list=db.Items.Where(a=>a.Id!=current).OrderBy(a=>a.Group).ThenBy(a=>a.Name).ToList();
  if(live!=null)list.Insert(0,live);
  int accountCount=list.Count+(deepVault==null?0:deepVault.accounts.Count);
  Get<TextBlock>("Count").Text="我的账号   ·   "+accountCount;
  if(live==null)cards.Children.Add(Text("Codex 当前未登录。",14,"#536578",12));
  var menu=new Forms.ContextMenuStrip();
  menu.Items.Add("打开账号管理器",null,delegate{Show();});menu.Items.Add(new Forms.ToolStripSeparator());
  foreach(var a in list){
   bool active=a.Id==current,saved=db.Find(a.Id)!=null;
   var card=new Border{Background=ColorOf(active?"#F2FCF9":"#FFFFFF"),BorderBrush=ColorOf(active?"#A2DCCF":"#DCE3ED"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,4,12),Padding=new Thickness(20,17,20,17)};
   var row=new DockPanel();card.Child=row;cards.Children.Add(card);
   var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,Width=146};
   DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
   if(saved)actions.Children.Add(ActionButton("编辑",()=>Edit(a)));
   if(!active)actions.Children.Add(ActionButton("切换",()=>Switch(a),true));
   else if(!saved)actions.Children.Add(ActionButton("保存当前",()=>Save(a),true));
   var limits=new StackPanel{Width=270,VerticalAlignment=VerticalAlignment.Center};
   DockPanel.SetDock(limits,Dock.Right);row.Children.Add(limits);
   BindUsage(limits,a,active);
   var identity=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};row.Children.Add(identity);
   string info=(active?"●  当前登录":"已保存")+"    /    Codex"+(a.Plan!=""?"    /    "+a.Plan:"")+(string.IsNullOrEmpty(a.Group)?"":"    /    "+a.Group);
   identity.Children.Add(Text(info,12,active?"#05765F":"#596E87"));
   var name=Text(a.Name,16,"#14283D",6);name.FontWeight=FontWeights.SemiBold;name.ToolTip=a.Email;identity.Children.Add(name);
   identity.Children.Add(Text(!string.IsNullOrEmpty(a.Label)?a.Email:saved?"已加密保存":"尚未保存到账号库",12,"#607487",4));
   var item=menu.Items.Add((active?"✓  ":"切换到  ")+a.Name.Replace("&","&&"),null,delegate{Show();Guard(()=>Switch(a));});item.Enabled=!active;
  }
  RenderDeepCards(cards);
  if(accountCount<2){
   var tip=new StackPanel{Margin=new Thickness(4,16,4,8)};
   var title=Text("首次使用",15,"#263F57");title.FontWeight=FontWeights.SemiBold;tip.Children.Add(title);
   tip.Children.Add(Text("点击「添加账号」可添加 Codex 或 DeepSeek。",13,"#4B6077",12));
   tip.Children.Add(Text("Codex 账号通过浏览器授权，DeepSeek 账号通过 API Key 添加。",13,"#4B6077",8));
   tip.Children.Add(Text("切换 Codex 前请结束任务。本地项目、历史与设置共用。",13,"#4B6077",8));
   cards.Children.Add(tip);
  }
  menu.Items.Add(new Forms.ToolStripSeparator());
  menu.Items.Add("查询当前额度",null,delegate{Show();Refresh();});
  menu.Items.Add("退出管理器",null,delegate{if(busy){Show();return;}quitting=true;w.Close();});
  if(tray!=null){var old=tray.ContextMenuStrip;tray.ContextMenuStrip=menu;if(old!=null)old.Dispose();}else menu.Dispose();
 }
 public void Run(bool preview){
  // Avoid blank WPF windows on remote and virtual displays.
  System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
  demo=preview;
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))w=(Window)XamlReader.Load(stream);
  if(demo){
   db=new Store("fake","fake");
   live=new Account{Id="1",Email="studio@example.com",Label="示例账号 A",Plan="PLUS",Group="示例"};
   var example=new Account{Id="2",Email="personal@example.com",Label="示例账号 B",Plan="TEAM",Group="示例"};
   long now=Usage.Now();
   live.Record(new Usage{Checked=now-300,Windows=new[]{new Period{Minutes=300,Reset=now+6600,Remaining=82},new Period{Minutes=10080,Reset=now+345600,Remaining=64}}});
   example.Record(new Usage{Checked=now-1320,Blocked=true,Windows=new[]{new Period{Minutes=300,Reset=now-1200,Remaining=0},new Period{Minutes=10080,Reset=now+582000,Remaining=73}}});
   db.Items.Add(live);db.Items.Add(example);
   Render();Status("到期自动更新预计值，不联网。需要实际余额时请查询当前额度。");
   w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-10000;w.Top=-10000;w.Show();w.UpdateLayout();
   var view=(FrameworkElement)w.Content;
   var image=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(view);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var f=File.Create("preview.png"))png.Save(f);
   w.Close();return;
  }
#if SMOKE
  db=new Store(AppDomain.CurrentDomain.BaseDirectory,AppDomain.CurrentDomain.BaseDirectory);
#else
  db=Store.Local();Client.Folder();
  try{deepVault=new DeepVault(db.Root);}catch{deepLoadFailed=true;}
#endif
  if(!Path.IsPathRooted(db.Home)||!Directory.Exists(db.Home))throw new Problem("请先启动一次桌面客户端。");
  var config=Path.Combine(db.Home,"config.toml");
  if(File.Exists(config)&&Regex.IsMatch(File.ReadAllText(config),@"(?m)^\s*cli_auth_credentials_store\s*=\s*['""](?!file['""])"))throw new Problem("此工具仅支持 Codex 文件登录模式。未更改你的配置。");
  tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="Codex 账号管理器",Visible=true};
  tray.DoubleClick+=delegate{Show();};

  Btn("Launch").Click+=delegate{OpenClient();};
  Btn("Refresh").Click+=delegate{Refresh();};
  Btn("Add").Click+=delegate{Guard(ChooseAccountType);};
  Btn("HideBtn").Click+=delegate{w.Hide();};
  Btn("QuitBtn").Click+=delegate{if(busy){Status("操作进行中，完成或取消后即可退出。");return;}quitting=true;w.Close();};
  Btn("Cancel").Click+=delegate{if(cancel!=null)cancel.Cancel();};
  w.Closing+=(sender,e)=>{if(!quitting){e.Cancel=true;w.Hide();}};
  w.Closed+=delegate{tray.Visible=false;tray.Dispose();};
  w.Title="Codex 账号管理器  1.4.1";
#if SMOKE
  var simulated=new Account{Id="test",Email="test@example.com",Plan="TEAM"};
  simulated.Record(new Usage{Checked=Usage.Now()-60,Blocked=true,Windows=new[]{
    new Period{Minutes=300,Remaining=0,Reset=Usage.Now()+3},
    new Period{Minutes=10080,Remaining=73,Reset=Usage.Now()+600}
  }});
  db.Items.Add(simulated);Render();
#else
  Reload();Status(live==null?"点击「添加账号」开始。":"到期自动更新预计值，不联网。需要实际余额时请查询当前额度。");
#endif
  var clock=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  clock.Tick+=delegate{TickUsage();};
  w.Activated+=delegate{TickUsage();};
  w.Closed+=delegate{clock.Stop();};
  clock.Start();
#if SMOKE
  w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-10000;w.Top=-10000;w.ShowInTaskbar=false;
  w.ContentRendered+=async delegate{
   var card=(Border)Get<StackPanel>("Cards").Children.OfType<Border>().First();
   var panel=(StackPanel)((DockPanel)card.Child).Children[1];
   Func<string> lines=()=>string.Join("\n",panel.Children.OfType<TextBlock>().Select(x=>x.Text));
   var before=lines();
   w.Hide();
   await Task.Delay(4400);
   var after=lines();
   Console.WriteLine("Tray="+tray.Visible+" Hidden="+!w.IsVisible+" Before="+before.Contains("服务提示")+" Estimate="+after.Contains("5 小时预计剩余 100%")+" Week="+after.Contains("每周剩余 73%")+" OldWarningGone="+!after.Contains("服务提示")+" Busy="+busy);
   quitting=true;w.Close();
  };
#endif
#if SMOKE
  new Application().Run(w);
#else
  using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,WakeName)){
   var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
   t.Tick+=delegate{if(wake.WaitOne(0))Show();};
   w.Loaded+=delegate{if(!t.IsEnabled){t.Start();w.Dispatcher.BeginInvoke(new Action(Show));}};
   new Application().Run(w);
   t.Stop();
  }
#endif
 }
 [STAThread] public static int Main(string[] args){
  bool preview=args.Length==1&&args[0]=="--preview";
  bool first;
#if SMOKE
  using(var m=new Mutex(true,@"Local\CodexAccounts_test_clock",out first)){
#else
  using(var m=new Mutex(true,@"Local\CodexAccounts_v1"+(preview?"Preview":""),out first)){
#endif
   if(!first){if(!preview)WakeExisting();return 0;}
   try{new Manager().Run(preview);return 0;}
   catch(Exception e){
#if SMOKE
    Console.WriteLine(e.GetType().Name+e.StackTrace);
#else
    if(preview)Console.WriteLine(e);else MessageBox.Show(Error(e),"Codex 账号管理器");
#endif
    return 1;
   }
  }
 }
}



using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

partial class Client {
 [ComImport,Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
 class ActivationManager {}
 [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IActivate {
  [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string args,uint flags,out uint pid);
 }
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern uint SendInput(uint n,KeyInput[] inputs,int size);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr wp,IntPtr lp);
 [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid,ref GuiInfo info);
 [StructLayout(LayoutKind.Sequential)]
 struct GuiInfo {
  public int size,flags;
  public IntPtr active,focus,capture,menu,move,caret;
  public int l,t,r,b;
 }
 static bool RequestQuit(State s){
  int id;uint tid=GetWindowThreadProcessId(s.Window,out id);
  var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
  if(tid==0||id!=s.Pid||!GetGUIThreadInfo(tid,ref info)||info.active!=s.Window||info.menu!=IntPtr.Zero)return false;
  var target=info.focus==IntPtr.Zero?s.Window:info.focus;
  if(GetWindowThreadProcessId(target,out id)!=tid||id!=s.Pid||!Ready(s))return false;
  int size=Marshal.SizeOf(typeof(KeyInput));
  if(SendInput(1,new[]{Key(17,false)},size)!=1)return false;
  try{
   Thread.Sleep(55);
   if(GetForegroundWindow()!=s.Window||GetAsyncKeyState(17)>=0||!GetGUIThreadInfo(tid,ref info)||info.active!=s.Window||info.menu!=IntPtr.Zero)return false;
   if(!PostMessage(target,0x100,new IntPtr(81),new IntPtr(0x100001)))return false;
   PostMessage(target,0x101,new IntPtr(81),new IntPtr(unchecked((int)0xC0100001)));
   Thread.Sleep(100);
   return true;
  }finally{SendInput(1,new[]{Key(17,true)},size);}
 }
 // The x64 INPUT union is 32 bytes, with KEYBDINPUT beginning at offset 8.
 [StructLayout(LayoutKind.Explicit,Size=40)]
 struct KeyInput {
  [FieldOffset(0)]public uint type;
  [FieldOffset(8)]public ushort vk;
  [FieldOffset(12)]public uint flags;
 }
 static KeyInput Key(ushort code,bool up){return new KeyInput{type=1,vk=code,flags=up?2u:0u};}
 static readonly int session=Process.GetCurrentProcess().SessionId;
 internal class State {
  public bool Desktop,Cli;
  public IntPtr Window;
  public int Pid;
 }
 internal static State Inspect(){
  var result=new State();
#if MOCK_DESKTOP
  string app=Path.Combine(Environment.CurrentDirectory,"TestDesktop.exe");
  string[] names={"TestDesktop","TestCodexCli"};
#else
  string app=Path.Combine(Folder(),"ChatGPT.exe");
  string[] names={"ChatGPT","codex"};
#endif
  foreach(string name in names)foreach(var p in Process.GetProcessesByName(name))using(p){
   try{
    if(p.SessionId!=session||p.HasExited)continue;
    if(name==names[1]){result.Cli=true;continue;}
    var path=p.MainModule.FileName;
    if(!string.Equals(path,app,StringComparison.OrdinalIgnoreCase)){
     if(path.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0)throw new Problem("检测到不同版本的 ChatGPT，请先完成更新。");
     continue;
    }
    result.Desktop=true;
    var h=p.MainWindowHandle;
    if(h!=IntPtr.Zero&&IsWindowVisible(h)){result.Window=h;result.Pid=p.Id;}
   }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){
    if(!p.HasExited)throw new Problem("无法核实客户端进程，已停止操作。请使用相同的 Windows 权限运行。");
   }
  }
  return result;
 }
 internal static void Activate(bool fallback){
#if MOCK_DESKTOP
  Process.Start(Path.Combine(Environment.CurrentDirectory,"TestDesktop.exe"));
#else
  Folder();
  if(fallback){
   string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
   using(Process.Start(shell,@"shell:AppsFolder\"+Family+"!App")){}
   return;
  }
  var manager=(IActivate)new ActivationManager();
  try{
   uint pid;int hr=manager.ActivateApplication(Family+"!App",null,0,out pid);
   if(hr<0)Marshal.ThrowExceptionForHR(hr);
  }finally{Marshal.ReleaseComObject(manager);}
#endif
 }
 static void Focus(IntPtr h){
  if(IsIconic(h))ShowWindowAsync(h,9);
  SetForegroundWindow(h);
 }
 public static async Task LaunchAsync(){
  var s=Inspect();
  if(s.Window!=IntPtr.Zero){Focus(s.Window);return;}
  for(int attempt=0;attempt<2;attempt++){
   try{Activate(attempt==1);}catch(Exception){if(attempt==0)continue;break;}
   for(int i=0;i<48;i++){
    await Task.Delay(250);
    s=Inspect();
    if(s.Window!=IntPtr.Zero){Focus(s.Window);return;}
   }
  }
  throw new Problem("未检测到 ChatGPT 窗口。可点击「打开客户端」重试。");
 }
 static bool Ready(State s){
  foreach(int key in new[]{16,17,18,91,92,81})if(GetAsyncKeyState(key)<0)return false;
  int id;
  return s.Window!=IntPtr.Zero&&GetWindowThreadProcessId(s.Window,out id)!=0&&id==s.Pid&&
   !IsIconic(s.Window)&&IsWindowVisible(s.Window)&&GetForegroundWindow()==s.Window;
 }
 static void ConfirmStop(State first,Func<bool> approve,CancellationToken ct){
  ct.ThrowIfCancellationRequested();
  var now=Inspect();
  if(!now.Desktop)return;
  if(first.Pid==0||now.Pid!=first.Pid||first.Window!=now.Window)
   throw new Problem("窗口已变化，已停止切换。");
  using(var target=Process.GetProcessById(first.Pid)){
   var handle=target.Handle;
   if(!approve())throw new OperationCanceledException();
   ct.ThrowIfCancellationRequested();
   if(target.HasExited)return;
   now=Inspect();
   if(now.Pid!=first.Pid||now.Window!=first.Window||target.SessionId!=session)
    throw new Problem("窗口已变化，已停止切换。");
   target.Kill();
  }
 }
 public static async Task QuitAsync(CancellationToken ct,Action<string> status,Func<bool> approve){
  var s=Inspect();
  bool prompted=false;
  if(s.Desktop){
   if(s.Window==IntPtr.Zero){
    status("正在从托盘唤回 ChatGPT…");
    await LaunchAsync();
    ct.ThrowIfCancellationRequested();
    s=Inspect();
   }
   if(s.Window==IntPtr.Zero)throw new Problem("无法定位 ChatGPT 窗口，未切换。");
   Focus(s.Window);
   const int focusAttempts=40;
   for(int i=0;i<focusAttempts&&!Ready(s);i++){
    if(i==10)status("请让 ChatGPT 窗口保持在前台，管理器会自动请求退出。");
    await Task.Delay(100,ct);
   }
   await Task.Delay(150,ct);
   ct.ThrowIfCancellationRequested();
   if(!Ready(s)||!RequestQuit(s)){
    prompted=true;ConfirmStop(s,approve,ct);
   }
   status("正在等待 ChatGPT 正常退出。如有确认框，请处理后继续。");
  }
  var initial=s;
  int idle=0;
  for(int i=0;i<180;i++){
   await Task.Delay(250,ct);
   s=Inspect();
   if(i==47&&!prompted&&s.Desktop&&initial.Pid!=0&&s.Pid==initial.Pid){
    prompted=true;ConfirmStop(initial,approve,ct);
   }
   if(!s.Desktop&&!s.Cli){if(++idle>=3)return;}else idle=0;
   if(!s.Desktop&&s.Cli&&i>=10)status("正在等待 Codex 后台任务退出。独立的命令行或 IDE 会话也会阻止切换。");
  }
  throw new Problem(s.Desktop?"ChatGPT 未响应默认退出快捷键 Ctrl+Q，已保留原登录。":"另有 Codex 进程仍在运行，未更改登录。请先结束相关命令行或 IDE 会话。");
 }
}



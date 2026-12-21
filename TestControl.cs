using System;
using System.Threading;
class TestControl {
 [STAThread] static int Main(){
  try{
#if MOCK_DESKTOP
   Environment.CurrentDirectory=AppDomain.CurrentDomain.BaseDirectory;
   int approvals=0;
   Func<bool> confirm=delegate{approvals++;return true;};
   System.IO.File.WriteAllText("quit-ok.txt","");
   Client.LaunchAsync().GetAwaiter().GetResult();
   var a=Client.Inspect();Console.WriteLine("started "+a.Pid);
   Thread.Sleep(400);
   Client.QuitAsync(CancellationToken.None,delegate(string x){},confirm).GetAwaiter().GetResult();
   if(System.IO.File.ReadAllText("quit-ok.txt").Length+approvals!=1||Client.Inspect().Desktop)throw new Exception("still running");
   Console.WriteLine("PASS verified quit");
   Client.LaunchAsync().GetAwaiter().GetResult();
   var b=Client.Inspect();if(b.Pid==a.Pid||b.Window==IntPtr.Zero)throw new Exception("no restart");
   Console.WriteLine("PASS restarted "+b.Pid);
   Client.QuitAsync(CancellationToken.None,delegate(string x){},confirm).GetAwaiter().GetResult();
   if(System.IO.File.ReadAllText("quit-ok.txt").Length+approvals!=2)throw new Exception("missing quit");
   Console.WriteLine("Shortcut exits="+(2-approvals)+" confirmed fallback exits="+approvals);
#else
   var a=Client.Inspect();if(a.Window==IntPtr.Zero)throw new Exception("No existing app");
   Client.Activate(false);
   Thread.Sleep(1200);
   Console.WriteLine("PASS activation returned; existing window present="+(Client.Inspect().Window==a.Window));
#endif
   return 0;
  }catch(Exception ex){System.IO.File.WriteAllText("testout.txt",ex.GetType().Name+" "+ex.Message);Console.WriteLine(ex.GetType().Name+" "+ex.Message);return 1;}
 }
}




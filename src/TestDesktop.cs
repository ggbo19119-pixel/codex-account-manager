using System;
using System.Windows.Forms;
using System.IO;
class Fake : Form {
 static void Log(string msg){File.AppendAllText("mocklog.txt",DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+Environment.NewLine);}
 protected override bool ProcessCmdKey(ref Message m,Keys k){
  if(k==(Keys.Control|Keys.Q)){Log("Ctrl+Q");File.AppendAllText("quit-ok.txt","1");Close();return true;}
  if((k&Keys.KeyCode)==Keys.Q)Log("Q without ctrl");
  if((k&Keys.KeyCode)==Keys.ControlKey)Log("ctrl");
  return base.ProcessCmdKey(ref m,k);
 }
 [STAThread] static void Main(){
  var window=new Fake{Text="自动重启测试（模拟窗口）",Width=320,Height=90,KeyPreview=true,ShowInTaskbar=true,StartPosition=FormStartPosition.CenterScreen};
  window.ImeMode=ImeMode.Disable; window.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Q)Log("Q pressed ctrl="+e.Control);};
  var timer=new Timer{Interval=25000};timer.Tick+=delegate{Log("timeout");window.Close();};timer.Start();
  Log("start");Application.Run(window);
 }
}





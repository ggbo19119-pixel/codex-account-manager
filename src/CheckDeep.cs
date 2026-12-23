using System;
using System.IO;
using System.Linq;
using System.Text;
class CheckDeep {
 static void Main(){
  string dir=Path.Combine(Environment.CurrentDirectory,"deep-test-"+Guid.NewGuid().ToString("N"));
  string entry="{\"currency\":\"CNY\",\"total_balance\":\"110.00\",\"granted_balance\":\"10.00\",\"topped_up_balance\":\"100.00\"}";
  var r=DeepResult.Parse("{\"is_available\":true,\"balance_infos\":["+entry+","+entry.Replace("CNY","USD")+"]}");
  if(r.balance_infos.Length!=2||r.is_available!=true||r.balance_infos[0].granted_balance!="10.00")throw new Exception();
  if(DeepResult.Parse("{\"is_available\":false,\"balance_infos\":[]}").is_available!=false)throw new Exception();
  try{DeepResult.Parse("{}");throw new Exception();}catch(FormatException){}
  var v=new DeepVault(dir);
  v.accounts.Add(new DeepAccount{Name="Sample",Key="fake-key-for-test",Result=r});v.Save(v.accounts);
  if(Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dir,"deepseek.dpapi"))).Contains("fake-key-for-test"))throw new Exception();
  var db=new DeepVault(dir);
  if(db.accounts.Single().Result.balance_infos[1].currency!="USD"||db.accounts.Single().Key!="fake-key-for-test")throw new Exception();
  db.accounts.Clear();db.Save(db.accounts);if(new DeepVault(dir).accounts.Count!=0)throw new Exception();
  Directory.Delete(dir,true);
  Console.WriteLine("PASS: multi-currency, unavailable status, malformed response, DPAPI, reload, remove");
 }
}

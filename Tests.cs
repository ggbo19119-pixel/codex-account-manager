using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Linq;
class Tests{
 static long Time(int year,int month,int day,int hour,int minute){
  return new DateTimeOffset(new DateTime(year,month,day,hour,minute,0,DateTimeKind.Local)).ToUnixTimeSeconds();
 }
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static Account Make(string n,string rev){
  string jwt="header."+Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"email\":\""+n+"@example.com\",\"sub\":\"subject-"+n+"\"}")).TrimEnd('=').Replace('/','_').Replace('+','-')+".sig";
  return Account.Parse(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new{auth_mode="chatgpt",tokens=new{account_id=n,access_token="fake",refresh_token=rev,id_token=jwt}})));
 }
 public static void Main(){
  var path=Path.Combine(Environment.CurrentDirectory,"test-"+Guid.NewGuid().ToString("N"));
  var s=new Store(Path.Combine(path,"home"),Path.Combine(path,"data"));
  Store.PrivateDir(s.Home);
  var a=Make("alice","one");var b=Make("bob","two");var a2=Make("alice","rotated");
  b.Label="备用";b.Group="个人";b.Quota="5h";b.Updated="now";
  s.Merge(b);s.Save();s.Load();
  Check(s.Find(b.Id).Label=="备用"&&!Encoding.UTF8.GetString(File.ReadAllBytes(s.Vault)).Contains(b.Data),"DPAPI roundtrip and metadata");
  Store.Atomic(s.Live,Convert.FromBase64String(a.Data));s.Switch(a.Id,b.Id);
  Check(s.Current().Id==b.Id&&s.Find(a.Id).Data==a.Data,"switch with automatic backup");
  s.Switch(b.Id,a.Id);Check(s.Current().Data==a.Data,"restore original bytes");
  Store.Atomic(s.Live,Convert.FromBase64String(a2.Data));s.Switch(a.Id,b.Id);s.Switch(b.Id,a.Id);
  Check(s.Current().Data==a2.Data,"rotated credentials preserved");
  try{s.Switch("wrong",b.Id);throw new Exception();}catch(Problem){Check(s.Current().Data==a2.Data,"changed account abort");}
  s.Find(b.Id).Data=a.Data;
  try{s.Switch(a.Id,b.Id);throw new Exception();}catch(Problem){Check(s.Current().Data==a2.Data,"target mismatch abort");}
  var bytes=File.ReadAllBytes(s.Vault);bytes[bytes.Length-2]^=1;File.WriteAllBytes(s.Vault,bytes);
  try{s.Load();throw new Exception();}catch(CryptographicException){Check(s.Current().Data==a2.Data,"damaged vault rejected");}
  Check(Period.Read(Store.Json("{\"usedPercent\":43,\"windowDurationMins\":300}")).Line(0).Contains("57%"),"quota arithmetic");
  long at=Time(2024,5,10,8,0),reset=Time(2024,5,10,9,0),week=Time(2024,5,16,12,0);
  string raw="5 小时剩余 0%   ·   05/10 09:00 重置\n每周剩余 73%   ·   05/16 12:00 重置\n服务提示常规用量暂不可用";
  var u=Usage.FromLegacy("05/10 08:00",raw,at);
  Check(string.Join("\n",u.Lines(reset-1))==raw,"legacy before reset");
  Check(u.Lines(reset).SequenceEqual(new[]{"5 小时预计剩余 100%","每周剩余 73%   ·   05/16 12:00 重置"}),"at reset and old warning gone");
  Check(u.Lines(reset+600).SequenceEqual(u.Lines(reset))&&u.Lines(week).All(v=>v.Contains("预计剩余 100%")),"resume and weekly reset");
  Check(Usage.FromLegacy("05/10 08:00",raw,reset+1200).Lines(reset+1200).SequenceEqual(u.Lines(reset)),"reopen from old cache");
  var nye=Usage.FromLegacy("12/31 23:59","5 小时剩余 0%   ·   01/01 00:01 重置",Time(2027,1,1,0,0));
  Check(!nye.Expired(Time(2027,1,1,0,0))&&nye.Expired(Time(2027,1,1,0,1)),"December to January");
  var unknown=Usage.FromLegacy("05/10 08:00","5 小时剩余 0%",at);
  Check(!unknown.Expired(week)&&unknown.Lines(week).Single()=="5 小时剩余 0%"&&Usage.FromLegacy("invalid","broken",at)==null,"no invented reset");
  var api=Usage.FromResponse(Store.Json("{\"primary\":{\"usedPercent\":100,\"windowDurationMins\":300,\"resetsAt\":"+(reset+41)+"},\"secondary\":{\"usedPercent\":27,\"windowDurationMins\":10080,\"resetsAt\":"+week+"}}"),true,at);
  Check(!api.Expired(reset+40)&&api.Expired(reset+41),"unix seconds, exact boundary");
  s.Find(b.Id).Record(api);s.Save();s.Load();
  Check(s.Find(b.Id).Snapshot.Lines(reset+41).First().Contains("预计")&&!s.Find(b.Id).Snapshot.Lines(reset+40).First().Contains("预计"),"DPAPI snapshot and clock correction");
  Check(s.Current().Data==a2.Data,"display does not change live login");
  Directory.Delete(path,true);
 }
}


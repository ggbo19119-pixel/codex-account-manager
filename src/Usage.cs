using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Obj=System.Collections.Generic.Dictionary<string,object>;

class Period {
 public int Minutes;
 public long Reset;
 public double Remaining;
 public static Period Read(Obj v){
  if(v==null)return null;
  if(!v.ContainsKey("usedPercent")||v["usedPercent"]==null)throw new Problem("服务未返回已用额度。");
  int m;long t;
  int.TryParse(Store.Val(v,"windowDurationMins"),out m);
  long.TryParse(Store.Val(v,"resetsAt"),out t);
  return new Period{Minutes=m,Reset=t>0&&t<253402200000L?t:0,Remaining=Math.Min(100,Math.Max(0,100-Convert.ToDouble(v["usedPercent"])))};
 }
 public bool Passed(long now){return Reset>0&&now>=Reset;}
 public string Line(long now){
  int m=Minutes;
  string label=m==10080?"每周":m<=0?"周期":m%1440==0?m/1440+" 天":m%60==0?m/60+" 小时":m+" 分钟";
  if(Passed(now))return label+"预计剩余 100%";
  return label+"剩余 "+Remaining.ToString("0.#")+"%"+(Reset>0?"   ·   "+Usage.Local(Reset)+" 重置":"");
 }
}

class Usage {
 public long Checked;
 public Period[] Windows;
 public bool Blocked;
 public static long Now(){return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}
 public static string Local(long t){return DateTimeOffset.FromUnixTimeSeconds(t).ToLocalTime().ToString("MM'/'dd HH':'mm");}
 public static Usage FromResponse(Obj q,bool blocked,long at){
  var periods=new List<Period>();
  foreach(string key in new[]{"primary","secondary"}){
   object value;
   if(q.TryGetValue(key,out value)&&value is Obj)periods.Add(Period.Read((Obj)value));
  }
  return new Usage{Checked=at,Windows=periods.ToArray(),Blocked=blocked};
 }
 public bool Expired(long now){return Windows.Any(p=>p.Passed(now));}
 // Versions up to 1.2 only kept MM/dd HH:mm strings. Resolve the year relative
 // to the last observation, including a reset across the December boundary.
 static bool ParseTime(string text,int year,out DateTime time){
  return DateTime.TryParseExact(year.ToString(CultureInfo.InvariantCulture)+"/"+text,
    "yyyy/MM/dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out time);
 }
 static long Unix(DateTime time){return new DateTimeOffset(DateTime.SpecifyKind(time,DateTimeKind.Local)).ToUnixTimeSeconds();}
 public static Usage FromLegacy(string updated,string quota,long now){
  if(string.IsNullOrEmpty(updated)||string.IsNullOrEmpty(quota))return null;
  var local=DateTimeOffset.FromUnixTimeSeconds(now).LocalDateTime;
  DateTime at;
  if(!ParseTime(updated,local.Year,out at)||at>local.AddMinutes(2)){
   if(!ParseTime(updated,local.Year-1,out at))return null;
  }
  var list=new List<Period>();bool blocked=false;
  foreach(string raw in quota.Split('\n')){
   string text=raw.Trim();
   if(text=="服务提示常规用量暂不可用"){blocked=true;continue;}
   var match=Regex.Match(text,@"^(每周|周期|(\d+)\s*(小时|分钟|天))剩余\s*([0-9]+(?:[.,][0-9]+)?)%(?:\s*·\s*(\d{2}/\d{2} \d{2}:\d{2})\s*重置)?$");
   if(!match.Success)return null;
   double remaining;int m;
   if(!double.TryParse(match.Groups[4].Value.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out remaining)||remaining>100)return null;
   if(match.Groups[1].Value=="每周")m=10080;
   else if(match.Groups[1].Value=="周期")m=0;
   else {
    if(!int.TryParse(match.Groups[2].Value,out m)||m>1000000)return null;
    m*=match.Groups[3].Value=="小时"?60:match.Groups[3].Value=="天"?1440:1;
   }
   long reset=0;
   if(match.Groups[5].Success){
    DateTime t;string date=match.Groups[5].Value;
    if(!ParseTime(date,at.Year,out t))return null;
    if(t.Month==1&&at.Month==12&&!ParseTime(date,at.Year+1,out t))return null;
    if(t.Month==12&&at.Month==1&&!ParseTime(date,at.Year-1,out t))return null;
    reset=Unix(t);
   }
   list.Add(new Period{Minutes=m,Remaining=remaining,Reset=reset});
  }
  return new Usage{Checked=Unix(at),Windows=list.ToArray(),Blocked=blocked};
 }
 public IEnumerable<string> Lines(long now){
  if(Windows.Length==0)yield return "此套餐未返回周期额度";
  foreach(var p in Windows)yield return p.Line(now);
  if(Blocked&&!Expired(now))yield return "服务提示常规用量暂不可用";
 }
}



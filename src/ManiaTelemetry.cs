using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DragonCompanion {
// Only selected numeric game fields survive parsing. Never retain usernames,
// credentials, raw responses or beatmap paths in application history or logs.
public sealed class ManiaFrame {
 public bool Connected,Mania,Playing,Ranking,Replay;
 public int Keys;
 public double? Accuracy,PP;
 public string ResultId="";
 public long Hits;
 public DateTime Received=DateTime.UtcNow;
 public static double? Number(Dictionary<string,object> obj,string name,double max){try{object value=Json.Get(obj,name);if(value==null)return null;double n=Convert.ToDouble(value,CultureInfo.InvariantCulture);return !double.IsNaN(n)&&!double.IsInfinity(n)&&n>=0&&n<=max?(double?)n:null;}catch{return null;}}
 public static ManiaFrame Parse(string json){
  var root=Json.Read(json);if(root==null||Json.Obj(root,"state")==null)throw new InvalidDataException("Invalid local game data");
  var state=Json.Obj(root,"state");var beatmap=Json.Obj(root,"beatmap");var play=Json.Obj(root,"play");var result=Json.Obj(root,"resultsScreen");
  int number=(int)(Json.Num(state,"number")??-1);string name=Json.Str(state,"name").ToLowerInvariant();
  bool playing=number==2||name=="play"||name=="playing";bool ranking=number==7||name.Contains("result")||name.Contains("ranking");
  var mode=Json.Obj(playing?play:ranking?result:beatmap,"mode")??Json.Obj(Json.Obj(root,"settings"),"mode");
  var frame=new ManiaFrame{Connected=true,Playing=playing,Ranking=ranking,Mania=Json.Num(mode,"number")==3||Json.Str(mode,"name").Equals("mania",StringComparison.OrdinalIgnoreCase),Replay=Json.Get(play,"isReplay") is bool&&(bool)Json.Get(play,"isReplay")};
  var cs=Json.Obj(Json.Obj(beatmap,"stats"),"cs");var count=Number(cs,"converted",18);if(!count.HasValue||count.Value<1)count=Number(cs,"original",18);
  if(count.HasValue&&Math.Abs(count.Value-Math.Round(count.Value))<.01)frame.Keys=(int)Math.Round(count.Value);
  var mods=Json.Obj(playing?play:ranking?result:play,"mods");var match=Regex.Match(Json.Str(mods,"name"),@"(?<![0-9])([1-9])K",RegexOptions.IgnoreCase);if(match.Success)frame.Keys=int.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);
  // Results only: never substitute account PP or a cached live-play estimate.
  frame.Accuracy=Number(result,"accuracy",100);frame.PP=Number(Json.Obj(result,"pp"),"current",1000000);
  var hits=Json.Obj(result,"hits");foreach(string key in new[]{"0","50","100","300","geki","katu"})frame.Hits+=(long)(Number(hits,key,10000000)??0);
  frame.ResultId=Json.Str(result,"scoreId")+"|"+Json.Str(result,"createdAt")+"|"+Json.Str(result,"score")+"|"+Json.Str(result,"accuracy")+"|"+frame.Hits;
  return frame;
 }
 public string Summary {get{return "ACC "+(Accuracy.HasValue?Accuracy.Value.ToString("0.00",CultureInfo.InvariantCulture)+"%":"—")+"  ·  PP "+(PP.HasValue?PP.Value.ToString("0.00",CultureInfo.InvariantCulture)+"（估算）":"等待计算");}}
}
public sealed class ManiaSession {
 bool armed;string baseline="",candidate="",delivered="";int confirmations;
 public ManiaFrame Result {get;private set;}
 public void Reset(){armed=false;baseline=candidate=delivered="";confirmations=0;Result=null;}
 public ManiaFrame Apply(ManiaFrame frame){
  if(!frame.Connected||!frame.Mania||frame.Replay){Reset();return null;}
  if(frame.Playing){if(!armed){baseline=frame.ResultId;Result=null;}armed=true;candidate="";confirmations=0;return null;}
  if(!frame.Ranking){armed=false;candidate="";confirmations=0;return null;}
  if(!armed||frame.ResultId==baseline||frame.Hits<=0||!frame.Accuracy.HasValue)return null;
  if(candidate!=frame.ResultId){candidate=frame.ResultId;confirmations=1;return null;}
  confirmations++;if(confirmations<2)return null;bool correction=Result!=null&&!Result.PP.HasValue&&frame.PP.HasValue;Result=frame;
  if(delivered==candidate&&!correction)return null;delivered=candidate;return frame;
 }
}
public sealed class ManiaTelemetry {
 volatile ManiaFrame incoming;ManiaFrame applied;int busy,epoch;bool enabled;DateTime next=DateTime.MinValue;
 public readonly ManiaSession Session=new ManiaSession();
 public ManiaFrame Current {get;private set;}
 ManiaFrame pending;
 public bool Connected {get{return Current!=null&&Current.Connected&&(DateTime.UtcNow-Current.Received).TotalSeconds<7;}}
 public int DetectedKeys {get{return Connected&&Current.Mania?Current.Keys:0;}}
 public string Status {get{return !Connected?"数据服务未连接 · 点击下载安装或启动数据服务":!Current.Mania?"已连接 · 等待 osu!mania 谱面":DetectedKeys<4||DetectedKeys>8?"已连接 · 当前轨道数不在支持的 4K～8K 范围":"已连接 · 自动识别 "+DetectedKeys+"K";}}
 public void Stop(){enabled=false;Interlocked.Increment(ref epoch);incoming=null;applied=null;Current=null;pending=null;Session.Reset();next=DateTime.MinValue;}
 public ManiaFrame TakeResult(){var result=pending;pending=null;return result;}
 public void Poll(bool active){
  if(!active){if(enabled)Stop();return;}enabled=true;
  var update=incoming;if(update!=null&&!ReferenceEquals(update,applied)){applied=update;Current=update;var result=Session.Apply(update);if(result!=null)pending=result;}
  if(!Connected&&Current!=null){Session.Reset();pending=null;}
  if(DateTime.UtcNow<next||Interlocked.CompareExchange(ref busy,1,0)!=0)return;
  next=DateTime.UtcNow.AddSeconds(Connected?1:5);int token=epoch;
  Task.Run(()=>{ManiaFrame frame;try{frame=ManiaFrame.Parse(ReadLocal());}catch{frame=new ManiaFrame();}if(token==epoch)incoming=frame;Interlocked.Exchange(ref busy,0);});
 }
 public static string ReadLocal(){
  var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:24050/json/v2");request.Proxy=null;request.AllowAutoRedirect=false;request.Timeout=1500;request.ReadWriteTimeout=1500;
  using(var response=(HttpWebResponse)request.GetResponse())using(var stream=response.GetResponseStream())using(var output=new MemoryStream()){
   var buffer=new byte[8192];int count;while((count=stream.Read(buffer,0,buffer.Length))>0){if(output.Length+count>1024*1024)throw new InvalidDataException("Local game response too large");output.Write(buffer,0,count);}return Encoding.UTF8.GetString(output.ToArray());
  }
 }
}
}

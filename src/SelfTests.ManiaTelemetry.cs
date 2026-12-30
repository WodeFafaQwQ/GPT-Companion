using System;
using System.Collections.Generic;
namespace DragonCompanion {
public static partial class SelfTests {
 static string ManiaFixture(int state,int keys,string date,double acc,double? pp,int mode=3,string mods=""){
  return Json.Encode(new{state=new{number=state,name=state==2?"play":state==7?"resultScreen":"songSelect"},beatmap=new{mode=new{number=mode},stats=new{cs=new{original=keys,converted=keys}}},play=new{mode=new{number=mode},mods=new{name=mods}},resultsScreen=new{mode=new{number=mode},score=1000000,createdAt=date,accuracy=acc,pp=new{current=pp},hits=new Dictionary<string,int>{{"geki",100},{"300",10}}},profile=new{pp=99999}});
 }
 static void TestManiaTelemetry(){
  foreach(int count in new[]{4,5,6,7,8}){var frame=ManiaFrame.Parse(ManiaFixture(2,count,"old",98.76,120));Check(frame.Mania&&frame.Keys==count&&frame.Playing,"Mania telemetry reads "+count+"K independently of saved bindings");}
  var overrideFrame=ManiaFrame.Parse(ManiaFixture(2,7,"old",98.76,120,3,"4KHD"));Check(overrideFrame.Keys==4,"Key mods override beatmap CS");
  var s=new ManiaSession();var old=ManiaFrame.Parse(ManiaFixture(7,4,"old",90,5));Check(s.Apply(old)==null&&s.Result==null,"Opening an old score without playing does not announce a new result");
  s.Apply(ManiaFrame.Parse(ManiaFixture(2,4,"old",90,5)));Check(s.Apply(old)==null,"First ranking payload cannot replay the previous result");
  var result=ManiaFrame.Parse(ManiaFixture(7,4,"new",99.12,null));Check(s.Apply(result)==null,"Results wait for consecutive matching game samples");
  Check(s.Apply(result)==result&&s.Result.PP==null,"ACC can be shown while PP is still unavailable");
  Check(s.Apply(result)==null,"Repeated ranking samples do not repeat completion notifications");
  var calculated=ManiaFrame.Parse(ManiaFixture(7,4,"new",99.12,123.45));Check(s.Apply(calculated)==calculated&&s.Result.PP==123.45,"Delayed PP updates the same result without substituting account PP");
  Check(s.Apply(calculated)==null,"Stable calculated PP does not keep reopening the result bubble");
  Check(ManiaFrame.Parse(ManiaFixture(7,4,"new",.5,0)).Summary.Contains("0.50%"),"Low percentage ACC is not incorrectly multiplied by one hundred");
  Check(!ManiaFrame.Parse(ManiaFixture(7,4,"new",101,-1)).Accuracy.HasValue,"Out-of-range ACC is rejected");
  Check(!ManiaFrame.Parse(ManiaFixture(7,4,"new",99,-1)).PP.HasValue,"Invalid PP stays unavailable rather than appearing as a valid zero");
  s.Apply(new ManiaFrame());Check(s.Result==null&&s.Apply(calculated)==null,"Disconnect clears stale results and requires a new observed play");
  var nonMania=ManiaFrame.Parse(ManiaFixture(2,4,"old",99,100,0));Check(!nonMania.Mania,"Other osu rulesets do not masquerade as mania");
  var settings=new Settings{OsuManiaKeys=7};var profile=new OsuManiaProfile(settings);Check(profile.CurrentKeys.Length==7,"Offline mode retains the saved manual lane count");
  Check(settings.OsuManiaAutoKeys&&settings.OsuManiaShowResults,"Existing settings gain automatic lanes and results without a data migration");
  var telemetry=new ManiaTelemetry();telemetry.Poll(false);Check(!telemetry.Connected&&telemetry.TakeResult()==null,"Stopped game clears its telemetry state");
 }
}
}

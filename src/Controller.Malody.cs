using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DragonCompanion {
public sealed partial class Controller {
 int malodyDisplayMode=4;public bool MalodyInstalling;public string MalodyInstallStatus="";
 public async Task InstallMalodyBridge(string package){if(MalodyInstalling)return;string exe=Games.Malody.EffectiveExePath;MalodyInstalling=true;MalodyInstallStatus="正在生成独立联动皮肤…";if(Panel!=null&&!Panel.IsDisposed)Panel.UpdateLive();try{string path=await Task.Run(()=>MalodyBridge.Install(exe,package));if(closing)return;Settings.Malody.BridgeDirectory=path;Settings.Malody.Telemetry=true;Save();MalodyInstallStatus="已安装 · 请在 Malody V 中选择 GPT Companion Key，未出现时重启游戏";}catch(Exception e){MalodyInstallStatus="安装失败："+e.Message;}finally{MalodyInstalling=false;if(!closing&&Panel!=null&&!Panel.IsDisposed)Panel.UpdateLive();}}
 void UpdateMalodyTelemetry(IGameProfile active){var profile=Games.Malody;int mode=profile.EffectiveMode;if(mode!=malodyDisplayMode){malodyDisplayMode=mode;if(active!=null&&active.Id==profile.Id){Pet.SetGameCorner();Pet.Render();}}var result=profile.Telemetry.TakeResult();if(result!=null&&Settings.Malody.ShowResults&&active!=null&&active.Id==profile.Id)Say(result.Completion>=99.99?"Malody V · 本次结算":"Malody V · 本次游玩",result.Summary,result.Completion>=99.99?"complete":"idle",16);}
}
public sealed partial class Dashboard {
 SurfaceLabel malodyDataStatus,malodyResult;SoftButton malodyInstallButton,malodyCopyButton;
 void BuildMalodyData(){var data=Card(content,0,650,658,285);Label(data,"谱面与结算联动",20,14,610,32,16,Theme.Ink,true);
  Check(data,"读取本机游戏数据",20,55,app.Settings.Malody.Telemetry,v=>{app.Settings.Malody.Telemetry=v;app.Save();app.RefreshGameMode();});
  Check(data,"自动识别轨道数",340,55,app.Settings.Malody.AutoKeys,v=>{app.Settings.Malody.AutoKeys=v;app.Save();app.RefreshGameMode();});
  Check(data,"结算显示 ACC / 分数 / 连击",20,90,app.Settings.Malody.ShowResults,v=>{app.Settings.Malody.ShowResults=v;app.Save();});
  malodyInstallButton=Button(data,"准备轨道联动",20,130,280,async()=>await app.InstallMalodyBridge(null),true);
  malodyCopyButton=Button(data,"接入已有皮肤副本…",316,130,322,async()=>{using(var dialog=new OpenFileDialog{Title="选择普通 Key 模式皮肤，保留原文件并生成独立副本",Filter="Malody V 皮肤 (*.msp)|*.msp",CheckFileExists=true,Multiselect=false})if(dialog.ShowDialog(this)==DialogResult.OK)await app.InstallMalodyBridge(dialog.FileName);});
  malodyDataStatus=Label(data,"",20,180,612,44,9,Theme.Purple);malodyResult=Label(data,"",20,226,612,25,9,Theme.Ink);
  Label(data,"仅添加轨道数据联动，不更换游戏外观；结算可独立读取。",20,253,612,23,9,Theme.Muted);
 }
 void UpdateMalodyData(){if(page!="game-malody"||malodyDataStatus==null||malodyDataStatus.IsDisposed)return;var telemetry=app.Games.Malody.Telemetry;malodyInstallButton.Enabled=malodyCopyButton.Enabled=!app.MalodyInstalling;malodyInstallButton.Text=app.MalodyInstalling?"正在准备联动皮肤…":"准备轨道联动";malodyDataStatus.Text=app.MalodyInstalling?app.MalodyInstallStatus:!app.Settings.Malody.Telemetry?"数据联动已关闭 · 使用手动轨道数":telemetry.DetectedKeys>0?telemetry.Status:!string.IsNullOrEmpty(app.MalodyInstallStatus)?app.MalodyInstallStatus:telemetry.Status;malodyResult.Text=telemetry.Session.Result==null?"完成歌曲后显示本次结算；不会重播历史成绩。":telemetry.Session.Result.Summary;}
}
}

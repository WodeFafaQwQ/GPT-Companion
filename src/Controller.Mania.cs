using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
namespace DragonCompanion {
public sealed partial class Controller {
 public readonly TosuInstaller ManiaInstaller=new TosuInstaller();
 public async System.Threading.Tasks.Task PrepareManiaService(){
  if(ManiaInstaller.Busy)return;
  var task=ManiaInstaller.InstallAsync(Store.Root);if(Panel!=null&&!Panel.IsDisposed)Panel.UpdateLive();
  try{string path=await task;if(closing)return;Settings.OsuManiaTosuPath=path;Settings.OsuManiaTelemetry=true;Save();StartManiaService();}
  catch(Exception){if(!closing&&Panel!=null&&!Panel.IsDisposed)Panel.UpdateLive();}
  if(!closing&&Panel!=null&&!Panel.IsDisposed)Panel.UpdateLive();
 }
 int maniaDisplayMode=4;DateTime nextManiaLaunch=DateTime.MinValue;
 public void StartManiaService(){
  string path=Settings.OsuManiaTosuPath;
  if(string.IsNullOrWhiteSpace(path)){var managed=TosuInstaller.Executable(Store.Root);if(File.Exists(managed)&&File.Exists(Path.Combine(Path.GetDirectoryName(managed),"verified.sha256")))path=managed;}
  if(string.IsNullOrWhiteSpace(path)||!File.Exists(path)||!Path.GetFileName(path).Equals("tosu.exe",StringComparison.OrdinalIgnoreCase))return;
  try{foreach(var process in Process.GetProcessesByName("tosu")){process.Dispose();return;}
   Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false,CreateNoWindow=true});
  }catch(Exception){Say("osu!mania 数据服务","tosu 启动失败，请在游戏中心重新选择 tosu.exe。","waiting",10);}
 }
 void UpdateManiaTelemetry(IGameProfile active){
  var profile=Games.OsuMania;
  if(!Diagnostics&&Settings.OsuManiaTelemetry&&profile.Running&&!profile.Telemetry.Connected&&DateTime.UtcNow>=nextManiaLaunch){nextManiaLaunch=DateTime.UtcNow.AddSeconds(60);StartManiaService();}
  int mode=profile.EffectiveMode;if(mode!=maniaDisplayMode){maniaDisplayMode=mode;if(active!=null&&active.Id==profile.Id){Pet.SetGameCorner();Pet.Render();}}
  var result=profile.Telemetry.TakeResult();if(result!=null&&Settings.OsuManiaShowResults&&active!=null&&active.Id==profile.Id)Say("osu!mania · 本次结算",result.Summary,"complete",16);
 }
}
public sealed partial class Dashboard {
 SurfaceLabel maniaDataStatus,maniaResult;SoftButton maniaInstallButton,maniaManualButton,maniaCancelButton;
 void BuildManiaData(){
  var data=Card(content,0,650,658,285);Label(data,"谱面与结算联动",20,14,610,32,16,Theme.Ink,true);
  Check(data,"连接本机 tosu",20,55,app.Settings.OsuManiaTelemetry,v=>{app.Settings.OsuManiaTelemetry=v;app.Save();app.RefreshGameMode();});
  Check(data,"自动识别轨道数",340,55,app.Settings.OsuManiaAutoKeys,v=>{app.Settings.OsuManiaAutoKeys=v;app.Save();app.RefreshGameMode();});
  Check(data,"结算显示 ACC / PP",20,90,app.Settings.OsuManiaShowResults,v=>{app.Settings.OsuManiaShowResults=v;app.Save();});
  maniaInstallButton=Button(data,"下载安装数据服务",20,130,280,async()=>await app.PrepareManiaService(),true);
  maniaCancelButton=Button(data,"取消下载",340,86,288,()=>app.ManiaInstaller.Cancel());
  maniaManualButton=Button(data,"手动选择已有 tosu…",316,130,322,()=>{
   using(var dialog=new OpenFileDialog{Title="选择官方 tosu.exe",Filter="tosu 数据服务 (tosu.exe)|tosu.exe",CheckFileExists=true,Multiselect=false})if(dialog.ShowDialog(this)==DialogResult.OK){
    if(!System.IO.Path.GetFileName(dialog.FileName).Equals("tosu.exe",StringComparison.OrdinalIgnoreCase)){MessageBox.Show("请选择 tosu.exe。\n\n"+Theme.Credit);return;}
    app.Settings.OsuManiaTosuPath=dialog.FileName;app.Settings.OsuManiaTelemetry=true;app.Save();app.StartManiaService();Rebuild();}
  });
  maniaDataStatus=Label(data,"",20,180,612,31,10,Theme.Purple);maniaResult=Label(data,"",20,215,612,29,10,Theme.Ink);
  Label(data,"支持 4K～8K；使用各模式已保存的键位。PP 为 tosu 计算值。",20,250,612,23,9,Theme.Muted);
 }
 void UpdateManiaData(){if(page!="game-osu"||maniaDataStatus==null||maniaDataStatus.IsDisposed)return;var telemetry=app.Games.OsuMania.Telemetry;
  bool busy=app.ManiaInstaller.Busy;maniaInstallButton.Enabled=!busy;maniaManualButton.Enabled=!busy;maniaCancelButton.Visible=busy;
  maniaInstallButton.Text=busy?"正在准备数据服务…":System.IO.File.Exists(TosuInstaller.Executable(Store.Root))?"启动 / 修复数据服务":"下载安装数据服务";
  maniaDataStatus.Text=busy||(!telemetry.Connected&&!string.IsNullOrEmpty(app.ManiaInstaller.Status)&&app.ManiaInstaller.Status!="数据服务已就绪")?app.ManiaInstaller.Status:app.Settings.OsuManiaTelemetry?telemetry.Status:"数据联动已关闭 · 使用手动轨道数";
  maniaResult.Text=telemetry.Session.Result==null?"完成歌曲后显示本次 ACC 和 PP，成绩仅在内存中显示。":telemetry.Session.Result.Summary;
 }
}
}

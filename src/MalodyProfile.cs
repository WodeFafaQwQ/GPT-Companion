using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DragonCompanion {
public sealed class MalodyOptions {
 public bool Enabled=true,AutoKeys=true,ShowResults=true,Telemetry=true,FixedPosition;
 public string ExePath="",Corner="right",BridgeDirectory="";
 public int X=int.MinValue,Y=int.MinValue,Mode=4;
 public int[] Keys4=ManiaKeys.Defaults(4),Keys5=ManiaKeys.Defaults(5),Keys6=ManiaKeys.Defaults(6),Keys7=ManiaKeys.Defaults(7),Keys8=ManiaKeys.Defaults(8);
}
public sealed class MalodyProfile:IKeyboardGameProfile {
 readonly MalodyOptions options;readonly HashSet<int> ids=new HashSet<int>();IntPtr window;string installed;
 public readonly MalodyTelemetry Telemetry=new MalodyTelemetry();
 public MalodyProfile(Settings settings){options=settings.Malody??(settings.Malody=new MalodyOptions());}
 public string Id {get{return "malody-v";}}public string Name {get{return "Malody V";}}
 public bool Enabled {get{return options.Enabled;}set{options.Enabled=value;}}
 public bool Running {get{return ids.Count>0;}}
 public bool Foreground {get{uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return ids.Contains((int)pid);}}
 public Rectangle ScreenBounds {get{return window==IntPtr.Zero?Screen.PrimaryScreen.WorkingArea:Screen.FromHandle(window).WorkingArea;}}
 public string ExePath {get{return options.ExePath??"";}set{options.ExePath=value??"";installed=null;}}
 public string EffectiveExePath {get{return !string.IsNullOrWhiteSpace(ExePath)?ExePath:installed??(installed=FindInstalled());}}
 public string IconPath {get{return EffectiveExePath;}}
 public string ExecutableLabel {get{return string.IsNullOrEmpty(EffectiveExePath)?"自动识别 Malody V.exe；也可手动定位游戏。":EffectiveExePath;}}
 public string Corner {get{return options.Corner=="left"?"left":"right";}set{options.Corner=value=="left"?"left":"right";}}
 public bool FixedPosition {get{return options.FixedPosition&&options.X!=int.MinValue&&options.Y!=int.MinValue;}set{options.FixedPosition=value;}}
 public Point SavedPosition {get{return new Point(options.X,options.Y);}set{options.X=value.X;options.Y=value.Y;options.FixedPosition=true;}}
 public int Mode {get{return ManiaKeys.NormalizeMode(options.Mode);}set{options.Mode=ManiaKeys.NormalizeMode(value);}}
 public int EffectiveMode {get{int k=Telemetry.DetectedKeys;return options.AutoKeys&&k>=4&&k<=8?k:Mode;}}
 public int[] KeysFor(int mode){mode=ManiaKeys.NormalizeMode(mode);var keys=mode==4?options.Keys4:mode==5?options.Keys5:mode==6?options.Keys6:mode==7?options.Keys7:options.Keys8;return ManiaKeys.Valid(keys,mode)?(int[])keys.Clone():ManiaKeys.Defaults(mode);}
 public int[] CurrentKeys {get{return KeysFor(EffectiveMode);}}
 public void SetKeys(int mode,int[] keys){if(!ManiaKeys.Valid(keys,mode))throw new ArgumentException("按键必须各不相同，且数量与定轨模式一致。");var copy=(int[])keys.Clone();switch(ManiaKeys.NormalizeMode(mode)){case 5:options.Keys5=copy;break;case 6:options.Keys6=copy;break;case 7:options.Keys7=copy;break;case 8:options.Keys8=copy;break;default:options.Keys4=copy;break;}}
 public bool[] Pressed(){var keys=CurrentKeys;var result=new bool[keys.Length];if(!Enabled||!Foreground)return result;for(int i=0;i<keys.Length;i++)result[i]=(GetAsyncKeyState(keys[i])&0x8000)!=0;return result;}
 public static bool IsSelectedProcess(string selected,string name,string actual){if(string.IsNullOrWhiteSpace(selected))return name.Equals("Malody V",StringComparison.OrdinalIgnoreCase);try{return Path.GetFullPath(selected).Equals(Path.GetFullPath(actual),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 public void Poll(){ids.Clear();window=IntPtr.Zero;string selected=ExePath;if(Enabled)foreach(var p in Process.GetProcessesByName(string.IsNullOrWhiteSpace(selected)?"Malody V":Path.GetFileNameWithoutExtension(selected)))try{string actual=p.MainModule.FileName;if(!IsSelectedProcess(selected,p.ProcessName,actual))continue;ids.Add(p.Id);if(string.IsNullOrWhiteSpace(selected))installed=actual;if(window==IntPtr.Zero)window=p.MainWindowHandle;}catch{}finally{p.Dispose();}
  Telemetry.Poll(Enabled&&Running&&options.Telemetry,EffectiveExePath,options.BridgeDirectory);
 }
 public static string FindInstalled(){var roots=new List<string>();try{using(var key=Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam")){var p=key==null?null:key.GetValue("SteamPath") as string;if(!string.IsNullOrEmpty(p))roots.Add(p);}}catch{}roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));foreach(var root in roots.ToArray())try{string vdf=Path.Combine(root,"steamapps","libraryfolders.vdf");if(File.Exists(vdf))foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s+\"([^\"]+)\""))roots.Add(m.Groups[1].Value.Replace("\\\\","\\"));}catch{}
  foreach(var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))try{string apps=Path.Combine(root,"steamapps"),manifest=Path.Combine(apps,"appmanifest_1512940.acf");string folder="MalodyV";if(File.Exists(manifest)){var m=Regex.Match(File.ReadAllText(manifest),"\"installdir\"\\s+\"([^\"]+)\"");if(m.Success)folder=m.Groups[1].Value;}if(folder.IndexOfAny(new[]{'\\','/',':'})>=0||folder=="..")continue;string exe=Path.Combine(apps,"common",folder,"Malody V.exe");if(File.Exists(exe))return exe;}catch{}return "";
 }
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
}
}

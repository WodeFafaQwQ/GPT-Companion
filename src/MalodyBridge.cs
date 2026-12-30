using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace DragonCompanion {
public static class MalodyBridge {
 public const string ScriptName="gpt-companion.lua";
 // Basic skin callbacks only: no Play APIs, custom judgement, input injection,
 // networking, or free-mode switch. Existing callbacks keep running unchanged.
 public const string Script=@"
-- GPT Companion telemetry v1; developed by WodeFafa
do
 local originalInit, originalUpdate, originalFinish = Init, Update, OnFinish
 local lastTime = -10000
 local function publish(phase)
  pcall(function()
   local keys = tonumber(Game:ChartInfo('Key')) or 0
   local time = tonumber(Game:Time()) or 0
   Game:WriteFile('gpt-companion.json', string.format('{""protocol"":1,""phase"":""%s"",""keys"":%d,""time"":%.0f}', phase, keys, time))
  end)
 end
 function Init(...)
  if originalInit then originalInit(...) end
  lastTime = -10000
  publish('playing')
 end
 function Update(...)
  if originalUpdate then originalUpdate(...) end
  local ok, time = pcall(function() return Game:Time() end)
  if ok and (time < lastTime or time - lastTime >= 500) then
   lastTime = time
   publish('playing')
  end
 end
 function OnFinish(...)
  if originalFinish then originalFinish(...) end
  publish('finished')
 end
end
";
 public static string Install(string gameExe,string basePackage){if(!File.Exists(gameExe)||!Path.GetFileName(gameExe).Equals("Malody V.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请先选择 Malody V.exe。");string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gameExe)),"skin");Directory.CreateDirectory(root);string destination=Path.Combine(root,"GPT-Companion-Key-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(destination);
  try{if(!string.IsNullOrEmpty(basePackage))Extract(basePackage,destination);string descriptor=Path.Combine(destination,"info.asm");byte[] bytes=File.Exists(descriptor)?File.ReadAllBytes(descriptor):DefaultDescriptor();byte[] meta=MalodyWire.Read(bytes).Where(f=>f.Number==1&&f.Wire==2).Select(f=>f.Bytes).LastOrDefault();if(meta==null)throw new InvalidDataException("皮肤缺少 info.asm 元数据");var fields=MalodyWire.Read(meta);if(MalodyWire.Number(fields,5)!=0||MalodyWire.Number(fields,26)!=0||(((int)MalodyWire.Number(fields,25))&8)!=0)throw new InvalidDataException("请选择普通 Key 模式皮肤；不接入自由模式皮肤。");string oldScript=MalodyWire.Text(fields,23),script="";if(!string.IsNullOrEmpty(basePackage)&&!string.IsNullOrEmpty(oldScript)){string path=SafePath(destination,oldScript);if(!File.Exists(path)||new FileInfo(path).Length>2*1024*1024)throw new InvalidDataException("原皮肤脚本不存在或过大");script=File.ReadAllText(path,Encoding.UTF8);if(script.Contains("GPT Companion telemetry v1"))throw new InvalidDataException("这个皮肤已经包含联动脚本。");}
   string oldTitle=MalodyWire.Text(fields,1);string title=string.IsNullOrEmpty(basePackage)?"GPT Companion Key":"GPT · "+(string.IsNullOrWhiteSpace(oldTitle)?"Key":oldTitle);if(title.Length>100)title=title.Substring(0,100);
   meta=MalodyWire.Replace(meta,1,MalodyWire.Text(1,title));meta=MalodyWire.Replace(meta,23,MalodyWire.Text(23,ScriptName));meta=MalodyWire.Replace(meta,25,MalodyWire.Integer(25,(ulong)((int)MalodyWire.Number(fields,25)|2)));meta=MalodyWire.Replace(meta,27,MalodyWire.Integer(27,0));
   bytes=MalodyWire.Replace(bytes,1,MalodyWire.Bytes(1,meta));File.WriteAllBytes(descriptor,bytes);File.WriteAllText(Path.Combine(destination,ScriptName),script+"\n"+Script,new UTF8Encoding(false));File.WriteAllText(Path.Combine(destination,"info.json"),Json.Encode(new{title=title,desc="GPT Companion 本机轨道联动",creator="WodeFafa",version=0,mode=0,key=0,feature=((int)MalodyWire.Number(fields,25)|2)}),new UTF8Encoding(false));
   File.WriteAllText(Path.Combine(destination,"GPT-Companion-说明.txt"),"请在 Malody V 的 Key 模式皮肤设置中选择“"+title+"”。如未出现，请重启游戏。\r\n实时文件只包含协议版本、阶段、键数、歌曲时间；结算由桌宠只读读取 score.bin。\r\n此目录是独立副本，未修改原皮肤、判定、计分、键位和账号设置。\r\ndeveloped by WodeFafa\r\n",new UTF8Encoding(false));return destination;
  }catch{if(Directory.Exists(destination))Directory.Delete(destination,true);throw;}
 }
 public static byte[] DefaultDescriptor(){var meta=MalodyWire.Join(new[]{MalodyWire.Text(1,"GPT Companion Key"),MalodyWire.Text(2,"Default Key with local telemetry"),MalodyWire.Text(3,"WodeFafa"),MalodyWire.Integer(6,6u<<16),MalodyWire.Text(23,ScriptName),MalodyWire.Integer(25,2)});return MalodyWire.Bytes(1,meta);}
 public static string SafePath(string root,string relative){string resolved=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));if(relative.IndexOf(':')>=0||!resolved.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("皮肤包含不安全的路径");return resolved;}
 static void Extract(string file,string directory){using(var stream=File.OpenRead(file))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){if(zip.Entries.Count>5000)throw new InvalidDataException("皮肤文件过多");long size=0;foreach(var entry in zip.Entries){if(entry.FullName.StartsWith("__MACOSX/",StringComparison.OrdinalIgnoreCase))continue;size+=entry.Length;if(size>256*1024*1024||((entry.ExternalAttributes>>16)&0xf000)==0xa000)throw new InvalidDataException("皮肤包含过大文件或链接");string path=SafePath(directory,entry.FullName);if(string.IsNullOrEmpty(entry.Name)){Directory.CreateDirectory(path);continue;}Directory.CreateDirectory(Path.GetDirectoryName(path));using(var input=entry.Open())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){var buffer=new byte[65536];int read;long actual=0;while((read=input.Read(buffer,0,buffer.Length))>0){actual+=read;if(actual>entry.Length)throw new InvalidDataException();output.Write(buffer,0,read);}}}}}
}
}

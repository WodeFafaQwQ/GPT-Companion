using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace DragonCompanion {
public sealed class TosuInstaller {
 public const string Version="4.26.3";
 public const string DownloadUrl="https://github.com/tosuapp/tosu/releases/download/v4.26.3/tosu-windows-v4.26.3.zip";
 public const string ArchiveHash="700063da6377c5f69985e09b0d30d575d27653519d7a3b1154bc11f1f9bd5752";
 public const long ArchiveBytes=48802237;
 int busy;CancellationTokenSource cancellation;
 volatile string status="";
 public string Status {get{return status;}}
 public bool Busy {get{return Interlocked.CompareExchange(ref busy,0,0)!=0;}}
 public void Cancel(){var source=cancellation;if(source!=null)source.Cancel();}
 public static string ManagedRoot(string profile){return Path.Combine(profile,"integrations","tosu");}
 public static string Executable(string profile){return Path.Combine(ManagedRoot(profile),Version,"tosu.exe");}
 public static string Hash(string file){using(var stream=File.OpenRead(file))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
 internal static void Verify(string archive,long bytes,string hash){if(new FileInfo(archive).Length!=bytes||!Hash(archive).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Archive verification failed");}
 public static bool Ready(string profile){try{string exe=Executable(profile),receipt=Path.Combine(Path.GetDirectoryName(exe),"verified.sha256");return File.Exists(exe)&&File.Exists(receipt)&&new FileInfo(exe).Length>0&&File.ReadAllText(receipt).Trim().Equals(Hash(exe),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 public Task<string> InstallAsync(string profile){
  if(Interlocked.CompareExchange(ref busy,1,0)!=0)throw new InvalidOperationException("数据服务正在准备中。");
  cancellation=new CancellationTokenSource();var token=cancellation.Token;
  return Task.Run(()=>{try{return Install(profile,token);}catch(OperationCanceledException){status="已取消，可再次点击继续下载";throw;}catch(WebException){status=token.IsCancellationRequested?"已取消，可再次点击继续下载":"下载中断，请点击重试（会继续下载）";throw;}catch(InvalidDataException){status="校验未通过，请点击重试";throw;}catch{status="准备失败，请点击重试或手动选择";throw;}finally{Interlocked.Exchange(ref busy,0);}});
 }
 string Install(string profile,CancellationToken token){
  status="正在检查已有数据服务…";
  if(Ready(profile)){status="数据服务已就绪";return Executable(profile);}
  string root=ManagedRoot(profile);Directory.CreateDirectory(root);
  string archive=Path.Combine(root,"tosu-"+Version+".zip.part");
  if(!File.Exists(archive)||new FileInfo(archive).Length!=ArchiveBytes)Download(new Uri(DownloadUrl),archive,ArchiveBytes,token);
  token.ThrowIfCancellationRequested();status="下载完成，正在校验官方文件…";
  try{Verify(archive,ArchiveBytes,ArchiveHash);}catch(InvalidDataException){File.Delete(archive);throw;}
  string stage=Path.Combine(root,".install-"+Guid.NewGuid().ToString("N"));
  try{
   status="正在安装数据服务…";Extract(archive,stage,token);
   string exe=Path.Combine(stage,"tosu.exe");if(!File.Exists(exe)||new FileInfo(exe).Length==0)throw new InvalidDataException("Missing tosu executable");
   token.ThrowIfCancellationRequested();File.WriteAllText(Path.Combine(stage,"verified.sha256"),Hash(exe));
   string destination=Path.Combine(root,Version);
   // Never overwrite files in use. Preserve an earlier managed copy until the
   // new archive has been completely verified and extracted.
   if(Directory.Exists(destination))Directory.Move(destination,Path.Combine(root,"previous-"+Guid.NewGuid().ToString("N")));
   Directory.Move(stage,destination);status="数据服务已就绪";return Executable(profile);
  }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
 }
 internal void Download(Uri url,string archive,long expected,CancellationToken token){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  long offset=File.Exists(archive)?new FileInfo(archive).Length:0;if(offset>expected){File.Delete(archive);offset=0;}
  var request=(HttpWebRequest)WebRequest.Create(url);request.UserAgent="GPT-Companion";request.Timeout=20000;request.ReadWriteTimeout=20000;if(offset>0)request.AddRange(offset);
  using(token.Register(()=>request.Abort()))using(var response=(HttpWebResponse)request.GetResponse()){
   bool resume=response.StatusCode==HttpStatusCode.PartialContent;
   if(resume){string range=response.Headers["Content-Range"];if(range==null||!range.StartsWith("bytes "+offset+"-",StringComparison.Ordinal))throw new InvalidDataException("Invalid resumed range");}
   else if(response.StatusCode==HttpStatusCode.OK)offset=0;else throw new InvalidDataException("Invalid download response");
   using(var input=response.GetResponseStream())using(var output=new FileStream(archive,offset>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.Read)){
    byte[] buffer=new byte[65536];int count;long total=offset;int shown=-1;
    while((count=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();if(total+count>expected)throw new InvalidDataException("Download exceeds official size");output.Write(buffer,0,count);total+=count;int percent=(int)(total*100/expected);if(percent!=shown){shown=percent;status="正在下载数据服务 · "+percent+"%";}}
    if(total!=expected)throw new IOException("Incomplete download");
   }
  }
 }
 internal static void Extract(string archive,string destination,CancellationToken token){
  string root=Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;Directory.CreateDirectory(destination);long total=0;
  using(var file=File.OpenRead(archive))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
   if(zip.Entries.Count>512)throw new InvalidDataException("Too many archive entries");
   foreach(var entry in zip.Entries){token.ThrowIfCancellationRequested();string target=Path.GetFullPath(Path.Combine(root,entry.FullName));
    if(!target.StartsWith(root,StringComparison.OrdinalIgnoreCase)||entry.FullName.IndexOf(':')>=0||((entry.ExternalAttributes>>16)&0xF000)==0xA000)throw new InvalidDataException("Unsafe archive path");
    total+=entry.Length;if(total>256L*1024*1024)throw new InvalidDataException("Archive too large");
    if(string.IsNullOrEmpty(entry.Name)){Directory.CreateDirectory(target);continue;}Directory.CreateDirectory(Path.GetDirectoryName(target));
    using(var source=entry.Open())using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write)){
     byte[] buffer=new byte[65536];int count;while((count=source.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,count);}
    }
   }
  }
 }
}
}

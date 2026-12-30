using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace DragonCompanion {
public static partial class SelfTests {
 static void TosuDownloadFixture(string folder,bool resume){
  string path=Path.Combine(folder,resume?"resume.part":"restart.part");File.WriteAllText(path,"hello");
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;string request="";
  var server=Task.Run(()=>{using(var client=listener.AcceptTcpClient())using(var stream=client.GetStream()){
   stream.ReadTimeout=3000;using(var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true)){string line;while(!string.IsNullOrEmpty(line=reader.ReadLine()))request+=line+"\n";}
   byte[] bytes=Encoding.ASCII.GetBytes(resume?" world":"hello world");string headers=resume?"HTTP/1.1 206 Partial Content\r\nContent-Range: bytes 5-10/11\r\n":"HTTP/1.1 200 OK\r\n";
   byte[] head=Encoding.ASCII.GetBytes(headers+"Content-Length: "+bytes.Length+"\r\nConnection: close\r\n\r\n");stream.Write(head,0,head.Length);stream.Write(bytes,0,bytes.Length);
  }});
  try{new TosuInstaller().Download(new Uri("http://127.0.0.1:"+port+"/test"),path,11,CancellationToken.None);Check(server.Wait(4000),"Local download fixture completes");Check(request.IndexOf("Range: bytes=5-",StringComparison.OrdinalIgnoreCase)>=0,"Existing downloads request the remaining bytes");Check(File.ReadAllText(path)=="hello world",resume?"HTTP range resumes append exactly once":"Servers ignoring Range restart safely instead of duplicating data");}finally{listener.Stop();}
 }
 static void TestTosuInstaller(string folder){
  string root=Path.Combine(folder,"tosu-install-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);TosuDownloadFixture(root,true);TosuDownloadFixture(root,false);
  string zipPath=Path.Combine(root,"fixture.zip");
  using(var stream=File.Create(zipPath))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create))using(var writer=new StreamWriter(zip.CreateEntry("tosu.exe").Open()))writer.Write("MZ synthetic fixture");
  string hash=TosuInstaller.Hash(zipPath);TosuInstaller.Verify(zipPath,new FileInfo(zipPath).Length,hash);Check(true,"Downloaded archive length and checksum are verified before use");
  bool rejected=false;try{TosuInstaller.Verify(zipPath,new FileInfo(zipPath).Length,new string('0',64));}catch(InvalidDataException){rejected=true;}Check(rejected,"Wrong archive checksums are rejected");
  string extracted=Path.Combine(root,"extracted");TosuInstaller.Extract(zipPath,extracted,CancellationToken.None);Check(File.ReadAllText(Path.Combine(extracted,"tosu.exe"))=="MZ synthetic fixture","Verified archives extract to the requested managed directory");
  string unsafeZip=Path.Combine(root,"unsafe.zip");using(var stream=File.Create(unsafeZip))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create))using(var writer=new StreamWriter(zip.CreateEntry("../escaped.exe").Open()))writer.Write("invalid");
  rejected=false;try{TosuInstaller.Extract(unsafeZip,Path.Combine(root,"blocked"),CancellationToken.None);}catch(InvalidDataException){rejected=true;}Check(rejected&&!File.Exists(Path.Combine(root,"escaped.exe")),"Archive traversal never writes outside the managed extraction folder");
  var cancel=new CancellationTokenSource();cancel.Cancel();rejected=false;try{TosuInstaller.Extract(zipPath,Path.Combine(root,"cancelled"),cancel.Token);}catch(OperationCanceledException){rejected=true;}Check(rejected&&!File.Exists(Path.Combine(root,"cancelled","tosu.exe")),"Cancelled extraction does not produce a runnable partial installation");
  string profile=Path.Combine(root,"profile"),exe=TosuInstaller.Executable(profile);Directory.CreateDirectory(Path.GetDirectoryName(exe));File.WriteAllText(exe,"MZ existing fixture");File.WriteAllText(Path.Combine(Path.GetDirectoryName(exe),"verified.sha256"),TosuInstaller.Hash(exe));
  Check(TosuInstaller.Ready(profile),"An intact managed installation can be reused without downloading");var installer=new TosuInstaller();string reused=installer.InstallAsync(profile).GetAwaiter().GetResult();Check(reused==exe&&!installer.Busy,"One-click setup returns the managed executable path and releases its busy state");
  File.AppendAllText(exe," changed");Check(!TosuInstaller.Ready(profile),"Changed managed executables are detected before reuse");
 }
}
}

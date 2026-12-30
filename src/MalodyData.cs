using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DragonCompanion {
// Malody's local records and skin descriptors use protobuf wire data. Only the
// gameplay fields we need are decoded; account/configuration databases are never opened.
public sealed class MalodyField {
 public int Number,Wire;public ulong Integer;public double Real;public byte[] Bytes,Raw;
}
public static class MalodyWire {
 static ulong Varint(byte[] b,ref int p){ulong v=0;for(int n=0;n<10;n++){if(p>=b.Length)throw new InvalidDataException("截断的数据");byte x=b[p++];if(n==9&&x>1)throw new InvalidDataException("数字溢出");v|=(ulong)(x&127)<<(n*7);if(x<128)return v;}throw new InvalidDataException("无效数字");}
 public static List<MalodyField> Read(byte[] b){if(b==null||b.Length>8*1024*1024)throw new InvalidDataException("数据过大");var result=new List<MalodyField>();int p=0;while(p<b.Length){int start=p;ulong tag=Varint(b,ref p);var f=new MalodyField{Number=(int)(tag>>3),Wire=(int)(tag&7)};if(f.Number<1||f.Number>536870911||result.Count>=10000)throw new InvalidDataException("无效字段");switch(f.Wire){case 0:f.Integer=Varint(b,ref p);break;case 1:if(p+8>b.Length)throw new InvalidDataException();f.Real=BitConverter.ToDouble(b,p);p+=8;break;case 2:ulong len=Varint(b,ref p);if(len>(ulong)(b.Length-p))throw new InvalidDataException();f.Bytes=new byte[(int)len];Buffer.BlockCopy(b,p,f.Bytes,0,(int)len);p+=(int)len;break;case 5:if(p+4>b.Length)throw new InvalidDataException();f.Real=BitConverter.ToSingle(b,p);p+=4;break;default:throw new InvalidDataException("不支持的字段");}f.Raw=new byte[p-start];Buffer.BlockCopy(b,start,f.Raw,0,f.Raw.Length);result.Add(f);}return result;}
 public static double Number(List<MalodyField> fs,int n,double missing=0){var f=fs.LastOrDefault(x=>x.Number==n);return f==null?missing:f.Wire==0?f.Integer:f.Wire==1||f.Wire==5?f.Real:missing;}
 public static string Text(List<MalodyField> fs,int n){var f=fs.LastOrDefault(x=>x.Number==n&&x.Wire==2);return f==null?"":Encoding.UTF8.GetString(f.Bytes);}
 static void Put(Stream s,ulong v){while(v>=128){s.WriteByte((byte)(v|128));v>>=7;}s.WriteByte((byte)v);}
 public static byte[] Integer(int n,ulong v){using(var s=new MemoryStream()){Put(s,(ulong)n<<3);Put(s,v);return s.ToArray();}}
 public static byte[] Float(int n,float v){using(var s=new MemoryStream()){Put(s,((ulong)n<<3)|5);var b=BitConverter.GetBytes(v);s.Write(b,0,b.Length);return s.ToArray();}}
 public static byte[] Bytes(int n,byte[] data){using(var s=new MemoryStream()){Put(s,((ulong)n<<3)|2);Put(s,(ulong)data.Length);s.Write(data,0,data.Length);return s.ToArray();}}
 public static byte[] Text(int n,string s){return Bytes(n,Encoding.UTF8.GetBytes(s));}
 public static byte[] Join(IEnumerable<byte[]> items){using(var m=new MemoryStream()){foreach(var b in items)m.Write(b,0,b.Length);return m.ToArray();}}
 public static byte[] Replace(byte[] data,int number,byte[] field){var items=Read(data).Where(f=>f.Number!=number).Select(f=>f.Raw).ToList();items.Add(field);return Join(items);}
}
public sealed class MalodyResult {
 public string Fingerprint;public long Time,Score;public int Combo,Best,Cool,Good,Miss;public double Accuracy,Completion;
 public string Summary {get{return "ACC "+Accuracy.ToString("0.00",CultureInfo.InvariantCulture)+"% · 分数 "+Score.ToString("N0")+" · 最大连击 "+Combo+(Completion>=99.99?"":" · 进度 "+Completion.ToString("0.0",CultureInfo.InvariantCulture)+"%");}}
 public static MalodyResult Parse(byte[] data,string chart){var fs=MalodyWire.Read(data);if(MalodyWire.Number(fs,1)!=0)return null;double acc=MalodyWire.Number(fs,11,-1),score=MalodyWire.Number(fs,5,-1),time=MalodyWire.Number(fs,12),completion=MalodyWire.Number(fs,18,100);if(double.IsNaN(acc)||double.IsInfinity(acc)||acc<0||acc>100||score<0||score>long.MaxValue||time<1000000000||time>5000000000||double.IsNaN(completion)||completion<0||completion>100.01)return null;
  string hash;using(var sha=SHA256.Create())hash=Convert.ToBase64String(sha.ComputeHash(data));return new MalodyResult{Fingerprint=chart+":"+hash,Time=(long)time,Score=(long)score,Accuracy=acc,Completion=completion,Combo=(int)MalodyWire.Number(fs,6),Best=(int)MalodyWire.Number(fs,7),Cool=(int)MalodyWire.Number(fs,8),Good=(int)MalodyWire.Number(fs,9),Miss=(int)MalodyWire.Number(fs,10)};
 }
}
// Opens the game's own UnQLite library in READONLY mode. There is no dependency
// shipped from the game and no process memory access or injection.
public sealed class MalodyDatabase:IDisposable {
 IntPtr library;readonly Open open;readonly Close close;readonly CursorInit init;readonly CursorMove first,next,valid;readonly CursorRelease release;readonly CursorKey key;readonly CursorData data;
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Open(out IntPtr db,byte[] path,uint flags);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Close(IntPtr db);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CursorInit(IntPtr db,out IntPtr cursor);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CursorMove(IntPtr cursor);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CursorRelease(IntPtr db,IntPtr cursor);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CursorKey(IntPtr cursor,byte[] bytes,ref int length);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int CursorData(IntPtr cursor,byte[] bytes,ref long length);
 T Bind<T>(string name) where T:class {var ptr=GetProcAddress(library,name);if(ptr==IntPtr.Zero)throw new InvalidDataException("游戏数据库接口不兼容");return Marshal.GetDelegateForFunctionPointer(ptr,typeof(T)) as T;}
 public MalodyDatabase(string gameDirectory){string path=Path.Combine(gameDirectory,"Malody V_Data","Plugins","x86_64","LibCpp.dll");if(!File.Exists(path)||IntPtr.Size!=8)throw new InvalidDataException("需要 64 位 Malody V 数据库组件");library=LoadLibraryEx(path,IntPtr.Zero,0x1100);if(library==IntPtr.Zero)throw new IOException("游戏数据库组件无法读取");try{open=Bind<Open>("unqlite_open");close=Bind<Close>("unqlite_close");init=Bind<CursorInit>("unqlite_kv_cursor_init");first=Bind<CursorMove>("unqlite_kv_cursor_first_entry");next=Bind<CursorMove>("unqlite_kv_cursor_next_entry");valid=Bind<CursorMove>("unqlite_kv_cursor_valid_entry");release=Bind<CursorRelease>("unqlite_kv_cursor_release");key=Bind<CursorKey>("unqlite_kv_cursor_key");data=Bind<CursorData>("unqlite_kv_cursor_data");}catch{Dispose();throw;}}
 public List<MalodyResult> Read(string file){var result=new List<MalodyResult>();IntPtr db,cursor;if(open(out db,Encoding.UTF8.GetBytes(file+"\0"),1)!=0)throw new IOException("成绩库正忙，稍后重试");try{if(init(db,out cursor)!=0)throw new IOException("成绩库游标不可用");try{first(cursor);for(int count=0;valid(cursor)!=0;count++){if(count>=200000)throw new InvalidDataException("成绩库记录过多");int kn=0;if(key(cursor,null,ref kn)!=0||kn<1||kn>128){next(cursor);continue;}var kb=new byte[kn];if(key(cursor,kb,ref kn)!=0)throw new IOException();string k=Encoding.UTF8.GetString(kb);if(Regex.IsMatch(k,"^[a-fA-F0-9]{32}_0_local$")){long size=0;if(data(cursor,null,ref size)!=0||size<0||size>1024*1024)throw new InvalidDataException("成绩记录大小异常");var bytes=new byte[(int)size];if(data(cursor,bytes,ref size)!=0)throw new IOException();foreach(var field in MalodyWire.Read(bytes).Where(f=>f.Number==1&&f.Wire==2)){var r=MalodyResult.Parse(field.Bytes,k.Substring(0,32));if(r!=null)result.Add(r);}if(result.Count>100000)throw new InvalidDataException("成绩记录过多");}next(cursor);}}finally{release(db,cursor);}}finally{close(db);}return result;}
 public void Dispose(){if(library!=IntPtr.Zero){FreeLibrary(library);library=IntPtr.Zero;}}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
 [DllImport("kernel32.dll",CharSet=CharSet.Ansi)]static extern IntPtr GetProcAddress(IntPtr library,string name);
 [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr library);
}
public sealed class MalodySession {
 HashSet<string> known=new HashSet<string>();bool initialized;DateTime started;public MalodyResult Result {get;private set;}MalodyResult pending;
 public void Reset(DateTime now){known.Clear();initialized=false;Result=pending=null;started=now;}
 public void Observe(IEnumerable<MalodyResult> records){var list=records.ToList();if(initialized){long minimum=new DateTimeOffset(started).ToUnixTimeSeconds()-2;var recent=list.Where(r=>!known.Contains(r.Fingerprint)&&r.Time>=minimum).OrderByDescending(r=>r.Time).FirstOrDefault();if(recent!=null){Result=pending=recent;}}known=new HashSet<string>(list.Select(r=>r.Fingerprint));initialized=true;}
 public MalodyResult TakeResult(){var r=pending;pending=null;return r;}
}
public sealed class MalodyTelemetry {
 readonly object gate=new object();int busy,generation;bool active;string source="";DateTime next=DateTime.MinValue,lastScoreWrite;long lastScoreLength=-1;
 public readonly MalodySession Session=new MalodySession();public int DetectedKeys {get;private set;}public string Status {get;private set;}
 public MalodyTelemetry(){Status="等待 Malody V 启动";Session.Reset(DateTime.UtcNow);}
 public MalodyResult TakeResult(){lock(gate)return Session.TakeResult();}
 public void Stop(){lock(gate){active=false;generation++;DetectedKeys=0;source="";lastScoreLength=-1;Status="等待 Malody V 启动";Session.Reset(DateTime.UtcNow);}}
 public static int ReadBridge(string path,DateTime now){if(!File.Exists(path))return 0;var info=new FileInfo(path);if(info.Length>4096||info.LastWriteTimeUtc<now.AddSeconds(-6)||info.LastWriteTimeUtc>now.AddSeconds(5))return 0;string raw;using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(stream,Encoding.UTF8))raw=reader.ReadToEnd();var d=Json.Read(raw);if(Json.Num(d,"protocol")!=1)return 0;string phase=Json.Str(d,"phase");if(phase!="playing")return 0;double k=Json.Num(d,"keys")??0;return k==Math.Floor(k)&&k>=1&&k<=20?(int)k:0;}
 public static int FindBridge(string gameDirectory,string preferred,DateTime now){
  if(!string.IsNullOrWhiteSpace(preferred))try{int keys=ReadBridge(Path.Combine(preferred,"gpt-companion.json"),now);if(keys!=0)return keys;}catch{}
  // Imported .msp files get their own game-assigned directory. Discover only
  // our named, fresh, tiny heartbeat files; never scan account or chart data.
  string root=Path.Combine(gameDirectory,"skin");if(!Directory.Exists(root))return 0;int count=0;foreach(string dir in Directory.EnumerateDirectories(root)){if(++count>1024)break;try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;int keys=ReadBridge(Path.Combine(dir,"gpt-companion.json"),now);if(keys!=0)return keys;}catch{}}return 0;
 }
 public void Poll(bool enabled,string exe,string bridge){if(!enabled){if(active)Stop();return;}string root;try{root=Path.GetDirectoryName(Path.GetFullPath(exe));}catch{return;}int token;lock(gate){if(!active||source!=root){generation++;source=root;active=true;DetectedKeys=0;lastScoreLength=-1;lastScoreWrite=DateTime.MinValue;Session.Reset(DateTime.UtcNow);next=DateTime.MinValue;}if(DateTime.UtcNow<next)return;token=generation;next=DateTime.UtcNow.AddSeconds(2);}if(Interlocked.CompareExchange(ref busy,1,0)!=0)return;
  Task.Run(()=>{try{int keys=FindBridge(root,bridge,DateTime.UtcNow);string bridgeStatus=keys==0?"尚未收到实时轨道 · 请安装并在游戏内选择联动皮肤":keys>=4&&keys<=8?"已连接 · 当前 "+keys+"K":"已检测 "+keys+"K · 桌面按键暂支持 4K～8K";string score=Path.Combine(root,"score.bin");var info=new FileInfo(score);List<MalodyResult> records=null;DateTime write=info.Exists?info.LastWriteTimeUtc:DateTime.MinValue;long length=info.Exists?info.Length:-1;bool changed;lock(gate)changed=length!=lastScoreLength||write!=lastScoreWrite;if(info.Exists&&changed){using(var db=new MalodyDatabase(root))records=db.Read(score);}lock(gate){if(!active||generation!=token)return;DetectedKeys=keys;Status=bridgeStatus+(info.Exists?" · 本机结算已连接":" · 等待本机成绩库");if(records!=null){Session.Observe(records);lastScoreLength=length;lastScoreWrite=write;}}}catch(Exception e){lock(gate){if(active&&generation==token){DetectedKeys=0;Status=e is InvalidDataException?e.Message:"数据暂不可用，稍后自动重试";}}}finally{Interlocked.Exchange(ref busy,0);}});
 }
}
}

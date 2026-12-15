using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

partial class Nava {
 const string Repo="MohsenNBI/ClipRewind";
 const string Releases="https://github.com/"+Repo+"/releases";
 static readonly Version Installed=typeof(Nava).Assembly.GetName().Version;
 static string DisplayVersion{get{return Installed.ToString(Installed.Revision!=0?4:Installed.Build!=0?3:2);}}
 public class Asset {public string name{get;set;} public string digest{get;set;}}
 public class Release {
 public string tag_name{get;set;} public Asset[] assets{get;set;}
 public bool draft{get;set;} public bool prerelease{get;set;}
 }
 static Version ParseTag(string tag){
 Version v;
 if(tag==null||!System.Text.RegularExpressions.Regex.IsMatch(tag,@"\Av?[0-9]+(\.[0-9]+){1,3}\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
 ||!Version.TryParse(tag.TrimStart('v','V'),out v))throw new InvalidDataException();
 return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));
 }
 static Asset Package(Release r){
 string name="ClipRewind-"+r.tag_name.TrimStart('v','V')+".zip";
 return (r.assets??new Asset[0]).FirstOrDefault(a=>a!=null&&a.name==name&&
 System.Text.RegularExpressions.Regex.IsMatch(a.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"));
 }
 static bool Matches(byte[] bytes,string digest){
 using(var hash=SHA256.Create())return String.Equals("sha256:"+BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase);
 }
 static readonly string[] files={"ClipRewind.exe","Gesture.dll","ClipRewind.ico","Guide.txt","Fonts/OFL.txt",
 "Fonts/Dastkhat-Bold.ttf","Fonts/Dastkhat-ExtraBold.ttf","Fonts/Dastkhat-Medium.ttf","Fonts/Dastkhat-Regular.ttf","Fonts/Dastkhat-SemiBold.ttf"};
 static void ExtractPackage(byte[] data,string folder){
 using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
 foreach(string name in files){
 var entry=zip.GetEntry(name);
 if(entry==null||entry.Length<1||entry.Length>16777216)throw new InvalidDataException();
 string path=Path.Combine(folder,name);Directory.CreateDirectory(Path.GetDirectoryName(path));
 using(var source=entry.Open())using(var output=File.Open(path,FileMode.CreateNew,FileAccess.Write)){
 var buf=new byte[32768];int count;
 while((count=source.Read(buf,0,buf.Length))>0){
 if(output.Length+count>entry.Length)throw new InvalidDataException();
 output.Write(buf,0,count);}
 if(output.Length!=entry.Length)throw new InvalidDataException();
 }
 }}}
 static string Stage(byte[] data,Release r,Asset asset){
 var version=ParseTag(r.tag_name);
 if(version<=Installed||!Matches(data,asset.digest))throw new InvalidDataException();
 string root=Directory.GetParent(Path.GetDirectoryName(exe)).FullName;
 string stage=Path.Combine(root,"ClipRewind-stage-"+Guid.NewGuid().ToString("N"));
 string dest=Path.Combine(root,"ClipRewind-"+r.tag_name.TrimStart('v','V'));
 if(Directory.Exists(dest))throw new IOException();
 Directory.CreateDirectory(stage);
 try{
 ExtractPackage(data,stage);
 if(System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(stage,"ClipRewind.exe")).Version!=version)throw new InvalidDataException();
 Directory.Move(stage,dest);
 return Path.Combine(dest,"ClipRewind.exe");
 }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
 }
 Button check;
 TextBlock versionInfo,updateTitle;
 bool busy;
 Release pending;
 enum Result {Idle,Checking,Current,Missing,Available,Manual,Failed,Installing,InstallFailed,Ready}
 Result result;
 string ready;
 void PaintUpdate(){
 if(check==null)return;
 string status=L("به‌روزرسانی","Software updates");
 string title=L("بررسی آپدیت","Check updates");
 switch(result){
 case Result.Checking:status=L("در حال بررسی…","Checking…");break;
 case Result.Current:status=L("به‌روز است","Up to date");break;
 case Result.Missing:status=L("انتشار عمومی پیدا نشد","No public release");break;
 case Result.Available:status=L("نسخهٔ جدید ","Available ")+pending.tag_name;title=L("نصب آپدیت","Install update");break;
 case Result.Manual:status=L("نسخهٔ جدید ","Available ")+pending.tag_name;title=L("صفحهٔ انتشار","View release");break;
 case Result.Failed:status=L("بررسی ناموفق بود","Check failed");break;
 case Result.Installing:status=L("در حال نصب…","Installing…");break;
 case Result.InstallFailed:status=L("نصب ناموفق بود","Install failed");break;
 case Result.Ready:status=L("آمادهٔ اجرا","Ready");title=L("اجرای نسخهٔ جدید","Launch update");break;
 }
 versionInfo.Text=status;versionInfo.ToolTip=status;check.Content=title;check.IsEnabled=!busy;
 }
 void UpdateRow(StackPanel p){
 var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 updateTitle=T("ClipRewind  "+DisplayVersion,BaseSize,ink,true);
 updateTitle.FlowDirection=FlowDirection.LeftToRight;updateTitle.HorizontalAlignment=HorizontalAlignment.Left;info.Children.Add(updateTitle);
 versionInfo=T("",13,muted);info.Children.Add(versionInfo);
 check=Btn("",UpdateClick,"#201A31");check.FontSize=14;
 SettingRow(p,"\uE895",info,check,Symbol("\uE8A7",L("انتشارهای گیت‌هاب","GitHub releases"),OpenReleases,accent));PaintUpdate();
 }
 void OpenReleases(){
 try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Releases){UseShellExecute=true});}
 catch{Tell(Releases);}
 }
 async void UpdateClick(){
 if(busy)return;
 if(result==Result.Manual){OpenReleases();return;}
 bool install=result==Result.Available;
 if(install&&!Confirm(L("نسخهٔ جدید در پوشه‌ای جدا کنار برنامه نصب شود؟ پس از نصب، برنامه دوباره اجرا می‌شود. میان‌برهای دستی را به مسیر جدید تغییر دهید.","Install in a new folder beside this app and restart? Update your shortcuts afterwards.")+"\n"+pending.tag_name+" • "+Repo))return;
 busy=true;
 try{
 if(result!=Result.Ready){
 result=install?Result.Installing:Result.Checking;PaintUpdate();
 if(System.Net.ServicePointManager.SecurityProtocol!=0)
 System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
 using(var client=new HttpClient()){
 client.Timeout=TimeSpan.FromSeconds(install?90:15);
 client.MaxResponseContentBufferSize=install?33554432:1048576;
 client.DefaultRequestHeaders.UserAgent.ParseAdd("ClipRewind/"+DisplayVersion);
 if(!install){
 using(var response=await client.GetAsync("https://api.github.com/repos/"+Repo+"/releases/latest")){
 if(response.StatusCode==System.Net.HttpStatusCode.NotFound){result=Result.Missing;return;}
 response.EnsureSuccessStatusCode();
 pending=new JavaScriptSerializer().Deserialize<Release>(await response.Content.ReadAsStringAsync());
 if(pending==null||pending.draft||pending.prerelease)throw new InvalidDataException();
 result=ParseTag(pending.tag_name)<=Installed?Result.Current:Package(pending)==null?Result.Manual:Result.Available;
 return;}
 }
 var asset=Package(pending);
 byte[] data=await client.GetByteArrayAsync(Releases+"/download/"+pending.tag_name+"/"+asset.name);
 ready=await Task.Run(()=>Stage(data,pending,asset));result=Result.Ready;
 }}
 if(!IsVisible||!about)return;
 System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ready,"--updated "+System.Diagnostics.Process.GetCurrentProcess().Id){WorkingDirectory=Path.GetDirectoryName(ready),UseShellExecute=false});
 exiting=true;Close();
 }catch(Exception){
 if(result!=Result.Ready)result=install?Result.InstallFailed:Result.Failed;
 Tell(ready??L("اتصال و دسترسی به گیت‌هاب یا پوشهٔ نصب را بررسی کنید.","Check GitHub connectivity and folder permissions."));
 }finally{busy=false;PaintUpdate();}
 }
 static void TestUpdates(){
 using(var input=new MemoryStream()){
 using(var zip=new ZipArchive(input,ZipArchiveMode.Create,true)){
 foreach(var name in files)using(var stream=zip.CreateEntry(name).Open())stream.WriteByte(1);
 using(var stream=zip.CreateEntry("../extra.txt").Open())stream.WriteByte(2);
 }
 string extracted=Path.Combine(Dir,"extract-test");
 ExtractPackage(input.ToArray(),extracted);
 Assert(files.All(f=>File.Exists(Path.Combine(extracted,f)))&&!File.Exists(Path.Combine(Dir,"extra.txt")));
 Directory.Delete(extracted,true);
 }

 Assert(ParseTag("v1.5")==ParseTag("1.5.0")&&ParseTag("v1.10")>ParseTag("1.5"));
 try{ParseTag("v1.6-beta");throw new Exception("invalid tag");}catch(InvalidDataException){}
 var r=new JavaScriptSerializer().Deserialize<Release>("{\"tag_name\":\"v1.6\",\"assets\":[{\"name\":\"ClipRewind-1.6.zip\"}]}");
 Assert(Package(r)==null);
 r.assets[0].digest="sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
 Assert(Package(r)!=null&&Matches(new byte[0],r.assets[0].digest)&&!Matches(new byte[]{1},r.assets[0].digest));
 }
}

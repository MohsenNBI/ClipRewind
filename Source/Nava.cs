using System;
using System.Net.Http;
using System.IO.Compression;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.IO;
using System.Security.Cryptography;
using System.Media;
using F=System.Windows.Forms;
using Microsoft.Win32;
using System.Text;
using System.Collections.Specialized;
using System.Windows.Markup;

[assembly:System.Reflection.AssemblyVersion("5.2.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("5.2.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("5.2")]
[assembly:System.Reflection.AssemblyProduct("ClipRewind")]
public class Options {
 public bool Light,English,Paused,Startup;
 public string AudioFile="";
 public int Limit=10000,Sound=1,Delay=450;

}
static class Vault {
 static byte[] key,auth;
 public static void Start(bool test){
 var path=Path.Combine(Nava.Dir,"vault.key");byte[] raw=new byte[64];
 if(!test&&File.Exists(path+".pass"))raw=Unlock(path+".pass");
 else if(!test&&File.Exists(path))raw=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
 else {
 using(var rng=RandomNumberGenerator.Create())rng.GetBytes(raw);
 if(!test&&Directory.EnumerateFiles(Nava.Dir,"*.clip.meta").Any())throw new CryptographicException("Missing vault key. Restore the key before opening history. / کلید تاریخچه پیدا نشد. ابتدا کلید را بازیابی کنید.");
 if(!test)try{Nava.Atomic(path,ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser));}catch(CryptographicException){raw=Unlock(path+".pass");}
 }
 if(raw.Length!=64)throw new CryptographicException();
 key=raw.Take(32).ToArray();auth=raw.Skip(32).ToArray();Array.Clear(raw,0,raw.Length);
 }
 public static string PrivateId(byte[] digest){
 using(var mac=new HMACSHA256(auth))return BitConverter.ToString(mac.ComputeHash(digest)).Replace("-","");
 }
 public static byte[] Derive(string pw,byte[] salt){
 using(var k=new Rfc2898DeriveBytes(pw,salt,210000,HashAlgorithmName.SHA256))return k.GetBytes(64);
 }
 static byte[] Unlock(string path){
 bool create=!File.Exists(path);byte[] file=create?new byte[16]:File.ReadAllBytes(path);
 if(create)using(var rng=RandomNumberGenerator.Create())rng.GetBytes(file);
 var salt=file.Take(16).ToArray();
 var p=new StackPanel{Margin=new Thickness(22)};
 p.Children.Add(new TextBlock{Text=create?"محافظت خودکار ویندوز در دسترس نیست. برای تاریخچه یک گذرواژه حداقل ۱۰ حرفی بسازید. در هر اجرا لازم است و قابل بازیابی نیست.\nWindows protection unavailable. Create a password (10+ characters). Required at each launch. No recovery.":"گذرواژهٔ تاریخچه را وارد کنید\nEnter history password",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,15)});
 var pw=new PasswordBox{Padding=new Thickness(7)};p.Children.Add(pw);
 var again=new PasswordBox{Padding=new Thickness(7)};if(create){p.Children.Add(new TextBlock{Text="تکرار گذرواژه / Repeat password"});p.Children.Add(again);}
 var win=new Window{FontFamily=Nava.Persian(),Title="ClipRewind",Width=440,Content=p,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontSize=15};
 var ok=new Button{Content="تأیید / OK",Margin=new Thickness(0,12,0,0),Padding=new Thickness(6),IsDefault=true};p.Children.Add(ok);
 byte[] result=null;
 ok.Click+=delegate{
 if(create&&(pw.Password.Length<10||pw.Password!=again.Password)){MessageBox.Show("حداقل ۱۰ حرف یکسان / Enter matching passwords of 10+ characters");return;}
 result=Derive(pw.Password,salt);
 using(var h=new HMACSHA256(result)){
 var check=salt.Concat(h.ComputeHash(salt)).ToArray();
 if(create)Nava.Atomic(path,check);else if(!check.SequenceEqual(file)){MessageBox.Show("گذرواژه اشتباه است / Incorrect password");return;}
 }win.DialogResult=true;
 };
 if(!Nava.ProtectWindow(win))throw new InvalidOperationException("Screen protection unavailable / محافظت تصویر فعال نشد");
 if(win.ShowDialog()!=true)throw new OperationCanceledException();return result;
 }
 public static byte[] Seal(byte[] data){
 using(var a=Aes.Create())using(var mac=new HMACSHA256(auth))using(var m=new MemoryStream()){
 a.Key=key;a.GenerateIV();m.Write(a.IV,0,16);
 using(var enc=a.CreateEncryptor()){var c=enc.TransformFinalBlock(data,0,data.Length);m.Write(c,0,c.Length);}
 var tag=mac.ComputeHash(m.GetBuffer(),0,(int)m.Length);m.Write(tag,0,32);return m.ToArray();
 }}
 public static byte[] Read(byte[] data){
 using(var a=Aes.Create())using(var mac=new HMACSHA256(auth)){
 if(data.Length<64||data.Length%16!=0)throw new CryptographicException();
 int n=data.Length-32;var tag=mac.ComputeHash(data,0,n);int diff=0;
 for(int i=0;i<32;i++)diff|=tag[i]^data[n+i];if(diff!=0)throw new CryptographicException();
 a.Key=key;a.IV=data.Take(16).ToArray();using(var dec=a.CreateDecryptor())return dec.TransformFinalBlock(data,16,n-16);
 }}
}
class Entry {
 public string Id,Title,LegacyId;
 public string SearchTitle;
 public int Kind;
 public DateTime Time;
 public bool Pin;
 public string PathName {get{return System.IO.Path.Combine(Nava.Dir,Id+".clip");}}
 public byte[] Bytes(){
 var bytes=Vault.Read(File.ReadAllBytes(PathName));
 if(!MatchesId(bytes))throw new CryptographicException("Clip data mismatch");
 return bytes;
 }
 bool MatchesId(byte[] bytes){
 using(var hash=SHA256.Create()){
 hash.TransformBlock(new[]{(byte)Kind},0,1,null,0);hash.TransformFinalBlock(bytes,0,bytes.Length);
 return Id==Vault.PrivateId(hash.Hash)||Id==BitConverter.ToString(hash.Hash).Replace("-","");
 }}

 public void Save(){
 var f=PathName+".meta";
 using(var m=new MemoryStream()){
 var w=new BinaryWriter(m);w.Write(Time.Ticks);w.Write(Pin);w.Write(Kind);w.Write(Title);w.Flush();
 Nava.Atomic(f,Vault.Seal(m.ToArray()));
 }}
 public static Entry Load(string path){
 using(var r=new BinaryReader(new MemoryStream(Vault.Read(File.ReadAllBytes(path))))){
 return new Entry{Id=Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(path)),Time=new DateTime(r.ReadInt64(),DateTimeKind.Utc),Pin=r.ReadBoolean(),Kind=r.ReadInt32(),Title=r.ReadString()};
 }}
 public DataObject Data(){
 var d=new DataObject();var b=Bytes();
 if(Kind==2){var paths=new StringCollection();paths.AddRange(Encoding.UTF8.GetString(b).Split('\0'));d.SetFileDropList(paths);}
 else if(Kind==1)d.SetImage(ImageOf(b));
 else using(var r=new BinaryReader(new MemoryStream(b))){
 d.SetText(r.ReadString());foreach(var f in new[]{DataFormats.Html,DataFormats.Rtf}){string s=r.ReadString();if(s.Length>0)d.SetData(f,s);}
 }
 Nava.PrivateCopy(d);return d;
 }
 public static BitmapImage ImageOf(byte[] b){
 var im=new BitmapImage();using(var m=new MemoryStream(b)){im.BeginInit();im.CacheOption=BitmapCacheOption.OnLoad;im.StreamSource=m;im.EndInit();im.Freeze();}return im;}
 public static Entry Parse(IDataObject d,out byte[] bytes){
 bytes=null;var x=new Entry{Time=DateTime.UtcNow};
 if(d.GetDataPresent(DataFormats.FileDrop)){
 var a=d.GetData(DataFormats.FileDrop) as string[];if(a==null||a.Length==0)return null;
 x.Kind=2;x.Title=string.Join("  •  ",a);bytes=Encoding.UTF8.GetBytes(string.Join("\0",a));
 }else if(d.GetDataPresent(DataFormats.UnicodeText)||d.GetDataPresent(DataFormats.Text)){
 var s=d.GetData(DataFormats.UnicodeText) as string??d.GetData(DataFormats.Text) as string;if(string.IsNullOrEmpty(s))return null;
 x.Title=s;Uri u;if(Uri.TryCreate(s.Trim(),UriKind.Absolute,out u)&&(u.Scheme=="https"||u.Scheme=="http"))x.Kind=3;
 using(var m=new MemoryStream()){var w=new BinaryWriter(m);w.Write(s);foreach(var f in new[]{DataFormats.Html,DataFormats.Rtf})w.Write(d.GetData(f) as string??"");w.Flush();bytes=m.ToArray();}
 }else if(d.GetDataPresent(DataFormats.Bitmap)){
 var im=d.GetData(DataFormats.Bitmap) as BitmapSource;if(im==null)return null;
 x.Kind=1;x.Title=im.PixelWidth+" × "+im.PixelHeight+" px";
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(im));using(var m=new MemoryStream()){enc.Save(m);bytes=m.ToArray();}
 }else return null;
 if(x.Title.Length>4096)x.Title=x.Title.Substring(0,4096);
 using(var hash=SHA256.Create()){hash.TransformBlock(new[]{(byte)x.Kind},0,1,null,0);hash.TransformFinalBlock(bytes,0,bytes.Length);x.LegacyId=BitConverter.ToString(hash.Hash).Replace("-","");x.Id=Vault.PrivateId(hash.Hash);}
 return x;
 }
}
partial class Nava:Window {
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attr,ref int value,int length);
 [DllImport("Gesture.dll")] static extern void gesture_listen(IntPtr h);
 [DllImport("Gesture.dll")] static extern void configure(uint ms);
 [DllImport("Gesture.dll")] static extern void gesture_repair();
 [DllImport("Gesture.dll")] static extern int gesture_active(uint generation);
 [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr window,uint flags);
 [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
 HwndSourceHook messageHook;
 bool sessionEvents;
 volatile bool stopListener;
 void Listen(){
 while(!stopListener){
 gesture_listen(hwnd);
 if(stopListener)return;
 Thread.Sleep(1500);
 }
 }
 [DllImport("user32")] static extern bool AddClipboardFormatListener(IntPtr h);
 [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
 [DllImport("user32")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point p);
 [DllImport("user32")] static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int ht,uint flags);
 [DllImport("user32")] static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32")] static extern int SetWindowLong(IntPtr h,int index,int style);
 [DllImport("user32")] static extern short GetAsyncKeyState(int k);
 public static string Dir=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NavaClip");
 static bool test;
 static string log=Path.GetFullPath("test.log");
 static Mutex mutex;
 static string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
 static string prefs{get{return Path.Combine(Dir,"options.xml");}}
 static System.Xml.Serialization.XmlSerializer xml=new System.Xml.Serialization.XmlSerializer(typeof(Options));
 Options o=new Options();
 List<Entry> history=new List<Entry>();
 List<Entry> matches=new List<Entry>();
 int filter=-1;
 bool settings,hookError;
 TrayHost tray;
 IntPtr hwnd,target;
 Window popup;
 List<Border> rows=new List<Border>();
 List<Entry> quick;
 TextBox search;
 StackPanel side;
 TextBlock status,count;
 uint own,last;
 DispatcherTimer retry=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
 int tries;
 SoundPlayer player;
 string L(string fa,string en){return o.English?en:fa;}
 public static void Atomic(string path,byte[] b){File.WriteAllBytes(path+".new",b);if(File.Exists(path))File.Replace(path+".new",path,null);else File.Move(path+".new",path);}
 void Save(){using(var m=new MemoryStream()){xml.Serialize(m,o);Atomic(prefs,m.ToArray());}configure((uint)(history.Count==0?0:o.Delay));}
 void LoadHistory(){
 int failed=0;
 foreach(var f in Directory.GetFiles(Dir,"*.clip.meta"))try{var c=Entry.Load(f);if(File.Exists(c.PathName))history.Add(c);}catch{failed++;}
 history=history.OrderByDescending(x=>x.Time).ToList();
 if(failed>0)Tell(L("خطا در خواندن موارد","Unreadable entries")+" "+failed);
 }
 void RemoveEntry(Entry x){thumbs.Remove(x.Id);File.Delete(x.PathName);File.Delete(x.PathName+".meta");history.Remove(x);}
 void Trim(){if(history.Count<=o.Limit)return;foreach(var x in history.Where(c=>!c.Pin).Skip(o.Limit).ToArray())RemoveEntry(x);}
 void Add(Entry x,byte[] b){
 var old=history.FirstOrDefault(y=>y.Id==x.Id||(x.LegacyId!=null&&y.Id==x.LegacyId));
 if(old!=null){x.Id=old.Id;x.Pin=old.Pin;}
 else Atomic(x.PathName,Vault.Seal(b));
 x.Save();if(old!=null)history.Remove(old);history.Insert(0,x);Trim();configure((uint)o.Delay);
 }
 void Capture(){
 retry.Stop();uint n=GetClipboardSequenceNumber();if(n==last||n==own||o.Paused)return;
 try{
 var d=Clipboard.GetDataObject();if(d==null)return;
 if(d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")||d.GetDataPresent("Clipboard Viewer Ignore")||d.GetDataPresent("CanIncludeInClipboardHistory")&&Excluded(d))return;
 byte[] bytes;var x=Entry.Parse(d,out bytes);if(x==null)return;
 last=GetClipboardSequenceNumber();Add(x,bytes);Play();if(IsVisible){if(settings||about)Nav();else Refresh(pageIndex>0);}
 }catch(Exception e){if(++tries<6)retry.Start();else Tell(e.Message);}
 }
 bool Excluded(IDataObject d){
 var v=d.GetData("CanIncludeInClipboardHistory");var s=v as MemoryStream;return s==null?!(v is int&&(int)v!=0):s.ToArray().FirstOrDefault()==0;
 }

 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,IntPtr processId);
 [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiDetails info);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder value,int size);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr param,string value,uint flags,uint timeout,out IntPtr result);
 [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,KeyInput[] inputs,int size);
 [StructLayout(LayoutKind.Sequential)]
 struct GuiDetails{
 public int cbSize,flags;
 public IntPtr active,focus,capture,menu,move,caret;
 public int left,top,right,bottom;
 }
 [StructLayout(LayoutKind.Explicit,Size=40)]
 struct KeyInput{
 [FieldOffset(0)]public uint type;
 [FieldOffset(8)]public ushort key;
 [FieldOffset(12)]public uint flags;
 }
 static KeyInput KeyEvent(ushort code,bool up){return new KeyInput{type=1,key=code,flags=up?2u:0u};}
 static KeyInput[] PasteKeys(){return new[]{KeyEvent(0x11,false),KeyEvent(0x56,false),KeyEvent(0x56,true),KeyEvent(0x11,true)};}
 static IntPtr FocusOf(IntPtr window){
 if(window==IntPtr.Zero)return IntPtr.Zero;
 var info=new GuiDetails{cbSize=Marshal.SizeOf(typeof(GuiDetails))};
 uint thread=GetWindowThreadProcessId(window,IntPtr.Zero);
 return thread!=0&&GetGUIThreadInfo(thread,ref info)?info.focus:IntPtr.Zero;
 }
 static bool PasteIntoControl(IntPtr focus,DataObject data,int kind){
 var name=new StringBuilder(256);
 if(focus!=IntPtr.Zero&&GetClassName(focus,name,name.Capacity)>0){
 string cls=name.ToString();IntPtr result;
 if((kind==0||kind==3)&&(cls.Equals("Edit",StringComparison.OrdinalIgnoreCase)||cls.StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase))){
 string value=data.GetText(TextDataFormat.UnicodeText);
 if(!string.IsNullOrEmpty(value)&&value.IndexOf('\0')<0){
 value=value.Replace("\r\n","\n").Replace("\n","\r\n");
 return SendMessageTimeout(focus,0x00C2,new IntPtr(1),value,2,700,out result)!=IntPtr.Zero;
 }}
 if(cls.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase)||cls.StartsWith("WindowsForms10.RichEdit",StringComparison.OrdinalIgnoreCase))
 return SendMessageTimeout(focus,0x0302,IntPtr.Zero,null,2,700,out result)!=IntPtr.Zero;
 }
 if(test)return false;
 var keys=PasteKeys();return SendInput((uint)keys.Length,keys,Marshal.SizeOf(typeof(KeyInput)))==keys.Length;
 }
 void Promote(Entry entry){
 var current=history.FirstOrDefault(c=>c.Id==entry.Id);
 if(current==null)return;
 current.Time=DateTime.UtcNow;
 if(history.Count>0&&current.Time<=history[0].Time)current.Time=history[0].Time.AddTicks(1);
 history.Remove(current);history.Insert(0,current);
 try{current.Save();}catch(Exception e){Tell(e.Message);}
 if(IsVisible){if(settings||about)Nav();else Refresh();}
 }
 IntPtr targetFocus;
 int pasteRequest;
 void PasteNotice(string message){
 Tell(message);if(!IsVisible&&tray!=null)tray.Notify(message);
 }
 bool Copy(Entry x){
 try{var data=x.Data();Clipboard.SetDataObject(data,true);own=GetClipboardSequenceNumber();return true;}
 catch(Exception e){Tell(e.Message);return false;}
 }
 void FinishQuick(int x,int y){
 var dest=target;var focus=targetFocus;
 var menu=popup==null?IntPtr.Zero:new WindowInteropHelper(popup).Handle;
 bool restore=menu!=IntPtr.Zero&&GetForegroundWindow()==menu;
 var pick=ReleaseQuick(x,y);if(pick==null)return;
 int ticket=++pasteRequest;Promote(pick);
 if(restore&&dest!=IntPtr.Zero&&!test)SetForegroundWindow(dest);
 var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(55)};
 int attempts=0;
 timer.Tick+=delegate{
 timer.Stop();if(ticket!=pasteRequest||popup!=null)return;
 try{
 var active=GetForegroundWindow();
 bool busy=active==IntPtr.Zero||active==menu||GetAsyncKeyState(2)<0||GetAsyncKeyState(0x12)<0||GetAsyncKeyState(0x10)<0||GetAsyncKeyState(0x11)<0;
 if(!test&&(busy||(focus!=IntPtr.Zero&&dest==active&&FocusOf(dest)==IntPtr.Zero))&&++attempts<6){timer.Start();return;}
 var data=pick.Data();
 if(!test){Clipboard.SetDataObject(data,true);own=GetClipboardSequenceNumber();}
 bool safe=test||(dest!=IntPtr.Zero&&!busy&&GetForegroundWindow()==dest&&own==GetClipboardSequenceNumber());
 var now=test?focus:FocusOf(dest);
 if(!safe||(focus!=IntPtr.Zero&&now!=focus)||!PasteIntoControl(now,data,pick.Kind))
 PasteNotice(L("مورد کپی شد. در مقصد Ctrl+V بزنید.","Copied. Press Ctrl+V in the destination."));
 }catch(COMException ex){if(++attempts<6){timer.Start();return;}PasteNotice(ex.Message);}
 catch(Exception ex){PasteNotice(ex.Message);}
 };
 timer.Start();
 }
 const int Custom=16;
 string[] SoundNames(){
 var names=o.English?new[]{"Silent","Drop","Click","Chime","Echo","Crystal","Bubble","Wood","Bell","Soft tap","Glass","Twinkle","Bass","Pulse","Breeze","Ripple","My sound"}:
 new[]{"بی‌صدا","قطره","کلیک","زنگ","پژواک","کریستال","حباب","چوب","ناقوس","ضربهٔ نرم","شیشه","درخشش","بم","تپش","نسیم","موج","صدای من"};
 return names;}
 static readonly int[][] melodies={new int[0],new[]{660,990},new[]{1250},new[]{523,659,784},new[]{440,330},new[]{988,1480},new[]{420},new[]{360},new[]{784},new[]{490},new[]{1568,2093},new[]{1175,1760,2349},new[]{180},new[]{540,540},new[]{392,494,587},new[]{880,659,523}};
 static MemoryStream ToneWave(int id){
 var notes=melodies[id];int unit=new[]{0,2850,1450,2850,3000,2700,4250,2200,9600,1900,3100,1900,5100,2050,3600,2800}[id];
 int len=unit*notes.Length;var m=new MemoryStream();var w=new BinaryWriter(m);
 w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+len*2);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(22050);w.Write(44100);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(len*2);
 var rng=new Random(42);
 for(int i=0;i<len;i++){
 int n=i/unit;double t=(i%unit)/22050.0,u=(i%unit)/(double)unit;
 double f=notes[n];double phase=2*Math.PI*f*t*(id==6?1+.8*u:id==12?1-.22*u:1);
 double y=Math.Sin(phase);
 if(id==8||id==10)y+=.32*Math.Sin(phase*2.71)+.15*Math.Sin(phase*4.12);
 if(id==7||id==2)y+=.45*(rng.NextDouble()*2-1)*Math.Exp(-120*t);
 if(id==14)y+=.38*Math.Sin(phase*1.01);
 double vol=(id==9?.53:1)*Math.Exp(-(id==8?4:id==14?3:5.4)*u)*Math.Min(1,t*(id==14?40:530))*Math.Min(1,(1-u)*25);
 w.Write((short)(9100*y*vol));}
 m.Position=0;return m;
 }
 MediaPlayer mp3;
 void StopAudio(){
 if(player!=null){player.Stop();player.Dispose();player=null;}
 if(mp3!=null){mp3.Close();mp3=null;}
 }
 void Play(){
 try{
 StopAudio();if(o.Sound==0)return;
 if(o.Sound==Custom){
 string path=o.AudioFile;
 if(!File.Exists(path)){Tell(L("فایل صدا پیدا نشد. دوباره انتخاب کنید.","Sound file missing. Choose it again."));return;}
 if(Path.GetExtension(path).Equals(".wav",StringComparison.OrdinalIgnoreCase)){player=new SoundPlayer(path);player.Load();player.Play();return;}
 if(!Path.GetExtension(path).Equals(".mp3",StringComparison.OrdinalIgnoreCase))return;
 var media=new MediaPlayer();mp3=media;
 media.MediaFailed+=(s,e)=>{if(mp3==media){StopAudio();Tell(L("پخش فایل ممکن نشد","Could not play this file"));}};
 media.MediaEnded+=delegate{if(mp3==media)StopAudio();};media.Open(new Uri(path));media.Play();return;
 }
 player=new SoundPlayer(ToneWave(o.Sound));player.Play();
 }catch(Exception e){Tell(e.Message);}
 }
 void ChooseAudio(){
 var dialog=new OpenFileDialog{Title=L("انتخاب صدای کپی","Choose a copy sound"),Filter="Audio (*.wav, *.mp3)|*.wav;*.mp3",CheckFileExists=true,Multiselect=false};
 if(dialog.ShowDialog(this)!=true)return;
 try{
 SelectAudio(dialog.FileName);Page();Play();
 }catch(Exception e){Tell(e.Message);}
 }
 void SelectAudio(string f){
 string ext=Path.GetExtension(f);
 if(!String.Equals(ext,".wav",StringComparison.OrdinalIgnoreCase)&&!String.Equals(ext,".mp3",StringComparison.OrdinalIgnoreCase))
 throw new InvalidDataException(L("فقط فایل WAV یا MP3 انتخاب کنید.","Choose a WAV or MP3 file."));
 if(!File.Exists(f)||new FileInfo(f).Length==0)throw new InvalidDataException(L("فایل خالی است","Empty file"));
 if(Path.GetExtension(f).Equals(".wav",StringComparison.OrdinalIgnoreCase)){using(var candidate=new SoundPlayer(f))candidate.Load();}
 o.AudioFile=f;o.Sound=Custom;Save();
 }
 void AudioOptions(StackPanel p){
 var names=SoundNames();if(String.IsNullOrEmpty(o.AudioFile))names=names.Take(Custom).ToArray();
 Option(p,"\uE767",L("صدای کپی","Copy sound"),names,o.Sound,i=>{o.Sound=i;Play();},audio:true);
 var pick=Btn(L("انتخاب فایل","Choose file"),ChooseAudio,"#6821E8","#FFFFFF");
 var stop=Symbol("\uE71A",L("توقف پخش","Stop playback"),StopAudio,accent);
 var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 info.Children.Add(T(L("صدای شخصی","Custom sound"),BaseSize,ink,true));
 var name=T(String.IsNullOrEmpty(o.AudioFile)?L("فایل WAV یا MP3","WAV or MP3"):Path.GetFileName(o.AudioFile),13,muted);info.Children.Add(name);
 SettingRow(p,"\uE8D6",info,pick,stop);
 }
 const string bg="#060609",panel="#101016",muted="#A7A4B4",ink="#F8F7FF",accent="#AC70FF",violet="#6220DC",green="#0DD79A";
 static bool daylight;
 static Dictionary<string,string> day=new Dictionary<string,string>{
 {"#060609","#F6F6FC"},
 {"#101016","#FFFFFF"},
 {"#A7A4B4","#66647A"},
 {"#F8F7FF","#201B38"},
 {"#AC70FF","#6721CC"},
 {"#6220DC","#E6D6FF"},
 {"#0DD79A","#029763"},
 {"#332152","#E9DEFF"},
 {"#272630","#DBDAE9"},
 {"#C19BFF","#5D22B7"},
 {"#AB7CFF","#6E25CF"},
 {"#D5B7FF","#762EB8"},
 {"#AC9AFF","#5130B7"},
 {"#25183B","#EFE7FF"},
 {"#201338","#EDE5FF"},
 {"#241A32","#F4EAFF"},
 {"#1D1935","#EAE6FF"},
 {"#D5A2FF","#682CA3"},
 {"#DAD4E9","#413B60"},
 {"#BB83FF","#8B41E9"},
 {"#7934FF","#5D14D1"},
 {"#BDB5CD","#615780"},
 {"#0D081C","#EFE9FF"},
 {"#32303E","#C2BBD4"},
 {"#231339","#EEE5FF"},
 {"#292338","#DED6F1"},
 {"#151021","#F3ECFF"},
 {"#0E0D13","#FFFFFF"},
 {"#0A0A10","#FFFFFF"},
 {"#201D2C","#E3E0EE"},
 {"#281247","#ECE2FF"},
 {"#1B1924","#F1EFF7"},
 {"#2D115D","#E2D2FF"},
 {"#180E2E","#F2EBFF"},
 {"#AF92F8","#6A39BC"},
 {"#E2CEFF","#541FAB"},
 {"#422174","#D4BCFC"},
 {"#191821","#F1EFF6"},
 {"#EADFFF","#4E139C"},
 {"#DFDFEA","#38314A"},
 {"#6130A5","#B594F4"},
 {"#25242E","#DFDDEA"},
 {"#1E1230","#F6EEFF"},
 {"#13121B","#FFFFFF"},
 {"#0C0C11","#FEFDFF"},
 {"#321662","#EAE0FF"},
 {"#180F2B","#EEE6FF"},
 {"#0A0910","#FFFFFF"},
 {"#201A31","#F0ECF9"},
 {"#14131B","#FFFFFF"},
 {"#4F1DA4","#E4D3FF"},
 {"#382452","#ECE8F8"},
 {"#392535","#FCE8EF"},
 {"#FFA2B2","#B32B49"},
 {"#15131F","#F5F2FB"},
 {"#0B0A11","#FFFFFF"},
 {"#6135A0","#B998F4"},
 {"#A05610ED","#545610ED"},
 {"#F4F0FF","#512D91"}
 };
 static string Tone(string s){string t;return daylight&&day.TryGetValue(s,out t)?t:s;}
 public static FontFamily Persian(){return new FontFamily(new Uri(AppDomain.CurrentDomain.BaseDirectory),"./Fonts/#Dastkhat");}
 void ChangeMode(){o.Light=!o.Light;Save();Build();TrayMenu();}

 const int BaseSize=15;
 void ThemeWindow(){
 daylight=o.Light;Background=B(bg);
 // A thin native frame lets the desktop compositor draw the external shadow.
 var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(this);
 chrome.GlassFrameThickness=new Thickness(o.Light && WindowState==WindowState.Normal?1:0);
 }
 Button maximize;
 Border caption;
 RadioButton lightButton,darkButton;
 RadioButton ThemeChoice(bool light){
 string hint=light?L("حالت روشن","Light mode"):L("حالت تاریک","Dark mode");
 var choice=new RadioButton{Width=32,Height=22,ToolTip=hint,IsChecked=o.Light==light,Cursor=Cursors.Hand,
 FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=15,Content=light?"\uE706":"\uE708",
 Foreground=o.Light==light?Brushes.White:B(o.Light?"#5E5279":"#C9BDDF")};
 System.Windows.Automation.AutomationProperties.SetName(choice,hint);
 choice.Template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='RadioButton'>
 <Border x:Name='pill' CornerRadius='11' Background='Transparent'>
 <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
 </Border>
 <ControlTemplate.Triggers>
 <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='pill' Property='Background' Value='#337D49E1'/></Trigger>
 <Trigger Property='IsChecked' Value='True'>
 <Setter Property='Foreground' Value='White'/>
 <Setter TargetName='pill' Property='Background'><Setter.Value><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#8E50FA' Offset='0'/><GradientStop Color='#6021D3' Offset='1'/></LinearGradientBrush></Setter.Value></Setter>
 </Trigger>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='pill' Property='BorderBrush' Value='#C8A9FF'/><Setter TargetName='pill' Property='BorderThickness' Value='1'/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate>");
 choice.Checked+=delegate{if(o.Light!=light)ChangeMode();};
 return choice;
 }
 Border Caption(){
 var bar=new DockPanel{Height=34,FlowDirection=FlowDirection.LeftToRight};
 var controls=Row();System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(controls,true);
 var choices=Row();
 choices.Children.Add(lightButton=ThemeChoice(true));choices.Children.Add(darkButton=ThemeChoice(false));
 var track=Box(choices,o.Light?"#EEEAF9":"#211B30",2,13);
 track.Margin=new Thickness(0,0,12,0);track.VerticalAlignment=VerticalAlignment.Center;
 controls.Children.Add(track);
 controls.Children.Add(new Border{Width=1,Height=16,Background=B(o.Light?"#DED8EE":"#393148"),Margin=new Thickness(0,0,4,0)});
 Action zoom=delegate{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};
 maximize=Symbol(WindowState==WindowState.Maximized?"\uE923":"\uE922",L("تغییر اندازه","Maximize / restore"),zoom,ink);
 foreach(var b in new[]{Symbol("\uE921",L("کوچک کردن","Minimize"),delegate{WindowState=WindowState.Minimized;},ink),maximize,Symbol("\uE8BB",L("مخفی کردن کنار ساعت","Hide to tray"),Close,ink)}){
 b.Padding=new Thickness(12,6,12,6);b.FontSize=11;b.Width=41;b.Height=27;controls.Children.Add(b);}
 Attach(bar,controls,Dock.Right);
 var logo=new Image{Source=Icon,Width=18,Height=18,Margin=new Thickness(13,0,8,0)};Attach(bar,logo,Dock.Left);
 var t=T("ClipRewind",13,ink,true);t.FontFamily=new FontFamily("Segoe UI");Attach(bar,t,Dock.Left);
 var shield=G("\uEA18",green,14);shield.Margin=new Thickness(8,0,0,0);shield.HorizontalAlignment=HorizontalAlignment.Left;
 shield.ToolTip=L("محافظت از تصویر پنجره در ضبط‌های سازگار با ویندوز","Capture protection for supported Windows recorders");bar.Children.Add(shield);
 caption=Box(bar,"#0A0A10",0,0);caption.BorderBrush=B("#201D2C");caption.BorderThickness=new Thickness(0,0,0,1);return caption;
 }
 static Brush B(string c){return (Brush)new BrushConverter().ConvertFromString(Tone(c));}
 TextBlock T(string s,double size=0,string color=ink,bool bold=false){
 return new TextBlock{Text=s,FontSize=size==0?BaseSize:size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};}
 Border Box(UIElement child,string color=panel,double pad=12,double radius=12){
 return new Border{Background=B(color),CornerRadius=new CornerRadius(radius),Child=child,Padding=new Thickness(pad)};}
 StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
 void Attach(DockPanel p,UIElement c,Dock d){DockPanel.SetDock(c,d);p.Children.Add(c);}
 readonly Dictionary<string,ControlTemplate> buttonTemplates=new Dictionary<string,ControlTemplate>();
 Button Btn(string label,Action run,string color="Transparent",string fg=ink,string hint=null){
 var b=new Button{Content=label,Foreground=B(fg),Background=B(color),Cursor=Cursors.Hand,FontSize=BaseSize,Padding=new Thickness(13,8,13,8),Margin=new Thickness(2),ToolTip=hint};
 string hover=fg=="#FFFFFF"?"#8247EC":Tone("#332152");
 ControlTemplate template;
 if(!buttonTemplates.TryGetValue(hover,out template)){
 template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border x:Name='box' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' CornerRadius='9' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' TargetName='box' Value='#332152'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate>".Replace("#332152",hover));
 buttonTemplates[hover]=template;
 }
 b.Template=template;
 b.Click+=delegate{run();};return b;}
 Button Symbol(string glyph,string tip,Action run,string fg=muted){
 var b=Btn(glyph,run,"Transparent",fg,tip);b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=17;return b;}
 string Kind(int k){return L(new[]{"متن","تصویر","فایل","پیوند"}[k],new[]{"Text","Image","Files","Link"}[k]);}

 static Color C(string s){return (Color)ColorConverter.ConvertFromString(Tone(s));}
 static Brush Fade(string a,string b,double angle=45){return new LinearGradientBrush(C(a),C(b),angle);}
 Border Edge(UIElement el,string fill,int padding=0,int radius=14,string line="#272630"){
 var b=Box(el,fill,padding,radius);b.BorderBrush=B(line);b.BorderThickness=new Thickness(1);return b;}
 TextBlock G(string code,string color,double size=17){
 var t=T(code,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.FlowDirection=FlowDirection.LeftToRight;t.HorizontalAlignment=HorizontalAlignment.Center;return t;}
 string Glyph(int k){return k==-1?"\uECA5":k==4?"\uE718":new[]{"\uE8E4","\uEB9F","\uE8B7","\uE71B"}[k];}
 string Tint(int k){return new[]{"#C19BFF","#AB7CFF","#D5B7FF","#AC9AFF"}[k];}
 string Shade(int k){return new[]{"#25183B","#201338","#241A32","#1D1935"}[k];}
 string Label(int k){return k==-1?L("همه موارد","All clips"):k==4?L("سنجاق‌شده‌ها","Pinned"):Kind(k);}
 string Num(object n){var s=n.ToString();return o.English?s:new string(s.Select(c=>c>='0'&&c<='9'?(char)(c-'0'+'۰'):c).ToArray());}
 static void Shape(DrawingContext dc,string path,Brush fill,string line=null,double w=1){dc.DrawGeometry(fill,line==null?null:new Pen(B(line),w),Geometry.Parse(path));}

 static void Mark(DrawingContext dc){
 dc.PushTransform(new TranslateTransform(0,12));dc.PushTransform(new ScaleTransform(.91,.91));
 dc.DrawRoundedRectangle(Fade("#A55AFF","#5114DB",73),new Pen(B("#BE93FF"),1.3),new Rect(1,7,57,65),11,11);
 dc.DrawRoundedRectangle(B("#FAF8FF"),null,new Rect(15,1,29,13),5,5);
 dc.DrawRoundedRectangle(B("#FAF8FF"),null,new Rect(11,24,34,4),2,2);
 dc.DrawRoundedRectangle(B("#D4BDFF"),null,new Rect(11,34,20,4),2,2);
 dc.DrawEllipse(B("#33117B"),new Pen(B("#FAF8FF"),4),new Point(48,58),18,18);
 Shape(dc,"M 48,47 L 48,58 L 56,62",null,"#FAF8FF",4);
 dc.Pop();dc.Pop();
 }
 static void DrawTile(DrawingContext dc){
 dc.PushTransform(new RotateTransform(-12,54,54));
 for(int i=9;i>0;i--)dc.DrawRoundedRectangle(Fade("#AE64FC","#270D51",30),null,new Rect(-i*.65,i,111,111),26,26);
 dc.DrawRoundedRectangle(Fade("#37176B","#090812",55),new Pen(Fade("#C188FF","#281940"),1.2),new Rect(0,0,111,111),26,26);
 dc.DrawRoundedRectangle(new RadialGradientBrush(C("#64261761"),C("#00180C32")),null,new Rect(4,4,103,103),24,24);
 dc.PushTransform(new TranslateTransform(32,19));dc.PushTransform(new ScaleTransform(.77,.77));Mark(dc);
 dc.Pop();dc.Pop();dc.Pop();
 }
 static DrawingImage TileImage(){
 var d=new DrawingGroup();using(var dc=d.Open()){dc.PushTransform(new RotateTransform(-12));Mark(dc);dc.Pop();}
 var bounds=d.Bounds;double side=Math.Max(bounds.Width,bounds.Height)+3;
 using(var dc=d.Append())dc.DrawRectangle(Brushes.Transparent,null,new Rect(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2,side,side));
 var image=new DrawingImage(d);image.Freeze();return image;
 }
 static BitmapSource TileBitmap(int size){
 var visual=new DrawingVisual();
 using(var dc=visual.RenderOpen())dc.DrawImage(TileImage(),new Rect(0,0,size,size));
 var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
 bitmap.Render(visual);return bitmap;
 }
#if ICON_BUILD
 static void ExportIcon(){
 int[] sizes={16,20,24,32,40,48,64,96,128,256};
 var frames=new List<byte[]>();
 using(var w=new BinaryWriter(File.Create("icon.ico"))){
 w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
 int offset=6+16*sizes.Length;
 foreach(int size in sizes){
 var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(TileBitmap(size)));
 using(var stream=new MemoryStream()){
 encoder.Save(stream);var bytes=stream.ToArray();frames.Add(bytes);
 if(size==256)File.WriteAllBytes("icon.png",bytes);
 w.Write((byte)(size%256));w.Write((byte)(size%256));w.Write((ushort)0);
 w.Write((ushort)1);w.Write((ushort)32);w.Write(bytes.Length);w.Write(offset);offset+=bytes.Length;
 }}
 foreach(var bytes in frames)w.Write(bytes);
 }}
#endif
 Image Artwork(bool logo){
 if(logo)return new Image{Source=TileImage(),Width=40,Height=40,FlowDirection=FlowDirection.LeftToRight,IsHitTestVisible=false};
 var d=new DrawingGroup();using(var dc=d.Open()){
 dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,480,170));
 {
 var halo=new RadialGradientBrush();
 halo.GradientStops.Add(new GradientStop(C("#A05610ED"),0));halo.GradientStops.Add(new GradientStop(C("#4A7226EF"),.49));halo.GradientStops.Add(new GradientStop(C("#005610ED"),1));
 dc.DrawEllipse(halo,null,new Point(212,85),161,81);
 dc.PushTransform(new RotateTransform(-9,212,85));
 for(int j=0;j<3;j++)dc.DrawEllipse(null,new Pen(B("#36783DEF"),1),new Point(212,85),86+j*26,46+j*10);
 dc.Pop();
 for(int i=0;i<10;i++)for(int j=0;j<5;j++)dc.DrawEllipse(B("#578560E1"),null,new Point(330+i*13,57+j*13),1,1);
 dc.PushTransform(new TranslateTransform(166,36));dc.PushTransform(new ScaleTransform(.82,.82));DrawTile(dc);
 dc.Pop();dc.Pop();
 }}
 d.ClipGeometry=new RectangleGeometry(new Rect(0,0,480,170));
 return new Image{Source=new DrawingImage(d),Width=480,Height=170,Stretch=Stretch.Fill,FlowDirection=FlowDirection.LeftToRight,IsHitTestVisible=false};
 }
 TextBlock metrics;
 Border Hero(DockPanel main){
 var g=new Grid{Height=settings?84:111,ClipToBounds=true};var art=Artwork(false);art.HorizontalAlignment=HorizontalAlignment.Right;g.Children.Add(art);
 var p=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(26,0,0,0),HorizontalAlignment=HorizontalAlignment.Left};
 var over=Row();var dot=Box(null,o.Paused?"#D5A2FF":green,0,4);dot.Width=dot.Height=8;dot.Margin=new Thickness(0,0,8,0);over.Children.Add(dot);over.Children.Add(T(o.Paused?L("ثبت متوقف است","Capture paused"):L("ثبت خودکار فعال است","Auto capture on"),13,"#DAD4E9",true));p.Children.Add(over);
 var heading=Row();heading.Margin=new Thickness(0,1,0,2);
 heading.Children.Add(T(about?L("درباره","About"):settings?L("تنظیمات","Settings"):filter==-1?L("تاریخچه","Clipboard"):Label(filter),26,ink,true));
 if(!settings&&!about&&filter==-1){var t=T(L(" کلیپ‌بورد"," history"),26,accent,true);t.Foreground=Fade("#BB83FF","#7934FF",12);heading.Children.Add(t);}
 p.Children.Add(heading);metrics=T("",14,"#BDB5CD");p.Children.Add(metrics);g.Children.Add(p);
 var b=Box(g,bg,0,16);b.Background=Fade("#060609","#0D081C",0);b.Margin=new Thickness(0,0,0,16);
 if(!about){
 bool prefsPage=settings;
 var count=metrics;
 main.SizeChanged+=delegate{
 bool compact=main.ActualHeight<535;
 g.Height=compact?52:prefsPage?84:96;b.Margin=new Thickness(0,0,0,compact?6:prefsPage?16:11);
 over.Visibility=count.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
 };
 }
 g.SizeChanged+=delegate{g.Clip=new RectangleGeometry(new Rect(g.RenderSize),15,15);art.Width=Math.Min((g.ActualHeight-4)*480/170,g.ActualWidth*.49);art.Height=art.Width*170/480;};return b;
 }
 Border Switch(bool enabled){
 var knob=Box(null,"#FAF8FF",0,10);knob.Width=knob.Height=18;knob.HorizontalAlignment=enabled?HorizontalAlignment.Right:HorizontalAlignment.Left;
 var track=Box(knob,"#32303E",3,14);track.Width=46;track.Height=24;track.FlowDirection=FlowDirection.LeftToRight;if(enabled)track.Background=Fade("#5414E4","#933CFF",12);return track;
 }
 Button Command(string glyph,string name,Action action,bool active=false){
 var b=Btn("",action,active?"#231339":"Transparent");var r=Row();var t=G(glyph,active?accent:muted);t.Margin=new Thickness(0,0,12,0);r.Children.Add(t);r.Children.Add(T(name,0,active?accent:ink,true));b.Content=r;b.HorizontalContentAlignment=HorizontalAlignment.Left;return b;}
 string query="";


 void Build(){
 ThemeWindow();
 FlowDirection=o.English?FlowDirection.LeftToRight:FlowDirection.RightToLeft;FontFamily=o.English?new FontFamily("Segoe UI"):Persian();FontSize=BaseSize;
 var root=new DockPanel{Background=B(bg),UseLayoutRounding=true};root.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)];Content=root;Attach(root,Caption(),Dock.Top);
 var strip=new DockPanel{Width=186,Margin=new Thickness(12,17,12,11)};
 var brand=Row();brand.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,new FontFamily("Segoe UI"));brand.FlowDirection=FlowDirection.LeftToRight;brand.HorizontalAlignment=HorizontalAlignment.Center;brand.Children.Add(Artwork(true));brand.Children.Add(T("  Clip",21,ink,true));brand.Children.Add(T("Rewind",21,accent,true));brand.Margin=new Thickness(0,0,0,14);Attach(strip,brand,Dock.Top);
 var bottom=new StackPanel();
 status=T("",13,green);status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(12,0,12,8);bottom.Children.Add(status);
 var capture=Btn("",Toggle);capture.HorizontalContentAlignment=HorizontalAlignment.Stretch;
 var control=new DockPanel();Attach(control,Switch(!o.Paused),Dock.Right);control.Children.Add(T(L("ثبت خودکار","Auto capture"),15,ink,true));capture.Content=control;capture.ToolTip=L("توقف یا ادامهٔ ثبت","Pause or resume capture");bottom.Children.Add(capture);
 settingsButton=Command("\uE713",L("تنظیمات","Settings"),delegate{settings=!settings;about=false;Page();});
 aboutButton=Command("\uE946",L("درباره","About"),delegate{about=!about;settings=false;Page();});
 bottom.Children.Add(settingsButton);bottom.Children.Add(aboutButton);
 Attach(strip,bottom,Dock.Bottom);
 side=new StackPanel();railScroll=new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 railScroll.SizeChanged+=delegate{FitRail();};strip.Children.Add(railScroll);var rail=Box(strip,"#0A0A10",0,0);rail.BorderBrush=B("#201D2C");rail.BorderThickness=new Thickness(0,0,1,0);Attach(root,rail,Dock.Left);
 mainHost=new Border{Margin=new Thickness(20,14,20,12)};root.Children.Add(mainHost);Page();
 }
 Border mainHost;
 Button settingsButton,aboutButton;
 void Page(){
 CloseFilters();searchDelay.Stop();ClearPreview();
 settingsButton.Background=settings?B("#281247"):Brushes.Transparent;
 aboutButton.Background=about?B("#281247"):Brushes.Transparent;
 var main=new DockPanel();Attach(main,Hero(main),Dock.Top);
 if(settings||about){Nav();if(about)About(main);else Settings(main);mainHost.Child=main;return;}
 search=new TextBox{Text=query,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=B(ink),CaretBrush=B(accent),VerticalContentAlignment=VerticalAlignment.Center,FontSize=BaseSize};
 var bar=new DockPanel();Attach(bar,Symbol("\uE721",L("جست‌وجو","Search"),()=>search.Focus()),Dock.Left);
 var clear=Symbol("\uE711",L("پاک کردن","Clear"),()=>search.Clear());var key=Edge(T("Ctrl + F",12,muted),"#1B1924",5,7);key.FlowDirection=FlowDirection.LeftToRight;key.Margin=new Thickness(7,0,7,0);key.VerticalAlignment=VerticalAlignment.Center;
 Attach(bar,clear,Dock.Right);Attach(bar,key,Dock.Right);
 var g=new Grid();var ph=T(L("جست‌وجو در تاریخچه…","Search clipboard…"),0,muted);ph.IsHitTestVisible=false;g.Children.Add(ph);g.Children.Add(search);bar.Children.Add(g);
 Action change=delegate{query=search.Text;ph.Visibility=key.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;clear.Visibility=query.Length>0?Visibility.Visible:Visibility.Collapsed;};
 change();search.TextChanged+=delegate{
 change();searchDelay.Stop();
 if(test||history.Count<=PageSize||query.Length==0)Refresh(false,false);else searchDelay.Start();
 };
 var br=Edge(bar,"#101016",4,14);search.GotKeyboardFocus+=delegate{br.BorderBrush=B(accent);};search.LostKeyboardFocus+=delegate{br.BorderBrush=B("#272630");};
 br.Margin=new Thickness(0,0,0,13);Attach(main,br,Dock.Top);
 AddFilters(main);
 AddPager(main);
 historyView=new HistoryList(this);historyHost=Box(historyView,panel,0,0);timelineSurface=new Grid{ClipToBounds=false};timelineSurface.Children.Add(historyHost);
 timelineSurface.SizeChanged+=delegate{PlaceFilters();};main.Children.Add(timelineSurface);Refresh();mainHost.Child=main;
 }
 ScrollViewer railScroll;
 void FitRail(){
 bool compact=railScroll.ActualHeight<310;
 foreach(FrameworkElement item in side.Children){
 var button=item as Button;
 if(button!=null){
 button.Padding=new Thickness(10,compact?1:6,10,compact?1:6);
 button.Margin=new Thickness(compact?1:2);
 }else item.Visibility=railScroll.ActualHeight<250?Visibility.Collapsed:Visibility.Visible;
 }
 }
 void Nav(){
 side.Children.Clear();
 metrics.Text=Num(history.Count)+L(" مورد"," clips")+"   •   "+Num(history.Count(x=>x.Pin))+L(" سنجاق‌شده"," pinned");
 foreach(int k in new[]{-1,4,0,3,1,2}){
 if(k==-1||k==0){var h=T(k==-1?L("کتابخانه","LIBRARY"):L("دسته‌بندی‌ها","CATEGORIES"),13,muted,true);h.Margin=new Thickness(14,k==-1?0:10,14,5);side.Children.Add(h);}
 bool active=!settings&&!about&&filter==k;var b=Btn("",delegate{settings=false;about=false;filter=k;pinnedOnly=false;if(k==-1){period=Period.All;query="";}Page();});b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(10,6,10,6);
 if(active)b.Background=Fade("#2D115D","#180E2E",5);
 var d=new DockPanel();var glyph=G(Glyph(k),active?accent:k==4?"#AF92F8":k<0?muted:Tint(k),18);glyph.Margin=new Thickness(0,0,12,0);Attach(d,glyph,Dock.Left);
 var n=Box(T(Num(history.Count(x=>Fits(x,k))),12,active?"#E2CEFF":muted,true),active?"#422174":"#191821",0,7);n.Padding=new Thickness(7,2,7,2);n.VerticalAlignment=VerticalAlignment.Center;Attach(d,n,Dock.Right);d.Children.Add(T(Label(k),0,active?"#EADFFF":"#DFDFEA",active));b.Content=d;side.Children.Add(b);
 }
 FitRail();
 Tell(hookError?L("منوی سریع در دسترس نیست","Quick menu unavailable"):"");
 }
 bool Fits(Entry x,int k){return k==-1||(k==4?x.Pin:x.Kind==k);}


 static FlowDirection DirectionOf(string value){
 foreach(char c in value){
 if(!char.IsLetter(c))continue;
 if((c>='\u0590'&&c<='\u08FF')||(c>='\uFB1D'&&c<='\uFDFF')||(c>='\uFE70'&&c<='\uFEFF'))return FlowDirection.RightToLeft;
 return FlowDirection.LeftToRight;
 }
 return FlowDirection.LeftToRight;
 }
 readonly Dictionary<string,BitmapSource> thumbs=new Dictionary<string,BitmapSource>();
 static BitmapSource DecodeThumbnail(Entry e){
 try{
 var bytes=e.Bytes();
 using(var m=new MemoryStream(bytes)){
 var im=new BitmapImage();im.BeginInit();im.CacheOption=BitmapCacheOption.OnLoad;
 int w=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes,16));
 int h=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes,20));
 if(w>=h)im.DecodePixelWidth=Math.Min(256,w);else im.DecodePixelHeight=Math.Min(256,h);
 im.StreamSource=m;im.EndInit();im.Freeze();return im;
 }
 }catch{return null;}
 }
 sealed class ThumbRequest{public Border Badge;public Entry Clip;public bool Small;}
 readonly List<ThumbRequest> pendingThumbs=new List<ThumbRequest>();
 bool decoding;
 void ApplyImage(Border badge,BitmapSource image,bool small){
 badge.Child=null;badge.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
 if(!small)badge.Tag=new Image{Source=image,MaxWidth=256,MaxHeight=220,Stretch=Stretch.Uniform,FlowDirection=FlowDirection.LeftToRight};
 }
 // Only one file is decrypted/decoded at a time. Requests for the popup
 // take priority over the main list. Never retain rows after unloading.
 async void LoadThumbnails(){
 if(decoding)return;
 decoding=true;
 try{
 while(pendingThumbs.Count>0){
 var request=pendingThumbs[0];pendingThumbs.RemoveAt(0);
 if(!request.Badge.IsLoaded)continue;
 var entry=request.Clip;
 BitmapSource image;
 if(!thumbs.TryGetValue(entry.Id,out image)){
 image=await Task.Run(()=>DecodeThumbnail(entry));
 if(image==null||exiting||!history.Contains(entry))continue;
 if(thumbs.Count>=48)thumbs.Remove(thumbs.Keys.First());
 thumbs[entry.Id]=image;
 }
 if(request.Badge.IsLoaded)ApplyImage(request.Badge,image,request.Small);
 }
 }finally{decoding=false;}
 }
 Border EntryIcon(Entry x,bool small){
 var glyph=G(Glyph(x.Kind),Tint(x.Kind),small?13:18);
 var chip=Box(glyph,Shade(x.Kind),0,small?7:10);chip.Width=chip.Height=small?24:39;
 if(x.Kind!=1||x.Id==null)return chip;
 chip.Width=small?54:68;chip.Height=small?32:43;chip.FlowDirection=FlowDirection.LeftToRight;
 BitmapSource cached;
 if(thumbs.TryGetValue(x.Id,out cached)){ApplyImage(chip,cached,small);return chip;}
 var task=new ThumbRequest{Badge=chip,Clip=x,Small=small};
 chip.Loaded+=delegate{
 if(chip.Background is ImageBrush)return;
 if(small)pendingThumbs.Insert(0,task);else pendingThumbs.Add(task);
 LoadThumbnails();
 };
 chip.Unloaded+=delegate{pendingThumbs.Remove(task);};
 return chip;
 }
 sealed class HistoryList:ListBox{
 readonly Nava app;
 public HistoryList(Nava a){
 app=a;Background=Brushes.Transparent;BorderThickness=new Thickness(0);Padding=new Thickness(0);HorizontalContentAlignment=HorizontalAlignment.Stretch;
 ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Auto);
 ScrollViewer.SetCanContentScroll(this,true);VirtualizingPanel.SetIsVirtualizing(this,true);VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Pixel);
 var style=new Style(typeof(ListBoxItem));
 style.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ListBoxItem'><ContentPresenter HorizontalAlignment='Stretch'/></ControlTemplate>")));
 ItemContainerStyle=style;
 }
 protected override void PrepareContainerForItemOverride(DependencyObject element,object item){
 base.PrepareContainerForItemOverride(element,item);
 ((ListBoxItem)element).Content=app.DatedRow((ClipRow)item);
 }
 protected override void ClearContainerForItemOverride(DependencyObject element,object item){
 ((ListBoxItem)element).Content=null;base.ClearContainerForItemOverride(element,item);}
 }
 HistoryList historyView;
 Border historyHost;
 Border HistoryRow(Entry x){
 var d=new DockPanel();
 var pin=Symbol(x.Pin?"\uE77A":"\uE718",L("سنجاق کردن یا برداشتن","Pin / unpin"),delegate{x.Pin=!x.Pin;x.Save();Refresh(true);},x.Pin?accent:muted);
 pin.Padding=new Thickness(8,6,8,6);pin.FontSize=15;
 var actions=Row();
 Button copy=null;var feedback=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1150)};
 Action copyNow=delegate{
 if(!Copy(x))return;
 feedback.Stop();copy.Content="\uE73E";copy.ToolTip=L("کپی شد","Copied");copy.Background=B("#087663");feedback.Start();};
 copy=Symbol("\uE8C8",L("کپی","Copy"),copyNow,"#FFFFFF");
 feedback.Tick+=delegate{feedback.Stop();copy.Content="\uE8C8";copy.ToolTip=L("کپی","Copy");copy.Background=Fade("#7925FF","#5511D8",65);};
 copy.Padding=new Thickness(9,7,9,7);copy.Background=Fade("#7925FF","#5511D8",65);copy.FontSize=15;
 var del=Symbol("\uE74D",L("حذف","Delete"),delegate{if(!x.Pin||Confirm(L("مورد سنجاق‌شده حذف شود؟","Delete pinned clip?"))){RemoveEntry(x);Refresh(true);Save();}});del.Padding=new Thickness(8,6,8,6);del.FontSize=15;

 actions.Children.Add(pin);actions.Children.Add(del);actions.Children.Add(copy);Attach(d,actions,Dock.Right);
 var when=x.Time.ToLocalTime();var date=T(Num(when.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture)),13,muted);
 var time=new StackPanel{Width=49,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,6,0)};
 time.Children.Add(date);date.FlowDirection=FlowDirection.LeftToRight;if(when.Date!=groupToday&&when.Date>=solar.MinSupportedDateTime){
 var shortDate=T(o.English?when.ToString("MMM d",System.Globalization.CultureInfo.InvariantCulture):DateText(when.Date).Substring(5),12,muted);
 shortDate.FlowDirection=FlowDirection.LeftToRight;time.Children.Add(shortDate);
 }Attach(d,time,Dock.Right);
 var badge=EntryIcon(x,false);badge.VerticalAlignment=VerticalAlignment.Center;
 var iconHost=new Border{Child=badge,Margin=new Thickness(0,0,13,0),VerticalAlignment=VerticalAlignment.Center};
 Attach(d,iconHost,Dock.Left);
 var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent};
 string value=Short(x).Trim(),meta=Kind(x.Kind);
 if(x.Kind==2){var f=value.Split(new[]{"  •  "},StringSplitOptions.None)[0];meta+= "  ·  "+f.Substring(f.LastIndexOf('\\')+1);}
 if(x.Kind==3){Uri uri;if(Uri.TryCreate(value,UriKind.Absolute,out uri))meta+="  ·  "+uri.Host;}
 body.Children.Add(T(meta,12,Tint(x.Kind),true));
 var line=T(value,BaseSize,ink);
 line.FlowDirection=DirectionOf(value);line.TextAlignment=line.FlowDirection==FlowDirection?TextAlignment.Left:TextAlignment.Right;if(line.FlowDirection==FlowDirection.RightToLeft)line.FontFamily=Persian();
 body.Children.Add(line);d.Children.Add(body);
 foreach(var el in new FrameworkElement[]{body,badge}){el.Cursor=Cursors.Hand;el.MouseLeftButtonUp+=delegate{copyNow();};SetPreview(el,x);}
 var row=Box(d,"Transparent",0,0);row.Height=61;row.Padding=new Thickness(13,4,10,4);
 row.BorderThickness=new Thickness(0,0,0,1);row.BorderBrush=B("#25242E");
 var idle=B(panel);var over=B("#180E2E");row.Background=idle;
 row.MouseEnter+=delegate{row.Background=over;};row.MouseLeave+=delegate{row.Background=idle;};
 return row;
 }
 void Refresh(bool keep=false,bool updateNav=true){
 searchDelay.Stop();ClearPreview();if(updateNav)Nav();UpdateFilters();string q=search.Text.Trim();
 var sv=FindScroll(historyView);
 double offset=sv==null||!keep?0:sv.VerticalOffset;
 if(!keep)pageIndex=0;
 historyView.ItemsSource=MakeTimeline(DateTime.Today,q);
 UpdatePager();
 if(sv!=null)sv.ScrollToVerticalOffset(offset);
 count.Text=ClipCount(matches.Count);
 if(matches.Count==0){
 var p=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
 var art=Artwork(true);art.Width=49;art.Height=49;p.Children.Add(art);
 var t=T(history.Count==0?L("برای شروع، متن، تصویر یا فایلی را کپی کنید.","Copy text, an image or a file to start."):L("موردی پیدا نشد","No clips found"),BaseSize,muted);
 t.Margin=new Thickness(14);t.TextWrapping=TextWrapping.Wrap;p.Children.Add(t);
 if(history.Count>0)p.Children.Add(Btn(L("نمایش همهٔ کپی‌ها","Show all clips"),delegate{query="";ResetFilters();},"#25183B",accent));
 historyHost.Child=p;
 }else if(historyHost.Child!=historyView)historyHost.Child=historyView;
 }
 static ScrollViewer FindScroll(DependencyObject n){
 if(n is ScrollViewer)return (ScrollViewer)n;
 for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++){var v=FindScroll(VisualTreeHelper.GetChild(n,i));if(v!=null)return v;}return null;}
 string Short(Entry x){
 var s=x.Title;
 if(s.Length>240)s=s.Substring(0,char.IsHighSurrogate(s[239])?239:240)+"…";
 return s.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');}
 bool Confirm(string s){return MessageBox.Show(this,s,"ClipRewind",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;}
 void Tell(string s){if(status!=null){status.Text=s;status.Visibility=String.IsNullOrEmpty(s)?Visibility.Collapsed:Visibility.Visible;}}
 void Toggle(){o.Paused=!o.Paused;Save();Build();TrayMenu();}


 void SettingRow(StackPanel p,string glyph,FrameworkElement title,FrameworkElement control,Button action=null){
 var grid=new Grid{MinHeight=46};
 foreach(int width in new[]{50,0,44,164})
 grid.ColumnDefinitions.Add(new ColumnDefinition{Width=width==0?new GridLength(1,GridUnitType.Star):new GridLength(width)});
 var icon=Box(G(glyph,accent,18),Shade(0),0,11);
 icon.Width=icon.Height=38;icon.VerticalAlignment=VerticalAlignment.Center;icon.HorizontalAlignment=HorizontalAlignment.Left;
 grid.Children.Add(icon);Grid.SetColumn(title,1);grid.Children.Add(title);
 if(action!=null){
 action.Width=action.Height=36;action.Padding=new Thickness(0);action.Margin=new Thickness(0);
 action.Content=G((string)action.Content,accent,16);
 Grid.SetColumn(action,2);grid.Children.Add(action);}
 control.Height=38;control.Margin=new Thickness(0);control.VerticalAlignment=VerticalAlignment.Center;
 Grid.SetColumn(control,3);grid.Children.Add(control);
 var card=Edge(grid,panel,0,14);card.Padding=new Thickness(12,5,12,5);card.Margin=new Thickness(0,0,0,7);p.Children.Add(card);
 }
 void Option(StackPanel p,string glyph,string name,string[] choices,int index,Action<int> set,bool audio=false,bool toggle=false){
 var title=T(name,0,ink,true);title.TextWrapping=TextWrapping.Wrap;
 if(toggle){
 var button=Btn("",delegate{set(index==0?1:0);Save();Build();},"#201A31");
 button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
 var track=new DockPanel();Attach(track,Switch(index==1),Dock.Right);track.Children.Add(T(choices[index],15,ink,true));
 button.Content=track;button.Padding=new Thickness(13,0,13,0);
 SettingRow(p,glyph,title,button);return;}
 var pick=Btn("",delegate{},"#201A31");pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;pick.Padding=new Thickness(13,0,13,0);
 var label=T(index<0||index>=choices.Length?"—":choices[index],15,ink,true);label.FontFamily=this.FontFamily;
 var inside=new DockPanel();Attach(inside,G("\uE70D",accent,13),Dock.Right);inside.Children.Add(label);pick.Content=inside;
 pick.Click+=delegate{
 var options=new ListBox{ItemsSource=choices,SelectedIndex=index,Background=B("#14131B"),Foreground=B(ink),FontSize=15,FontFamily=this.FontFamily,BorderThickness=new Thickness(0),MaxHeight=245,Width=156,Padding=new Thickness(5)};
 var style=new Style(typeof(ListBoxItem));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,6,10,6)));style.Setters.Add(new Setter(Control.ForegroundProperty,B(ink)));
 var template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'><Border x:Name='bg' Padding='10,6' CornerRadius='6' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter TargetName='bg' Property='Background' Value='#4F1DA4'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Background' Value='#382452'/></Trigger></ControlTemplate.Triggers></ControlTemplate>".Replace("#4F1DA4",Tone("#4F1DA4")).Replace("#382452",Tone("#382452")));style.Setters.Add(new Setter(Control.TemplateProperty,template));options.ItemContainerStyle=style;
 var pop=new System.Windows.Controls.Primitives.Popup{PlacementTarget=pick,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,AllowsTransparency=true,StaysOpen=false,Child=Edge(options,"#14131B",4,10),FlowDirection=FlowDirection};
 Action apply=delegate{int i=options.SelectedIndex;pop.IsOpen=false;if(i>=0){index=i;label.Text=choices[i];set(i);Save();}};
 options.AddHandler(UIElement.MouseLeftButtonUpEvent,new MouseButtonEventHandler(delegate(object sender,MouseButtonEventArgs ev){if(ItemsControl.ContainerFromElement(options,ev.OriginalSource as DependencyObject)!=null)apply();}),true);options.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)apply();if(e.Key==Key.Escape)pop.IsOpen=false;};pop.IsOpen=true;options.Focus();if(index>=0&&index<choices.Length)options.ScrollIntoView(choices[index]);};
 SettingRow(p,glyph,title,pick,audio?Symbol("\uE768",L("پخش صدا","Play sound"),Play,accent):null);
 }
 void Settings(DockPanel main){
 var p=new StackPanel();
 Option(p,"\uE774",L("زبان","Language"),new[]{"فارسی","English"},o.English?1:0,i=>{o.English=i==1;Build();TrayMenu();});
 AudioOptions(p);
 int[] delays={0,250,350,450,600,800,1000};
 Option(p,"\uE962",L("نگه‌داشتن کلیک راست","Right-click hold"),delays.Select(v=>v==0?L("خاموش","Off"):Num(v)+L(" میلی‌ثانیه"," ms")).ToArray(),Array.IndexOf(delays,o.Delay),i=>o.Delay=delays[i]);
 int[] limits={500,2000,10000,25000,50000,100000};
 Option(p,"\uE81C",L("ظرفیت تاریخچه","History capacity"),limits.Select(v=>Num(v.ToString("N0"))).ToArray(),Array.IndexOf(limits,o.Limit),i=>{
 if(limits[i]<history.Count(x=>!x.Pin)&&!Confirm(L("موارد قدیمیِ بدون سنجاق حذف شوند؟","Delete older unpinned clips?"))){Build();return;}o.Limit=limits[i];Trim();Nav();});
 Option(p,"\uE7E8",L("اجرا با ویندوز","Start with Windows"),new[]{L("خاموش","Off"),L("روشن","On")},o.Startup?1:0,i=>{
 try{using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
 if(i==1)k.SetValue("ClipRewind","\""+exe+"\" --tray");else k.DeleteValue("ClipRewind",false);RemoveOldStartup(k);o.Startup=i==1;}}
 catch(Exception e){Build();Tell(e.Message);}},toggle:true);
 var note=T(L("تاریخچه در همین رایانه رمزگذاری می‌شود. پیش از کپی اطلاعات حساس، ثبت را متوقف کنید. فایل‌ها با مسیرشان ذخیره می‌شوند.","History is encrypted on this PC. Pause capture before copying sensitive information. Files are stored by path."),14,muted);note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(8,5,8,5);p.Children.Add(note);
 p.Children.Add(Btn(L("حذف همه به‌جز سنجاق‌شده‌ها","Clear unpinned history"),delegate{if(Confirm(L("تاریخچهٔ بدون سنجاق پاک شود؟","Clear all unpinned clips?"))){foreach(var x in history.Where(c=>!c.Pin).ToArray())RemoveEntry(x);Save();Nav();}},"#392535","#FFA2B2"));
 var layout=new Grid();
 int rows=p.Children.Count-2;
 for(int i=0;p.Children.Count>0;i++){
 var child=(FrameworkElement)p.Children[0];p.Children.RemoveAt(0);
 var row=new RowDefinition{Height=i<rows?new GridLength(1,GridUnitType.Star):GridLength.Auto};
 if(i<rows){
 row.MaxHeight=65;
 var card=(Border)child;card.Padding=new Thickness(12,0,12,0);card.Margin=new Thickness(0,0,0,4);
 ((Grid)card.Child).MinHeight=0;
 }
 layout.RowDefinitions.Add(row);Grid.SetRow(child,i);layout.Children.Add(child);
 }
 layout.SizeChanged+=delegate{
 bool tight=layout.ActualHeight<405;
 note.Margin=new Thickness(8,tight?0:5,8,tight?0:5);
 for(int i=0;i<rows;i++){
 var grid=(Grid)((Border)layout.Children[i]).Child;
 foreach(FrameworkElement el in grid.Children)if(Grid.GetColumn(el)==3)el.Height=tight?32:38;
 }
 };
 main.Children.Add(layout);

 }

 bool about,exiting;

 const string Channel="https://t.me/ai_expertts",GitHub="https://github.com/MohsenNBI";
 Button Contact(string name,string link,string glyph){
 var b=Btn("",delegate{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link){UseShellExecute=true});},panel,ink,link);
 b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(15,11,15,11);b.Margin=new Thickness(0,6,0,0);
 var d=new DockPanel();var icon=Box(G(glyph,accent,18),Shade(1),12,12);icon.Margin=new Thickness(0,0,14,0);Attach(d,icon,Dock.Left);Attach(d,G("\uE8A7",accent),Dock.Right);
 var t=new StackPanel();t.Children.Add(T(name,16,ink,true));var url=T(link.Replace("https://",""),14,muted);url.FlowDirection=FlowDirection.LeftToRight;url.TextAlignment=o.English?TextAlignment.Left:TextAlignment.Right;t.Children.Add(url);d.Children.Add(t);b.Content=d;return b;
 }
 void About(DockPanel main){
 var p=new StackPanel();main.Children.Add(new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
 UpdateRow(p);
 var body=new StackPanel();var panelBox=Edge(body,panel,22,18);panelBox.Background=Fade("#1E1230","#0C0C11",55);p.Children.Add(panelBox);
 var avatar=Box(T("MN",25,"#FFFFFF",true),violet,0,28);((TextBlock)avatar.Child).HorizontalAlignment=HorizontalAlignment.Center;avatar.Width=avatar.Height=65;avatar.Background=Fade("#942BFF","#4411C7");avatar.HorizontalAlignment=HorizontalAlignment.Center;body.Children.Add(avatar);
 var name=T("MohsenNBI",25,ink,true);name.HorizontalAlignment=HorizontalAlignment.Center;name.Margin=new Thickness(0,9,0,0);body.Children.Add(name);
 var desc=T(L("سازندهٔ کلیپ‌ریوایند","Creator of ClipRewind"),15,muted);desc.HorizontalAlignment=HorizontalAlignment.Center;desc.Margin=new Thickness(0,3,0,13);body.Children.Add(desc);
 body.Children.Add(Contact(L("کانال تلگرام","Telegram channel"),Channel,"\uE724"));body.Children.Add(Contact(L("گیت‌هاب","GitHub"),GitHub,"\uE943"));

 }
 void TrayUpdates(){
 settings=false;about=true;Page();
 if(!test){if(!IsVisible)Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
 // Never let a tray click implicitly install or launch a pending update.
 if(busy||result==Result.Ready)return;
 result=Result.Idle;UpdateClick();
 }
 string[] TrayLabels(){
 return new[]{L("باز کردن","Open"),o.Paused?L("ادامهٔ ثبت","Resume capture"):L("توقف ثبت","Pause capture"),L("بررسی به‌روزرسانی","Check for updates"),L("خروج","Exit")};
 }
 void TrayCommand(int command){
 if(exiting)return;
 switch(command){
 case 1:Restore();break;
 case 2:Toggle();break;
 case 3:TrayUpdates();break;
 case 4:exiting=true;Close();break;
 }}
 void TrayMenu(){if(tray!=null)tray.Update(TrayLabels(),!o.English);}
 void Restore(){Show();WindowState=WindowState.Normal;Activate();if(!settings&&!about)Refresh();else Nav();}
 BitmapSource IconSource(){return TileBitmap(64);}

 const int QuickLimit=20;
 int quickStart,wheelBalance;
 TextBlock quickRange;
 List<TextBlock> quickLabels=new List<TextBlock>();
 List<Border> quickChips=new List<Border>();

 int hovered=-1;
 Brush quickIdle,quickOver;
 void Highlight(int index){
 if(index==hovered)return;
 if(hovered>=0&&hovered<rows.Count)rows[hovered].Background=quickIdle;
 hovered=index;
 if(index>=0)rows[index].Background=quickOver;
 }
 void PaintQuick(){
 for(int i=0;i<rows.Count;i++){
 var x=quick[quickStart+i];var label=quickLabels[i];var chip=quickChips[i];
 string s=Short(x).Trim();
 var dir=x.Kind==1||x.Kind==3?FlowDirection.LeftToRight:DirectionOf(s);
 var container=(DockPanel)rows[i].Child;
 container.FlowDirection=dir;
 label.FlowDirection=dir;label.TextAlignment=TextAlignment.Left;
 label.Text=s;label.FontFamily=dir==FlowDirection.RightToLeft?Persian():new FontFamily("Segoe UI");
 chip.Child=EntryIcon(x,true);
 }
 quickRange.Text=Num(quickStart+1)+" – "+Num(quickStart+rows.Count)+" / "+Num(quick.Count);
 if(history.Count>QuickLimit)quickRange.Text+=L(" مورد اخیر"," recent");
 }
 void Wheel(int delta){
 if(popup==null||rows.Count==0)return;
 wheelBalance+=delta;int steps=wheelBalance/120;wheelBalance%=120;
 int start=Math.Max(0,Math.Min(quick.Count-rows.Count,quickStart-steps*3));
 if(start==quickStart)return;quickStart=start;PaintQuick();
 }
 void DismissQuick(){
 var old=popup;popup=null;quick=null;quickRange=null;
 rows.Clear();quickChips.Clear();quickLabels.Clear();hovered=-1;
 if(old!=null)old.Close();
 }
 void ResetQuick(){
 ++pasteRequest;
 DismissQuick();
 gesture_repair();
 }
 Entry ReleaseQuick(int x,int y){
 if(popup==null)return null;
 try{
 int i=Hit(x,y);return i<0?null:quick[quickStart+i];
 }finally{DismissQuick();}
 }
 void OpenQuick(IntPtr dest){
 DismissQuick();if(history.Count==0)return;
 target=dest;targetFocus=FocusOf(dest);System.Drawing.Point pt;GetCursorPos(out pt);
 var area=F.Screen.FromPoint(pt).WorkingArea;
 var scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
 var p=new StackPanel();rows.Clear();quickLabels.Clear();quickChips.Clear();hovered=-1;quickIdle=B("#15131F");quickOver=B(violet);
 var header=new DockPanel{Margin=new Thickness(9,4,9,9)};
 quickRange=T("",12,muted);quickRange.FlowDirection=FlowDirection.LeftToRight;Attach(header,quickRange,Dock.Right);
 header.Children.Add(T(L("چسباندن سریع","Quick paste"),15,accent,true));p.Children.Add(header);
 quick=history.GetRange(0,Math.Min(QuickLimit,history.Count));quickStart=wheelBalance=0;
 int visible=Math.Min(quick.Count,Math.Max(1,Math.Min(8,(int)((area.Height/scale-100)/50))));
 for(int i=0;i<visible;i++){
 var d=new DockPanel();var chip=new Border{Margin=new Thickness(2,0,9,0),VerticalAlignment=VerticalAlignment.Center};quickChips.Add(chip);Attach(d,chip,Dock.Left);
 var label=T("",Math.Min(BaseSize,13));label.TextWrapping=TextWrapping.Wrap;label.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;label.LineHeight=17;label.MaxHeight=36;quickLabels.Add(label);d.Children.Add(label);
 var b=Box(d,"#15131F",5,0);b.Height=46;b.Margin=new Thickness(2);b.Background=quickIdle;rows.Add(b);p.Children.Add(b);}
 var hint=T(L("با چرخ ماوس بگردید و روی گزینه رها کنید","Scroll with the wheel and release to paste"),12,muted);hint.Margin=new Thickness(9,7,9,2);p.Children.Add(hint);PaintQuick();
 var quickPanel=Edge(p,"#0B0A11",9,0,"#6135A0");quickPanel.FlowDirection=FlowDirection;
 popup=new Window{Opacity=test?0:1,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,AllowsTransparency=false,Background=B("#0B0A11"),SizeToContent=SizeToContent.Height,Width=Math.Min(390,area.Width/scale),Content=quickPanel,FlowDirection=FlowDirection.LeftToRight,FontFamily=FontFamily};
 var h=new WindowInteropHelper(popup).EnsureHandle();SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000080);
 // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND on Windows 11.
 int square=1;DwmSetWindowAttribute(h,33,ref square,sizeof(int));
 if(Shield(h)==0){ResetQuick();PrivacyWarning();return;}
 popup.Show();popup.UpdateLayout();
 int w=(int)Math.Ceiling(popup.ActualWidth*scale),ht=(int)Math.Ceiling(popup.ActualHeight*scale);
 int left=pt.X+12+w<=area.Right?pt.X+12:pt.X-w-12;
 SetWindowPos(h,new IntPtr(-1),Math.Max(area.Left,left),Math.Max(area.Top,Math.Min(pt.Y-20,area.Bottom-ht)),w,ht,16);
 var menu=popup;
 MouseEventHandler moved=delegate(object sender,MouseEventArgs e){if(popup==menu){var pos=menu.PointToScreen(e.GetPosition(menu));Highlight(Hit((int)pos.X,(int)pos.Y));}};
 menu.MouseMove+=moved;menu.MouseLeave+=delegate{if(popup==menu)Highlight(-1);};
 menu.Closed+=delegate{menu.MouseMove-=moved;if(popup==menu){popup=null;ResetQuick();}};
 }
 int Hit(int x,int y){return rows.FindIndex(b=>new Rect(b.RenderSize).Contains(b.PointFromScreen(new Point(x,y))));}
 IntPtr Msg(IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled){
 if(m==0x31D){tries=0;retry.Stop();Dispatcher.BeginInvoke(new Action(Capture));}
 // Cancel any old destination on suspend, resume, session changes and display changes.
 if((m==0x218&&(w.ToInt64()==4||w.ToInt64()==7||w.ToInt64()==18))||m==0x2B1||m==0x7E){
 ResetQuick();
 }
 if(m>=0x8100&&m<=0x8105){
 try{
 if(m==0x8100&&o.Delay>0&&gesture_active(unchecked((uint)l.ToInt64()))!=0){
 ++pasteRequest;
 OpenQuick(w);
 }
 if(m==0x8103)Wheel((int)l);
 if(m==0x8101&&popup!=null)FinishQuick(unchecked((int)w.ToInt64()),unchecked((int)l.ToInt64()));
 if(m==0x8104)DismissQuick();
 if(m==0x8102||m==0x8105){
 hookError=m==0x8102;
 if(hookError)DismissQuick();
 Nav();
 }
 }catch(Exception){ResetQuick();Tell(L("منوی سریع دوباره آماده می‌شود. یک بار دیگر امتحان کنید.","Quick paste is restarting. Try again."));}
 }
 return IntPtr.Zero;}
 static void RemoveOldStartup(RegistryKey k){
 foreach(var old in new[]{"NavaClip","ClipTrail"}){
 var path=k.GetValue(old) as string;
 if(path!=null&&path.EndsWith("\\"+old+".exe\" --tray",StringComparison.OrdinalIgnoreCase))k.DeleteValue(old,false);
 }}
 Nava(){
 Directory.CreateDirectory(Dir);Vault.Start(test);if(File.Exists(prefs))try{using(var s=File.OpenRead(prefs))o=(Options)xml.Deserialize(s);}catch{}
 Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'><Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#565362' CornerRadius='3' Margin='4,1,1,1' MinHeight='15'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
 System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{CaptionHeight=34,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
 StateChanged+=delegate{ThemeWindow();if(maximize!=null)maximize.Content=WindowState==WindowState.Maximized?"\uE923":"\uE922";};
 NormalizeOptions();
 Title="ClipRewind";Width=Math.Min(970,SystemParameters.WorkArea.Width-24);Height=Math.Min(700,SystemParameters.WorkArea.Height-24);MinWidth=740;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=B(bg);Icon=IconSource();
 LoadHistory();Build();PreviewKeyDown+=(s,e)=>{if(!settings&&!about&&e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}};
 Closing+=(s,e)=>{if(!exiting){e.Cancel=true;Hide();}};
 Application.Current.SessionEnding+=delegate{exiting=true;};
 PrivacyInit();SetupFilterEvents();
 if(test)return;
 hwnd=new WindowInteropHelper(this).EnsureHandle();
 if(Shield(hwnd)==0)throw new InvalidOperationException(L("محافظت تصویر در ویندوز فعال نشد. تاریخچه نمایش داده نشد.","Windows capture protection unavailable. History was not shown."));
 if(o.Startup)try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)){
 if(k!=null){
 k.SetValue("ClipRewind","\""+exe+"\" --tray");
 RemoveOldStartup(k);}
 }}catch{Tell(L("تنظیم اجرای خودکار را بررسی کنید","Check startup settings"));}
 messageHook=Msg;HwndSource.FromHwnd(hwnd).AddHook(messageHook);sessionEvents=WTSRegisterSessionNotification(hwnd,0);ThemeWindow();
 retry.Tick+=delegate{Capture();};
 if(!AddClipboardFormatListener(hwnd))throw new Exception(L("ثبت کلیپ‌بورد ممکن نشد","Clipboard listener failed"));
 tray=new TrayHost(exe,TrayLabels(),!o.English,command=>Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>TrayCommand(command))));
 StateChanged+=delegate{if(WindowState==WindowState.Minimized)Hide();};
 Closing+=delegate{if(exiting&&sessionEvents){WTSUnRegisterSessionNotification(hwnd);sessionEvents=false;}};
 Closed+=delegate{stopListener=true;configure(0);DismissQuick();StopAudio();tray.Dispose();Application.Current.Shutdown();};
 configure((uint)(history.Count==0?0:o.Delay));new Thread(Listen){IsBackground=true,Name="ClipRewind quick paste"}.Start();
 }
 static void Assert(bool ok,[System.Runtime.CompilerServices.CallerLineNumber] int line=0){if(!ok)throw new Exception("Check failed at line "+line);}

 BitmapSource Sample(){
 var v=new DrawingVisual();using(var dc=v.RenderOpen()){
 dc.DrawRectangle(Fade("#6039A4","#B682FE",90),null,new Rect(0,0,960,240));
 var rand=new Random(45);for(int i=0;i<100;i++)dc.DrawEllipse(B("#8FFFD698"),null,new Point(rand.Next(960),rand.Next(110)),1,1);
 dc.DrawEllipse(new RadialGradientBrush(C("#FFE4DAFF"),C("#007676FF")),null,new Point(615,128),250,160);
 dc.DrawEllipse(B("#F4E7FF"),null,new Point(615,120),56,56);
 for(int l=0;l<5;l++){
 var geom=new StreamGeometry();using(var c=geom.Open()){
 c.BeginFigure(new Point(0,260),true,true);double j=0;for(int x=0;x<=970;x+=5){j=j*.92+rand.Next(-5,6);double y=143+23*l-0.14*Math.Abs(x-580)+Math.Sin(x*.023+l*8)*20+Math.Sin(x*.067+l*4)*5+j;c.LineTo(new Point(x,y),true,false);}c.LineTo(new Point(970,260),true,false);}
 dc.DrawGeometry(B(new[]{"#A178D4","#6F44BE","#492388","#301961","#130E26"}[l]),null,geom);}
 }
 var b=new RenderTargetBitmap(960,240,96,96,PixelFormats.Pbgra32);b.Render(v);return b;}
 void NormalizeOptions(){
 if(o==null)o=new Options();
 if(o.Sound<0||o.Sound>Custom||(o.Sound==Custom&&String.IsNullOrWhiteSpace(o.AudioFile)))o.Sound=1;
 if(o.Limit<=0)o.Limit=10000;
 if(o.Delay<0||o.Delay>1000)o.Delay=450;
 }
 void TestFilters(Action<string> render){
 foreach(bool english in new[]{false,true})foreach(bool light in new[]{false,true})foreach(bool dates in new[]{true,false}){
 o.English=english;o.Light=light;Build();
 var v=(DockPanel)Content;v.Measure(new Size(952,653));v.Arrange(new Rect(0,0,952,653));v.UpdateLayout();
 if(dates)DatesMenu();else TypesMenu();
 v.UpdateLayout();Assert(flyout!=null&&filterChoices.Count==(dates?10:5));
 var anchor=flyoutAnchor;
 var a=anchor.TranslatePoint(new Point(0,anchor.ActualHeight),v);
 var m=flyout.TranslatePoint(new Point(),v);
 Assert(Math.Abs(a.X-m.X)<=2&&m.Y-a.Y>=0&&m.Y-a.Y<16);
 Assert(((SolidColorBrush)flyout.Background).Color==C(light?"#FFFFFF":"#17161F"));
 render((english?"en-":"fa-")+(light?"day-":"night-")+(dates?"dates":"types"));
 filterChoices[dates?3:1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 Assert(flyout==null&&(dates?period==Period.Yesterday:filter==0));
 period=Period.All;filter=-1;
 }
 o.English=false;o.Light=false;Build();
 var root=(DockPanel)Content;root.Measure(new Size(724,480));root.Arrange(new Rect(0,0,724,480));root.UpdateLayout();
 DatesMenu();root.UpdateLayout();Assert(flyout.ActualHeight<=timelineSurface.ActualHeight);
 render("mini-menu");DatesMenu();Assert(flyout==null);Build();
 }
 void TestTimeline(Action<string> render){
 var saved=history;history=new List<Entry>();var today=DateTime.Today;
 foreach(var offset in new[]{0,0,1,5,10,35,95}){
 history.Add(new Entry{Time=today.AddDays(-offset).AddHours(13-history.Count).ToUniversalTime(),Kind=0,Title="كتاب ۱۲۳",Pin=offset==1});
 }
 var sample=MakeTimeline(today,"123 کتاب");
 Assert(sample.Count==7&&sample[0].Heading.Count==2&&sample[1].Heading==null&&sample[2].Heading.Day==today.AddDays(-1));
 Assert(DayName(today,today)=="امروز"&&DayName(today.AddDays(-1),today)=="دیروز");
 Assert(StartWeek(today).DayOfWeek==DayOfWeek.Saturday);
 Assert(DayName(StartWeek(today).AddDays(-3),today)=="هفتهٔ قبل");
 Assert(DayName(StartMonth(today).AddDays(-16),today)=="ماه قبل");
 DateTime parsed,start,end;
 Assert(TryDay("۱۴۰۳/۱۲/۳۰",out parsed)&&DateText(parsed)=="۱۴۰۳/۱۲/۳۰");
 Assert(!TryDay("۱۴۰۴/۱۲/۳۰",out parsed)&&!TryDay("1405/13/01",out parsed));
 Assert(TryDay(DateText(today),out parsed)&&parsed==today);
 period=Period.Yesterday;pinnedOnly=true;filter=0;
 Assert(MakeTimeline(today,"کتاب").Count==1);filter=2;Assert(MakeTimeline(today,"").Count==0);
 filter=-1;pinnedOnly=false;period=Period.Seven;Assert(MakeTimeline(today,"").Count==4);
 period=Period.LastMonth;Bounds(today,out start,out end);Assert(start==StartMonth(start)&&end.AddDays(1)==StartMonth(today));
 period=Period.Custom;fromDay=today.AddDays(-5);toDay=today.AddDays(-1);Assert(MakeTimeline(today,"").Count==2);
 period=Period.All;history=saved;
 var savedTimes=history.Select(c=>c.Time).ToArray();
 for(int j=0;j<4;j++)history[j].Time=today.AddDays(new[]{0,-1,-9,-36}[j]).AddHours(11-j).AddMinutes(22+j*7).ToUniversalTime();
 Build();render("timeline");Build();render("mini-timeline");o.Light=true;Build();render("timeline-light");
 o.English=true;Assert(StartWeek(today).DayOfWeek==DayOfWeek.Monday);
 Assert(TryDay("2024-02-29",out parsed)&&!TryDay("2025/02/29",out parsed));
 period=Period.LastMonth;Bounds(new DateTime(2026,1,3),out start,out end);
 Assert(start==new DateTime(2025,12,1)&&end==new DateTime(2025,12,31));
 period=Period.Thirty;Build();render("mini-types");o.English=false;o.Light=false;period=Period.All;
 for(int j=0;j<4;j++)history[j].Time=savedTimes[j];
 Build();
 }
 void WaitForThumbnail(){
 var frame=new DispatcherFrame();int retries=0;
 var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
 timer.Tick+=delegate{
 if(++retries<500&&!( ((Border)quickChips[1].Child).Background is ImageBrush))return;
 timer.Stop();frame.Continue=false;
 };
 timer.Start();Dispatcher.PushFrame(frame);
 Assert(((Border)quickChips[1].Child).Background is ImageBrush);
 }
 void Test(){
 TestUpdates();TrayHost.CheckLoop(exe,TrayLabels());
 o=new Options{Sound=Custom,Limit=-1,Delay=-1};NormalizeOptions();Assert(o.Sound==1&&o.Limit==10000&&o.Delay==450);

 using(var old=new StringReader("<Options><Font>Arial</Font><Size>15</Size><Delay>450</Delay><Sound>1</Sound><Limit>10000</Limit></Options>")){
 o=(Options)xml.Deserialize(old);Build();Assert(BaseSize==15&&typeof(Options).GetField("Size")==null&&o.Limit==10000&&FontFamily.Source.Contains("Dastkhat")&&FontFamily.GetTypefaces().Count>=3&&typeof(Options).GetField("Font")==null);}
 
 for(int i=1;i<Custom;i++)using(var sound=new SoundPlayer(ToneWave(i))){sound.Load();Assert(sound.IsLoadCompleted);}
 Assert(SoundNames().Length==Custom+1);
 string wav=Path.Combine(Dir,"sample.wav");File.WriteAllBytes(wav,ToneWave(14).ToArray());SelectAudio(wav);
 using(var s=File.OpenRead(prefs)){var saved=(Options)xml.Deserialize(s);Assert(saved.Sound==Custom&&saved.AudioFile==wav);}
 string invalid=wav+".txt";File.Move(wav,invalid);
 try{SelectAudio(invalid);throw new Exception("Unsupported extension accepted");}catch(InvalidDataException){Assert(o.AudioFile==wav);}
 File.Delete(invalid);o.AudioFile="";o.Sound=1;
 var sample=Vault.Derive("example-sample",new byte[16]);Assert(sample.Length==64);
 var cipher=Vault.Seal(sample);Assert(Vault.Read(cipher).SequenceEqual(sample));cipher[23]^=1;try{Vault.Read(cipher);Assert(false);}catch(CryptographicException){}
 var d=new DataObject();d.SetText("طرح اولیه آماده است. نسخهٔ آزمایشی را برای جلسهٔ فردا بررسی کنیم.");d.SetData(DataFormats.Html,"<b>Nava</b>");
 byte[] b;var x=Entry.Parse(d,out b);Add(x,b);Add(x,b);Assert(history.Count==1&&x.Data().GetText()==d.GetText());x.Pin=true;x.Save();
 d=new DataObject();d.SetFileDropList(new StringCollection{@"C:\Projects\Design\Brand-Guidelines.pdf"});x=Entry.Parse(d,out b);Add(x,b);Assert(x.Data().GetFileDropList()[0]==@"C:\Projects\Design\Brand-Guidelines.pdf");
 d=new DataObject();d.SetImage(Sample());x=Entry.Parse(d,out b);Add(x,b);Assert(x.Data().GetImage().PixelWidth>0);
 d=new DataObject();d.SetText("https://design.microsoft.com/fluent");x=Entry.Parse(d,out b);Add(x,b);Assert(x.Kind==3);
 history.Clear();LoadHistory();Assert(history.Count==4&&history.Count(v=>v.Pin)==1);
 Refresh();search.Text="آزمایشی";Assert(matches.Count==1);search.Clear();
 Action<string> render=name=>{var v=(DockPanel)Content;Content=null;v.Background=B(bg);v.FlowDirection=FlowDirection;v.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,FontFamily);int w=name=="narrow"||name.StartsWith("mini")?724:952;int h=name.StartsWith("mini")?480:653;v.Measure(new Size(w,h));v.Arrange(new Rect(0,0,w,h));v.UpdateLayout();
 if(settings){
 var layout=(Grid)((DockPanel)mainHost.Child).Children[1];
 Assert(layout.Children.Count==8&&FindScroll(layout)==null&&railScroll.ScrollableHeight<1);
 foreach(FrameworkElement item in layout.Children)Assert(item.TranslatePoint(new Point(0,item.ActualHeight),v).Y<=h);
 }
 var pic=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);pic.Render(v);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(pic));using(var f=File.Create(name+".png"))png.Save(f);};
 hwnd=new WindowInteropHelper(this).EnsureHandle();
 TestTimeline(render);
 Assert(history[0].Data().GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
 Assert(Excluded(history[0].Data()));
 var legacy=new DataObject();legacy.SetText("Legacy item");
 var oldClip=Entry.Parse(legacy,out b);Assert(oldClip.Id!=oldClip.LegacyId);oldClip.Id=oldClip.LegacyId;Add(oldClip,b);
 var again=Entry.Parse(legacy,out b);Add(again,b);
 Assert(history.Count==5&&again.Id==oldClip.LegacyId&&again.Data().GetText()=="Legacy item");RemoveEntry(again);
 uint protection=Shield(hwnd);if(protection==0)throw new Exception("Main window protection failed: "+Marshal.GetLastWin32Error());
 TestFilters(render);
 Assert(ChooseRange()&&fromDay==StartMonth(DateTime.Today)&&fromDay==toDay);
 thumbs.Clear();
 OpenQuick(IntPtr.Zero);if(popup==null)throw new Exception("Quick protection failed");
 WaitForThumbnail();
 Assert(((Border)popup.Content).CornerRadius==new CornerRadius(0)&&rows.All(r=>r.CornerRadius==new CornerRadius(0)));
 uint quickProtection;bool verified=GetWindowDisplayAffinity(new WindowInteropHelper(popup).Handle,out quickProtection);
 if(verified)Assert(quickProtection!=0);
 uint mainActual;Assert(GetWindowDisplayAffinity(hwnd,out mainActual)&&mainActual!=0);
 Assert(rows.Count==4);
 bool consumed=false;
 Msg(hwnd,0x8104,IntPtr.Zero,IntPtr.Zero,ref consumed);
 Assert(popup==null&&quick==null&&rows.Count==0);
 Msg(hwnd,0x8100,IntPtr.Zero,new IntPtr(98),ref consumed);
 Assert(popup==null);
 foreach(int message in new[]{0x218,0x2B1,0x7E}){
 OpenQuick(IntPtr.Zero);int before=pasteRequest;
 Msg(hwnd,message,new IntPtr(7),IntPtr.Zero,ref consumed);
 Assert(popup==null&&rows.Count==0&&pasteRequest>before);
 }
 Msg(hwnd,0x8102,IntPtr.Zero,IntPtr.Zero,ref consumed);Assert(hookError);
 Msg(hwnd,0x8105,IntPtr.Zero,IntPtr.Zero,ref consumed);Assert(!hookError);
 OpenQuick(IntPtr.Zero);Assert(rows.Count==4);
 var point=rows[1].PointToScreen(new Point(30,20));Assert(Hit((int)point.X,(int)point.Y)==1);popup.Close();popup=null;
 for(int i=0;i<41;i++)history.Add(new Entry{Time=DateTime.UtcNow.AddDays(-i-1),Kind=0,Title=i<4?new[]{"جلسهٔ شنبه ساعت ۱۰","Design review at 10:30","۱۲۳ • یادداشت‌های پروژه","2026 — Release notes"}[i]:"item "+i});
 OpenQuick(IntPtr.Zero);popup.UpdateLayout();
 Assert(quickLabels[3].FlowDirection==FlowDirection.RightToLeft&&quickLabels[0].FlowDirection==FlowDirection.LeftToRight);
 Assert(DirectionOf("123... سلام World")==FlowDirection.RightToLeft&&DirectionOf(" ۱۲۳ — English متن")==FlowDirection.LeftToRight);
 Assert(((Border)quickChips[1].Child).Background is ImageBrush);
 Assert(((Border)quickChips[0].Child).Width==24);
 Highlight(2);Brush check=rows[2].Background;for(int k=0;k<100;k++)Highlight(2);Assert(rows[2].Background==check);
 Highlight(3);Assert(rows[2].Background==quickIdle&&rows[3].Background==quickOver);popup.UpdateLayout();
 var view=(FrameworkElement)popup.Content;
 var bitmap=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth),(int)Math.Ceiling(view.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(view);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));using(var f=File.Create("quick.png"))enc.Save(f);
 int visible=rows.Count;Assert(visible<=8&&quick.Count==QuickLimit&&quick.Last()==history[19]);
 Wheel(-60);Assert(quickStart==0);Wheel(-60);Assert(quickStart==3);Assert(quickLabels[0].FlowDirection==FlowDirection.RightToLeft&&quickLabels[2].FlowDirection==FlowDirection.LeftToRight);Wheel(-12000);Assert(quickStart==quick.Count-visible);
 Wheel(120);Assert(quickStart==quick.Count-visible-3);Wheel(-120);
 popup.UpdateLayout();
 Assert(quickLabels[visible-1].Text=="item 15");Assert(!(((Border)quickChips[1].Child).Background is ImageBrush));
 var lastPoint=rows[visible-1].PointToScreen(new Point(20,20));
 Assert(ReleaseQuick((int)lastPoint.X,(int)lastPoint.Y).Title=="item 15");
 OpenQuick(IntPtr.Zero);Assert(quickStart==0&&ReleaseQuick(-50000,-50000)==null);
 Refresh();Assert(historyView.Items.Count==PageSize&&matches.Count==45&&pager.Visibility==Visibility.Visible);
 var testRoot=(DockPanel)Content;testRoot.Measure(new Size(952,653));testRoot.Arrange(new Rect(0,0,952,653));testRoot.UpdateLayout();
 var rendered=(ListBoxItem)historyView.ItemContainerGenerator.ContainerFromIndex(1);
 var imageRow=(Border)rendered.Content;
 var iconHost=(Border)((DockPanel)imageRow.Child).Children[2];Assert(((Border)iconHost.Child).Tag is Image);
 for(int t=0;t<30;t++){
 imageRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
 Assert(((SolidColorBrush)imageRow.Background).Color==C("#180E2E"));
 imageRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
 Assert(((SolidColorBrush)imageRow.Background).Color==C(panel));}
 var scroller=FindScroll(historyView);Assert(scroller!=null&&scroller.ScrollableHeight>0);scroller.ScrollToEnd();testRoot.UpdateLayout();
 Assert(historyView.ItemContainerGenerator.ContainerFromIndex(PageSize-1)!=null);
 MovePage(1);testRoot.UpdateLayout();
 Assert(historyView.Items.Count==15&&pageIndex==1&&!older.IsEnabled&&newer.IsEnabled);
 Assert(((ClipRow)historyView.Items[0]).Clip==history[30]&&((ClipRow)historyView.Items[0]).Heading!=null);
 Assert(((ClipRow)historyView.Items[14]).Clip==history[44]);
 MovePage(-1);Assert(pageIndex==0);
 for(int i=45;i<400;i++)history.Add(new Entry{Time=DateTime.UtcNow.AddDays(-i),Kind=0,Title="archive "+i,Pin=i==399});
 Refresh();Assert(historyView.Items.Count==30&&matches.Count==400&&LastPage==13);
 render("paged");Build();
 for(int i=0;i<=13;i++){
 Assert(pageIndex==i&&historyView.Items.Count<=30&&((ClipRow)historyView.Items[0]).Clip==history[30*i]);
 MovePage(1);
 }
 Assert(pageIndex==13&&historyView.Items.Count==10);
 search.Text="archive 399";Assert(pageIndex==0&&matches.Single()==history[399]&&pager.Visibility==Visibility.Collapsed);
 search.Clear();pinnedOnly=true;Refresh();Assert(matches.Count==2&&matches.Last()==history[399]);
 pinnedOnly=false;Refresh();
 for(int i=0;i<12;i++){
 OpenQuick(IntPtr.Zero);Assert(quick.Count==20&&rows.Count<=8);Wheel(-12000);
 Assert(quick[quickStart+rows.Count-1]==history[19]);DismissQuick();
 }
 Assert(history.Count==400);
 o.English=true;o.Light=true;Build();MovePage(1);
 Assert(pageNumber.Text=="Page 2 of 14");render("mini-paged-en");
 o.English=false;o.Light=false;Build();
 for(int i=400;i<10000;i++)history.Add(new Entry{Time=DateTime.UtcNow.AddDays(-i),Kind=0,Title="archive "+i});
 Refresh();Assert(LastPage==333&&Object.ReferenceEquals(matches,history)&&historyView.Items.Count==30);
 OpenQuick(IntPtr.Zero);Assert(quick.Count==20&&quick[19]==history[19]);DismissQuick();
 search.Text="archive 9999";Assert(matches.Single()==history.Last());search.Clear();
 history.RemoveRange(45,9955);
 history.RemoveRange(4,41);var shell=Content;settings=true;Page();about=true;settings=false;Page();Assert(Content==shell);about=false;Page();
 Assert(Channel.StartsWith("https://t.me/")&&GitHub.EndsWith("MohsenNBI"));
 Assert(FontFamily.Source.Contains("Dastkhat")&&FontFamily.GetTypefaces().Count>=3);Assert(TrayLabels().Length==4&&TrayLabels()[2]=="بررسی به‌روزرسانی");TrayHost.CheckMenu(TrayLabels());
 busy=true;TrayUpdates();Assert(about&&!settings&&!this.check.IsEnabled);busy=false;about=false;Page();
 Assert(darkButton.IsChecked==true);render("fa");lightButton.IsChecked=true;Assert(lightButton.IsChecked==true&&lightButton.Foreground==Brushes.White);Assert(System.Windows.Shell.WindowChrome.GetWindowChrome(this).GlassFrameThickness.Left==1);Assert(o.Light&&daylight&&((SolidColorBrush)caption.Background).Color==Colors.White);render("day");using(var s=File.OpenRead(prefs))Assert(((Options)xml.Deserialize(s)).Light);darkButton.IsChecked=true;Assert(darkButton.IsChecked==true);Assert(System.Windows.Shell.WindowChrome.GetWindowChrome(this).GlassFrameThickness.Left==0);Assert(!o.Light&&!daylight&&((SolidColorBrush)caption.Background).Color==C("#0A0A10"));for(int i=0;i<9;i++)history.Add(history[0]);Refresh();render("many");history.RemoveRange(4,9);Build();render("list");settings=true;Build();render("settings");Build();render("narrow");Build();render("mini-fa");o.Light=true;Build();render("light");o.Light=false;settings=false;about=true;Build();render("about");Assert(this.check!=null&&updateTitle.Text.Contains(DisplayVersion)&&!String.IsNullOrEmpty(versionInfo.Text));about=false;settings=true;o.English=true;o.Light=true;Build();Assert(FontFamily.Source=="Segoe UI");Assert(TrayLabels()[2]=="Check for updates");TrayHost.CheckMenu(TrayLabels());render("en");Build();render("mini-en");Save();
 var keys=PasteKeys();Assert(keys.Length==4&&keys[1].key==0x56&&keys[3].flags==2&&Marshal.SizeOf(typeof(KeyInput))==40);
 using(var box=new F.TextBox()){
 box.Multiline=true;box.Text="prefix replace suffix";box.Select(7,7);var handle=box.Handle;
 var chosen=history.Last();Assert(chosen.Pin&&chosen.Kind==0);
 for(int j=0;j<12;j++)history.Insert(0,new Entry{Kind=0,Title="Test "+j});
 OpenQuick(IntPtr.Zero);targetFocus=handle;Wheel(-1200);popup.UpdateLayout();Assert(quickStart>0&&quick[quickStart+rows.Count-1]==chosen);history.RemoveRange(0,12);
 var pp=rows.Last().PointToScreen(new Point(12,18));bool handled=false;
 Msg(hwnd,0x8101,new IntPtr((int)pp.X),new IntPtr((int)pp.Y),ref handled);
 var frame=new DispatcherFrame();var wait=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
 wait.Tick+=delegate{wait.Stop();frame.Continue=false;};wait.Start();Dispatcher.PushFrame(frame);
 if(box.Text!="prefix "+chosen.Title+" suffix")throw new Exception("Edit paste failed: "+box.Text+" / "+status.Text);
 Assert(history[0]==chosen&&history.Count==4&&history[0].Pin);
 history.Clear();LoadHistory();Assert(history[0].Id==chosen.Id&&history[0].Pin);
 OpenQuick(IntPtr.Zero);Assert(quick[0].Id==chosen.Id);ReleaseQuick(-50000,-50000);
 }
 Assert(!File.ReadAllText(prefs).Contains("<Font>")&&!File.ReadAllText(prefs).Contains("<Size>"));o.Limit=1;Trim();Assert(history.Count==2);foreach(var c in history.ToArray())RemoveEntry(c);
 Opacity=0;ShowInTaskbar=false;ShowActivated=false;Show();Assert(IsVisible);Close();Assert(!IsVisible&&new WindowInteropHelper(this).Handle!=IntPtr.Zero);File.Delete(prefs);Directory.Delete(Dir);File.WriteAllText(log,"Window affinity main="+protection+" quick="+quickProtection+" verified="+verified+"\nPASS: quick menu recovery, stale open rejection, session/display/resume reset, independent tray dispatcher, native tray menus, anchored filters in both languages and themes, calendar selection, Persian and Gregorian dates, boundaries, multiple filters, privacy flags, legacy data, clipboard formats, duplicate, encrypted reload, pins, search, trim, UI, quick menu hit test, key derivation and tamper detection, legacy font ignored, fixed fonts and size, mixed RTL/LTR, thumbnail, stable hover, title bar colors, 400 entries across 14 pages, 10000 item archive search and pins, 20-item square popup, background thumbnail, 15 WAVs, custom WAV selection and reload, wheel and release to last entry, cancel, shell continuity, Dastkhat loaded, theme switch, contacts, close-to-tray, scrolled release to native edit, pinned first on reopen and reload");
 }
 [STAThread] static int Main(string[] args){
#if ICON_BUILD
 if(args.Contains("--export-icon")){ExportIcon();return 0;}
#endif
 test=args.Contains("--test");try{
 if(test)Dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
 if(args.Length==2&&args[0]=="--updated"){
 int pid;if(int.TryParse(args[1],out pid))try{using(var old=System.Diagnostics.Process.GetProcessById(pid))old.WaitForExit(10000);}catch(ArgumentException){}
 }
 bool first;mutex=new Mutex(true,test?Guid.NewGuid().ToString():"Local\\NavaClipDesktop",out first);if(!first){MessageBox.Show("Exit ClipTrail or ClipRewind from the system tray first.\nابتدا نسخهٔ باز ClipTrail یا ClipRewind را از کنار ساعت ببندید.");return 0;}
 var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
 var n=new Nava();if(test){n.Test();return 0;}
 app.DispatcherUnhandledException+=(s,e)=>{n.Tell(e.Exception.Message);e.Handled=true;};
 if(!args.Contains("--tray"))n.Show();app.Run();GC.KeepAlive(mutex);return 0;
 }catch(OperationCanceledException){return 0;}catch(Exception e){if(test)File.WriteAllText(log,e.ToString());else MessageBox.Show(e.Message,"ClipRewind");return 1;}
 }
}
























using System;
using System.Runtime.InteropServices;
using System.Threading;
using F=System.Windows.Forms;

// Own the notification icon and menu on their own message loop. Only a chosen
// command crosses back to WPF, so history IO cannot delay a right-click.
sealed class TrayHost:IDisposable {
 [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string text);
 [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
 [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr menu);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr owner,int message,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] static extern bool EndMenu();
 [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr extra);
 const uint ReturnCommand=0x100, NoAnimation=0x4000, RightButton=2, RightAlign=8, Rtl=0x8000;
 readonly Thread loop;
 readonly Action<int> dispatch;
 F.Form owner;
 F.NotifyIcon icon;
 IntPtr menu;
 bool rtl,showing,closing;
 string[] labels,pending;
 bool pendingRtl;
 static IntPtr Build(string[] items){
 var m=CreatePopupMenu();
 if(m==IntPtr.Zero)throw new InvalidOperationException("Tray menu unavailable");
 for(int i=0;i<items.Length;i++)if(!AppendMenu(m,0,(UIntPtr)(uint)(i+1),items[i])){
 DestroyMenu(m);throw new InvalidOperationException("Tray item unavailable");}
 return m;
 }
 public static void CheckMenu(string[] items){
 var m=Build(items);
 try{if(GetMenuItemCount(m)!=4)throw new InvalidOperationException("Incomplete tray menu");}
 finally{DestroyMenu(m);}
 }
 public TrayHost(string exe,string[] items,bool rightToLeft,Action<int> send,bool showIcon=true){
 dispatch=send;Exception failure=null;
 using(var ready=new ManualResetEventSlim()){
 loop=new Thread(new ThreadStart(delegate{
 try{
 owner=new F.Form{ShowInTaskbar=false,FormBorderStyle=F.FormBorderStyle.None};
 var handle=owner.Handle;
 labels=items;rtl=rightToLeft;menu=Build(items);
 icon=new F.NotifyIcon{Text="ClipRewind",Icon=System.Drawing.Icon.ExtractAssociatedIcon(exe)};
 icon.MouseUp+=OnMouseUp;
 icon.Visible=showIcon;
 }catch(Exception e){failure=e;}
 finally{ready.Set();}
 try{if(failure==null)F.Application.Run();}
 finally{
 if(icon!=null){var graphic=icon.Icon;icon.Visible=false;icon.Dispose();if(graphic!=null)graphic.Dispose();}
 if(menu!=IntPtr.Zero)DestroyMenu(menu);
 if(owner!=null)owner.Dispose();
 }
 })){IsBackground=true,Name="ClipRewind tray"};
 loop.SetApartmentState(ApartmentState.STA);loop.Start();ready.Wait();
 }
 if(failure!=null)throw new InvalidOperationException("Tray initialization failed",failure);
 }
 void OnMouseUp(object sender,F.MouseEventArgs e){
 if(closing||showing)return;
 if(e.Button==F.MouseButtons.Left){dispatch(1);return;}
 if(e.Button!=F.MouseButtons.Right)return;
 showing=true;
 try{
 var pt=F.Cursor.Position;var hwnd=owner.Handle;
 SetForegroundWindow(hwnd);
 int command=TrackPopupMenuEx(menu,ReturnCommand|RightButton|NoAnimation|RightAlign|(rtl?Rtl:0u),pt.X,pt.Y,hwnd,IntPtr.Zero);
 PostMessage(hwnd,0,IntPtr.Zero,IntPtr.Zero);
 if(command!=0&&!closing)dispatch(command);
 }finally{
 showing=false;
 if(closing)F.Application.ExitThread();
 else if(pending!=null){var items=pending;pending=null;Replace(items,pendingRtl);}
 }
 }
 void Replace(string[] items,bool rightToLeft){
 if(showing){pending=items;pendingRtl=rightToLeft;return;}
 if(rtl==rightToLeft&&labels[1]==items[1])return;
 var next=Build(items);DestroyMenu(menu);menu=next;labels=items;rtl=rightToLeft;
 }
 public void Update(string[] items,bool rightToLeft){owner.BeginInvoke(new Action(()=>Replace(items,rightToLeft)));}
 public void Notify(string text){owner.BeginInvoke(new Action(()=>icon.ShowBalloonTip(2500,"ClipRewind",text,F.ToolTipIcon.Info)));}
 public static void CheckLoop(string exe,string[] items){
 int selected=0;
 using(var host=new TrayHost(exe,items,true,command=>selected=command,false)){
 var sent=host.owner.BeginInvoke(new Action(delegate{
 host.OnMouseUp(null,new F.MouseEventArgs(F.MouseButtons.Left,1,0,0,0));
 }));
 if(!sent.AsyncWaitHandle.WaitOne(3000))throw new TimeoutException("Tray dispatcher unavailable");
 host.owner.EndInvoke(sent);
 if(selected!=1||host.icon.Visible)throw new InvalidOperationException("Tray command failed");
 var changed=(string[])items.Clone();changed[1]="Resume capture";host.Update(changed,false);
 var read=host.owner.BeginInvoke(new Func<bool>(()=>host.labels[1]==changed[1]&&!host.rtl&&GetMenuItemCount(host.menu)==4));
 if(!read.AsyncWaitHandle.WaitOne(3000)||!(bool)host.owner.EndInvoke(read))throw new InvalidOperationException("Tray menu refresh failed");
 }
 }
 public void Dispose(){
 if(!loop.IsAlive)return;
 owner.BeginInvoke(new Action(delegate{closing=true;if(showing)EndMenu();else F.Application.ExitThread();}));
 loop.Join(1500);
 }
}

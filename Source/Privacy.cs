using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Documents;
using System.IO;
using System.Security.Cryptography;

partial class Nava {
 [DllImport("user32.dll",SetLastError=true)]
 static extern bool SetWindowDisplayAffinity(IntPtr window,uint value);
 [DllImport("user32.dll",SetLastError=true)]
 static extern bool GetWindowDisplayAffinity(IntPtr window,out uint value);
 static uint Shield(IntPtr handle){
 if(handle==IntPtr.Zero)return 0;
 foreach(uint level in new uint[]{0x11,1}){
 if(!SetWindowDisplayAffinity(handle,level))continue;
 uint actual;
 if(!GetWindowDisplayAffinity(handle,out actual))return level;
 if(actual==1||actual==0x11)return actual;
 }
 return 0;
 }
 internal static bool ProtectWindow(Window window){
 return Shield(new WindowInteropHelper(window).EnsureHandle())!=0;
 }
 void PrivacyWarning(){
 Tell(L("محافظت تصویر فعال نشد. پنجره باز نشد.","Capture protection unavailable. Window blocked."));
 }
 const string PrivateFormat="ExcludeClipboardContentFromMonitorProcessing";
 internal static void PrivateCopy(DataObject data){
 data.SetData(PrivateFormat,new MemoryStream(BitConverter.GetBytes(1)),false);
 data.SetData("CanIncludeInClipboardHistory",new MemoryStream(new byte[4]),false);
 data.SetData("CanUploadToCloudClipboard",new MemoryStream(new byte[4]),false);
 }
 // The preview stays inside the protected top-level HWND, not a separate tooltip window.
 sealed class PreviewLayer:Adorner {
 readonly Border card;readonly Point point;
 public PreviewLayer(UIElement host,Border content,Point at):base(host){
 card=content;point=at;IsHitTestVisible=false;AddVisualChild(card);}
 protected override int VisualChildrenCount{get{return 1;}}
 protected override Visual GetVisualChild(int index){return card;}
 protected override Size MeasureOverride(Size size){
 card.Measure(new Size(370,245));return AdornedElement.RenderSize;}
 protected override Size ArrangeOverride(Size size){
 var content=card.DesiredSize;
 double left=Math.Max(6,Math.Min(size.Width-content.Width-6,point.X+12));
 double top=point.Y+content.Height+16<size.Height?point.Y+12:Math.Max(6,point.Y-content.Height-10);
 card.Arrange(new Rect(new Point(left,top),content));return size;}
 }
 readonly DispatcherTimer previewDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(570)};
 PreviewLayer preview;
 AdornerLayer layer;
 FrameworkElement hoveredItem;
 void ClearPreview(){
 previewDelay.Stop();hoveredItem=null;
 if(layer!=null&&preview!=null)layer.Remove(preview);
 layer=null;preview=null;
 }
 void WatchPreview(FrameworkElement item){
 item.MouseEnter+=delegate{ClearPreview();hoveredItem=item;previewDelay.Start();};
 item.MouseLeave+=delegate{if(hoveredItem==item)ClearPreview();};
 item.Unloaded+=delegate{if(hoveredItem==item)ClearPreview();};
 item.PreviewMouseDown+=delegate{ClearPreview();};
 item.PreviewMouseWheel+=delegate{ClearPreview();};
 }
 void PreviewTick(object sender,EventArgs args){
 previewDelay.Stop();
 var item=hoveredItem;
 if(item==null||!IsActive||!item.IsMouseOver||!item.IsLoaded)return;
 var root=Content as FrameworkElement;if(root==null)return;
 layer=AdornerLayer.GetAdornerLayer(root);if(layer==null)return;
 var photo=item.Tag as Image;
 FrameworkElement content=photo==null?null:new Image{Source=photo.Source,MaxWidth=256,MaxHeight=220,Stretch=Stretch.Uniform,FlowDirection=FlowDirection.LeftToRight};
 if(content==null){
 var value=item.Tag as string;if(value==null)return;
 var text=T(value,14,ink);text.MaxWidth=335;text.MaxHeight=215;text.TextWrapping=TextWrapping.Wrap;text.FlowDirection=DirectionOf(value);content=text;
 }
 var shell=Edge(content,panel,10,12,"#6135A0");shell.SetValue(TextElement.FontFamilyProperty,FontFamily);
 preview=new PreviewLayer(root,shell,Mouse.GetPosition(root));layer.Add(preview);
 }
 void SetPreview(FrameworkElement el,Entry x){
 if(el.Tag==null)el.Tag=x.Title.Substring(0,Math.Min(400,x.Title.Length));
 WatchPreview(el);
 }
 readonly DispatcherTimer searchDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(155)};
 void PrivacyInit(){
 searchDelay.Tick+=delegate{searchDelay.Stop();if(!settings&&!about)Refresh(false,false);};
 previewDelay.Tick+=PreviewTick;Deactivated+=delegate{ClearPreview();};
 IsVisibleChanged+=delegate{if(!IsVisible)ClearPreview();};
 rollover.Tick+=delegate{if(IsVisible&&!settings&&!about&&DateTime.Today!=groupToday)Refresh(true);};
 rollover.Start();
 }
}

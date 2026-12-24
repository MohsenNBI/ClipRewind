using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Nava {
 enum Period { All,Today,Yesterday,Week,LastWeek,Month,LastMonth,Seven,Thirty,Custom }
 Period period;
 DateTime fromDay,toDay,groupToday;
 bool pinnedOnly;
 Button datesButton,typeButton,pinFilter,resetFilters;
 readonly PersianCalendar solar=new PersianCalendar();
 readonly DispatcherTimer rollover=new DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
 string PeriodName(Period value){
 return (o.English?
 new[]{"All dates","Today","Yesterday","This week","Last week","This month","Last month","Last 7 days","Last 30 days","Date range"}:
 new[]{"همهٔ تاریخ‌ها","امروز","دیروز","این هفته","هفتهٔ قبل","این ماه","ماه قبل","۷ روز اخیر","۳۰ روز اخیر","بازهٔ دلخواه"})[(int)value];
 }
 DateTime StartWeek(DateTime day){
 int first=o.English?1:6;
 return day.Date.AddDays(-(((int)day.DayOfWeek-first+7)%7));
 }
 DateTime StartMonth(DateTime day){
 return day.Date.AddDays(1-(o.English?day.Day:solar.GetDayOfMonth(day)));
 }
 void Bounds(DateTime now,out DateTime start,out DateTime end){
 start=DateTime.MinValue;end=DateTime.MaxValue;
 switch(period){
 case Period.All:return;
 case Period.Today:start=end=now;return;
 case Period.Yesterday:start=end=now.AddDays(-1);return;
 case Period.Week:start=StartWeek(now);end=start.AddDays(6);return;
 case Period.LastWeek:end=StartWeek(now).AddDays(-1);start=end.AddDays(-6);return;
 case Period.Month:start=StartMonth(now);end=StartMonth(start.AddDays(32)).AddDays(-1);return;
 case Period.LastMonth:end=StartMonth(now).AddDays(-1);start=StartMonth(end);return;
 case Period.Seven:start=now.AddDays(-6);end=now;return;
 case Period.Thirty:start=now.AddDays(-29);end=now;return;
 case Period.Custom:start=fromDay;end=toDay;return;
 }
 }
 string DayName(DateTime date,DateTime now){
 if(date==now)return PeriodName(Period.Today);
 if(date==now.AddDays(-1))return PeriodName(Period.Yesterday);
 if(date>now)return L("تاریخ دیگر","Other date");
 var week=StartWeek(now);
 if(date>=week)return PeriodName(Period.Week);
 if(date>=week.AddDays(-7))return PeriodName(Period.LastWeek);
 var month=StartMonth(now);
 if(date>=month)return PeriodName(Period.Month);
 if(date>=StartMonth(month.AddDays(-1)))return PeriodName(Period.LastMonth);
 return L("قدیمی‌تر","Earlier");
 }
 static readonly string[] months={"فروردین","اردیبهشت","خرداد","تیر","مرداد","شهریور","مهر","آبان","آذر","دی","بهمن","اسفند"};
 static readonly string[] days={"یکشنبه","دوشنبه","سه‌شنبه","چهارشنبه","پنجشنبه","جمعه","شنبه"};
 string LongDate(DateTime day){
 if(o.English||day<solar.MinSupportedDateTime)return day.ToString("dddd, d MMM yyyy",CultureInfo.InvariantCulture);
 return days[(int)day.DayOfWeek]+"، "+Num(solar.GetDayOfMonth(day))+" "+months[solar.GetMonth(day)-1]+" "+Num(solar.GetYear(day));
 }
 string DateText(DateTime day){
 if(o.English)return day.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture);
 return Num(String.Format(CultureInfo.InvariantCulture,"{0:0000}/{1:00}/{2:00}",solar.GetYear(day),solar.GetMonth(day),solar.GetDayOfMonth(day)));
 }
 bool TryDay(string text,out DateTime day){
 day=DateTime.MinValue;
 var parts=Fold(text.Trim()).Replace('-','/').Split('/');
 int year,month,d;
 if(parts.Length!=3||parts[0].Length!=4||!int.TryParse(parts[0],out year)||!int.TryParse(parts[1],out month)||!int.TryParse(parts[2],out d))return false;
 try{day=o.English?new DateTime(year,month,d):solar.ToDateTime(year,month,d,0,0,0,0);return true;}
 catch(ArgumentOutOfRangeException){return false;}
 }
 static string Fold(string text){
 return text.Replace('ي','ی').Replace('ك','ک').Replace('ى','ی').Replace('\u200c',' ')
 .Replace('۰','0').Replace('۱','1').Replace('۲','2').Replace('۳','3').Replace('۴','4').Replace('۵','5').Replace('۶','6').Replace('۷','7').Replace('۸','8').Replace('۹','9')
 .Replace('٠','0').Replace('١','1').Replace('٢','2').Replace('٣','3').Replace('٤','4').Replace('٥','5').Replace('٦','6').Replace('٧','7').Replace('٨','8').Replace('٩','9');
 }
 sealed class DayGroup { public DateTime Day;public int Count; }
 sealed class ClipRow { public Entry Clip;public DayGroup Heading; }
 const int PageSize=30;
 int pageIndex;
 StackPanel pager;
 Button newer,older;
 TextBlock pageNumber;
 void AddPager(DockPanel main){
 pager=Row();pager.HorizontalAlignment=HorizontalAlignment.Center;pager.Margin=new Thickness(0,8,0,0);
 newer=Btn(L("جدیدتر","Newer"),()=>MovePage(-1),"#1B1924",accent);
 older=Btn(L("قدیمی‌تر","Older"),()=>MovePage(1),"#1B1924",accent);
 pageNumber=T("",13,muted,true);pageNumber.TextAlignment=TextAlignment.Center;
 pageNumber.Margin=new Thickness(15,0,15,0);
 foreach(var b in new[]{newer,older}){b.Padding=new Thickness(13,4,13,4);b.FontSize=13;}
 pager.Children.Add(newer);pager.Children.Add(pageNumber);pager.Children.Add(older);
 Attach(main,pager,Dock.Bottom);
 }
 int LastPage{get{return Math.Max(0,(matches.Count-1)/PageSize);}}
 void UpdatePager(){
 pager.Visibility=LastPage==0?Visibility.Collapsed:Visibility.Visible;
 newer.IsEnabled=pageIndex>0;older.IsEnabled=pageIndex<LastPage;
 newer.Opacity=newer.IsEnabled?1:.4;older.Opacity=older.IsEnabled?1:.4;
 pageNumber.Text=L("صفحهٔ ","Page ")+Num(pageIndex+1)+L(" از "," of ")+Num(LastPage+1);
 }
 void MovePage(int delta){
 if(pageIndex+delta<0||pageIndex+delta>LastPage)return;
 ClearPreview();pageIndex+=delta;
 historyView.ItemsSource=PageRows();UpdatePager();
 var sv=FindScroll(historyView);if(sv!=null)sv.ScrollToTop();
 }
 List<ClipRow> MakeTimeline(DateTime today,string text){
 groupToday=today;
 DateTime start,end;Bounds(today,out start,out end);
 var words=Fold(text).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
 // No filter: index the ordered history directly, without copying the archive.
 if(filter==-1&&!pinnedOnly&&period==Period.All&&words.Length==0)matches=history;
 else{
 matches=new List<Entry>();
 foreach(var entry in history){
 if(!Fits(entry,filter)||(pinnedOnly&&!entry.Pin))continue;
 if(period!=Period.All){
 var date=entry.Time.ToLocalTime().Date;
 if(date<start||date>end)continue;
 }
 if(words.Length>0){
 string title=entry.SearchTitle??(entry.SearchTitle=Fold(entry.Title));
 bool include=true;foreach(var word in words)if(title.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0){include=false;break;}
 if(!include)continue;
 }
 matches.Add(entry);
 }
 }
 pageIndex=Math.Min(pageIndex,LastPage);
 return PageRows();
 }
 List<ClipRow> PageRows(){
 var list=new List<ClipRow>(PageSize);
 DayGroup current=null;
 int stop=Math.Min(matches.Count,(pageIndex+1)*PageSize);
 for(int i=pageIndex*PageSize;i<stop;i++){
 var entry=matches[i];var date=entry.Time.ToLocalTime().Date;
 var row=new ClipRow{Clip=entry};
 if(current==null||current.Day!=date){current=new DayGroup{Day=date};row.Heading=current;}
 current.Count++;list.Add(row);
 }
 return list;
 }
 string ClipCount(int total){return Num(total)+L(" مورد",total==1?" clip":" clips");}
 Border DatedRow(ClipRow item){
 var row=HistoryRow(item.Clip);if(item.Heading==null)return row;
 var head=item.Heading;
 var line=new DockPanel{LastChildFill=true,Margin=new Thickness(12,0,12,0)};
 var name=T(DayName(head.Day,groupToday),14,accent,true);
 var dot=Box(null,accent,0,4);dot.Width=dot.Height=6;dot.VerticalAlignment=VerticalAlignment.Center;
 dot.Margin=new Thickness(0,0,9,0);Attach(line,dot,Dock.Left);
 Attach(line,name,Dock.Left);
 var amount=T(ClipCount(head.Count),12,muted);Attach(line,amount,Dock.Right);
 var calendar=T(LongDate(head.Day),13,muted);calendar.Margin=new Thickness(12,0,8,0);line.Children.Add(calendar);
 var header=Box(line,"#151021",0,9);header.Height=34;
 var stack=new StackPanel();stack.Children.Add(header);stack.Children.Add(row);
 return Box(stack,"Transparent",0,0);
 }
 void SetChip(Button b,string glyph,string label,bool active,bool arrow){
 var line=Row();line.Children.Add(G(glyph,active?accent:muted,14));
 var txt=T(label,13,active?accent:ink,true);txt.Margin=new Thickness(7,0,arrow?7:0,0);line.Children.Add(txt);
 if(arrow)line.Children.Add(G(flyoutAnchor==b?"\uE70E":"\uE70D",active?accent:muted,10));
 b.Content=line;b.Background=B(active?"#25183B":"#1B1924");
 b.Padding=new Thickness(10,4,10,4);b.Margin=new Thickness(0,0,6,0);b.Height=32;
 System.Windows.Automation.AutomationProperties.SetName(b,label);
 }
 void UpdateFilters(){
 if(datesButton==null)return;
 SetChip(datesButton,"\uE787",PeriodName(period),period!=Period.All||flyoutAnchor==datesButton,true);
 datesButton.ToolTip=period==Period.Custom?DateText(fromDay)+" – "+DateText(toDay):PeriodName(period);
 SetChip(typeButton,Glyph(filter<0||filter==4?-1:filter),filter<0||filter==4?L("همهٔ انواع","All types"):Kind(filter),(filter>=0&&filter!=4)||flyoutAnchor==typeButton,true);
 SetChip(pinFilter,"\uE718",L("سنجاق","Pinned"),filter==4||pinnedOnly,false);
 resetFilters.Visibility=period!=Period.All||pinnedOnly||filter!=-1?Visibility.Visible:Visibility.Collapsed;
 }
 void ResetFilters(){
 period=Period.All;pinnedOnly=false;filter=-1;Page();
 }
 void AddFilters(DockPanel main){
 var line=new DockPanel{Margin=new Thickness(0,0,0,11)};
 count=T("",13,muted);Attach(line,count,Dock.Right);
 var buttons=Row();
 datesButton=Btn("",DatesMenu);typeButton=Btn("",TypesMenu);
 pinFilter=Btn("",delegate{if(filter==4){filter=-1;pinnedOnly=false;Page();}else{pinnedOnly=!pinnedOnly;Refresh();}});
 resetFilters=Symbol("\uE711",L("حذف فیلترها","Clear filters"),ResetFilters,accent);
 resetFilters.Padding=new Thickness(5);resetFilters.FontSize=13;
 buttons.Children.Add(datesButton);buttons.Children.Add(typeButton);buttons.Children.Add(pinFilter);buttons.Children.Add(resetFilters);
 line.Children.Add(buttons);Attach(main,line,Dock.Top);
 }
 Grid timelineSurface;
 Border flyout;
 Button flyoutAnchor;
 readonly List<Button> filterChoices=new List<Button>();
 void CloseFilters(bool focus=false){
 if(flyout==null)return;
 var anchor=flyoutAnchor;
 timelineSurface.Children.Remove(flyout);flyout= null;flyoutAnchor=null;
 filterChoices.Clear();
 UpdateFilters();
 if(focus&&anchor.IsLoaded)anchor.Focus();
 }
 void SetupFilterEvents(){
 PreviewMouseDown+=(s,e)=>{
 if(flyout==null||flyout.IsMouseOver||flyoutAnchor.IsMouseOver)return;
 // Dismissing a menu must not activate the copy/delete controls underneath.
 if(timelineSurface.IsMouseOver)e.Handled=true;
 CloseFilters();
 };
 PreviewKeyDown+=(s,e)=>{
 if(flyout==null)return;
 if(e.Key==Key.Escape){CloseFilters(true);e.Handled=true;return;}
 if(e.Key==Key.Tab||e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){CloseFilters(true);return;}
 int pos=filterChoices.FindIndex(c=>c.IsKeyboardFocused);
 int cols=flyoutAnchor==datesButton?2:1;
 if(e.Key==Key.Up||e.Key==Key.Down||e.Key==Key.Left||e.Key==Key.Right){
 int delta=(e.Key==Key.Up?-cols:e.Key==Key.Down?cols:(e.Key==Key.Right?1:-1)*(o.English?1:-1));
 filterChoices[(pos+delta+filterChoices.Count)%filterChoices.Count].Focus();e.Handled=true;
 }};
 Deactivated+=delegate{CloseFilters();};
 IsVisibleChanged+=delegate{if(!IsVisible)CloseFilters();};
 }
 void PlaceFilters(){
 if(flyout==null||timelineSurface.ActualWidth<=0)return;
 // Both controls share a logical origin at the leading edge in either language.
 var pt=flyoutAnchor.TranslatePoint(new Point(0,0),timelineSurface);
 double x=Math.Max(0,Math.Min(pt.X,timelineSurface.ActualWidth-flyout.Width));
 flyout.Margin=new Thickness(x,0,0,0);
 }
 void ChoiceMenu(Button anchor,string[] labels,int selected,Action<int> choose){
 bool same=flyoutAnchor==anchor;
 CloseFilters();ClearPreview();
 if(same)return;
 bool date=anchor==datesButton;
 flyoutAnchor=anchor;
 var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=date?2:1};
 int[] order=date?new[]{0,9,1,2,3,4,5,6,7,8}:new[]{0,1,2,3,4};
 Button initial=null;
 foreach(int i in order){
 int index=i;bool active=i==selected;
 var line=new DockPanel();
 string glyph=date?(i==9?"\uE8BF":i==0?"\uE787":i<=2?"\uE823":i<=4?"\uE8C0":i<=6?"\uE787":"\uE81C"):Glyph(i-1);
 var icon=G(glyph,active?accent:muted,15);icon.Margin=new Thickness(1,0,9,0);Attach(line,icon,Dock.Left);
 if(active)Attach(line,G("\uE73E",accent,13),Dock.Right);
 var label=T(labels[i],14,active?accent:ink,active);line.Children.Add(label);
 var option=Btn("",delegate{CloseFilters(true);choose(index);},active?"#25183B":"Transparent",ink);
 option.Content=line;option.Padding=new Thickness(9,0,9,0);option.Height=32;option.Margin=new Thickness(2);
 option.HorizontalContentAlignment=HorizontalAlignment.Stretch;
 System.Windows.Automation.AutomationProperties.SetName(option,labels[i]);
 grid.Children.Add(option);filterChoices.Add(option);if(active)initial=option;
 }
 var scroll=new ScrollViewer{Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 flyout=Edge(scroll,o.Light?"#FFFFFF":"#17161F",6,14,o.Light?"#D7CCE9":"#46385E");
 flyout.Width=date?333:198;
 flyout.HorizontalAlignment=HorizontalAlignment.Left;flyout.VerticalAlignment=VerticalAlignment.Top;
 flyout.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=14,ShadowDepth=4,Direction=270,Color=Colors.Black,Opacity=o.Light?.14:.46};
 timelineSurface.Children.Add(flyout);PlaceFilters();
 UpdateFilters();anchor.Background=B("#25183B");
 if(initial!=null&&!test)initial.Focus();
 }
 void TypesMenu(){
 ChoiceMenu(typeButton,new[]{L("همهٔ انواع","All types"),Kind(0),Kind(1),Kind(2),Kind(3)},filter==4?0:filter+1,i=>{
 if(filter==4)pinnedOnly=true;
 filter=i-1;Page();});
 }
 void DatesMenu(){
 var options=(Period[])Enum.GetValues(typeof(Period));
 ChoiceMenu(datesButton,options.Select(PeriodName).ToArray(),(int)period,i=>{
 if(options[i]==Period.Custom){if(!ChooseRange())return;}
 period=options[i];Refresh();});
 }
 bool ChooseRange(){
 var panelBody=new StackPanel{Margin=new Thickness(20)};
 var frame=new Border{Child=panelBody,Background=B(bg),FlowDirection=FlowDirection,UseLayoutRounding=true};
 var scroll=new ScrollViewer{Content=frame,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 var window=new Window{MaxHeight=SystemParameters.WorkArea.Height-8,Owner=this,Title=L("بازهٔ تاریخ","Date range"),WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,Width=390,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=B(bg),FontFamily=FontFamily,Content=scroll,FlowDirection=FlowDirection.LeftToRight};
 panelBody.Children.Add(T(L("بازهٔ تاریخ شمسی","Date range"),19,ink,true));
 var hint=T(L("سال / ماه / روز  •  برای یک روز، تاریخ پایان را خالی بگذارید.","YYYY/MM/DD  •  Leave the end blank for one day."),13,muted);hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,6,0,10);panelBody.Children.Add(hint);
 var edit=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
 var first=DateInput(period==Period.Custom?fromDay:DateTime.Today);
 var last=DateInput(period==Period.Custom?toDay:DateTime.Today);
 if(period!=Period.Custom||fromDay==toDay)last.Clear();
 foreach(var box in new[]{first,last}){
 var col=new StackPanel{Margin=new Thickness(3)};
 col.Children.Add(T(box==first?L("از","From"):L("تا","Through"),14,ink));
 col.Children.Add(box);edit.Children.Add(col);}
 panelBody.Children.Add(edit);
 AddCalendar(panelBody,first,last);
 var error=T("",13,"#FFA2B2");error.Margin=new Thickness(0,6,0,6);error.TextWrapping=TextWrapping.Wrap;panelBody.Children.Add(error);
 var actions=Row();var apply=Btn(L("اعمال فیلتر","Apply"),delegate{
 DateTime a,b;
 if(!TryDay(first.Text,out a)||!TryDay(String.IsNullOrWhiteSpace(last.Text)?first.Text:last.Text,out b)||b<a||a.Year<1000||b.Year>9998){
 error.Text=L("تاریخ‌ها و ترتیب شروع و پایان را بررسی کنید.","Check the dates and their order.");return;}
 fromDay=a;toDay=b;window.DialogResult=true;
 },"#6821E8","#FFFFFF");apply.IsDefault=true;
 actions.Children.Add(apply);var cancel=Btn(L("انصراف","Cancel"),delegate{window.DialogResult=false;});cancel.IsCancel=true;actions.Children.Add(cancel);panelBody.Children.Add(actions);
 window.Loaded+=delegate{first.Focus();first.SelectAll();};
 if(test){window.Opacity=0;window.ShowActivated=false;
 window.Loaded+=delegate{
 Dispatcher.BeginInvoke(new Action(delegate{
 try{
 var grid=(System.Windows.Controls.Primitives.UniformGrid)panelBody.Children[5];
 var day=grid.Children.OfType<Button>().First();
 var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)frame.ActualWidth,(int)frame.ActualHeight,96,96,PixelFormats.Pbgra32);
 frame.UpdateLayout();image.Render(frame);
 var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
 using(var f=System.IO.File.Create("calendar.png"))png.Save(f);
 day.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 grid.Children.OfType<Button>().ElementAt(6).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 DateTime rangeEnd;Assert(TryDay(last.Text,out rangeEnd)&&rangeEnd==StartMonth(DateTime.Today).AddDays(6));
 last.Clear();apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }finally{if(window.IsVisible)window.DialogResult=false;}
 }));};}
 if(!ProtectWindow(window)){window.Close();PrivacyWarning();return false;}
 return window.ShowDialog()==true;
 }
 void AddCalendar(StackPanel parent,TextBox first,TextBox last){
 var start=StartMonth(period==Period.Custom?fromDay:DateTime.Today);
 var target=first;
 var nav=new DockPanel{Margin=new Thickness(0,9,0,5)};
 var title=T("",15,ink,true);title.HorizontalAlignment=HorizontalAlignment.Center;
 var labels=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Rows=1};
 var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Rows=6};
 foreach(var name in o.English?new[]{"Mo","Tu","We","Th","Fr","Sa","Su"}:new[]{"ش","ی","د","س","چ","پ","ج"}){
 var label=T(name,13,muted);label.HorizontalAlignment=HorizontalAlignment.Center;labels.Children.Add(label);}
 parent.Children.Add(nav);parent.Children.Add(labels);parent.Children.Add(grid);
 Action draw=null;
 var prev=Symbol(o.English?"\uE76B":"\uE76C",L("ماه قبل","Previous month"),delegate{if(start.Year>1000){start=StartMonth(start.AddDays(-1));draw();}},accent);
 var next=Symbol(o.English?"\uE76C":"\uE76B",L("ماه بعد","Next month"),delegate{if(start.Year<9998){start=StartMonth(start.AddDays(32));draw();}},accent);
 prev.FlowDirection=next.FlowDirection=FlowDirection.LeftToRight;
 prev.Padding=next.Padding=new Thickness(9,5,9,5);Attach(nav,prev,Dock.Left);Attach(nav,next,Dock.Right);nav.Children.Add(title);
 draw=delegate{
 first.BorderBrush=B(target==first?accent:"#272630");last.BorderBrush=B(target==last?accent:"#272630");
 title.Text=o.English?start.ToString("MMMM yyyy",CultureInfo.InvariantCulture):months[solar.GetMonth(start)-1]+" "+Num(solar.GetYear(start));
 grid.Children.Clear();int offset=(start-StartWeek(start)).Days;
 int length=o.English?DateTime.DaysInMonth(start.Year,start.Month):solar.GetDaysInMonth(solar.GetYear(start),solar.GetMonth(start));
 DateTime a,b;bool hasA=TryDay(first.Text,out a),hasB=TryDay(last.Text,out b);
 for(int i=0;i<42;i++){
 if(i<offset||i>=length+offset){grid.Children.Add(new Border());continue;}
 var date=start.AddDays(i-offset);bool selected=(hasA&&a==date)||(hasB&&b==date);
 bool middle=hasA&&hasB&&a<date&&date<b;
 var cell=Btn(Num(i-offset+1),delegate{
 if(target==first){first.Text=DateText(date);last.Clear();target=last;}
 else{if(hasA&&date<a){last.Text=DateText(a);first.Text=DateText(date);}else last.Text=DateText(date);target=first;}
 draw();
 },selected?"#6821E8":middle?"#25183B":"Transparent",selected?"#FFFFFF":date==DateTime.Today?accent:ink);
 cell.FontSize=14;cell.Padding=new Thickness(1);cell.Margin=new Thickness(1);cell.Height=29;
 System.Windows.Automation.AutomationProperties.SetName(cell,LongDate(date));
 grid.Children.Add(cell);
 }
 };
 foreach(var input in new[]{first,last}){
 input.GotKeyboardFocus+=delegate{target=input;DateTime value;if(TryDay(input.Text,out value)&&value.Year>=1000&&value.Year<=9998)start=StartMonth(value);draw();input.SelectAll();};
 input.TextChanged+=delegate{DateTime value;if(TryDay(input.Text,out value)&&value.Year>=1000&&value.Year<=9998)start=StartMonth(value);draw();};
 }
 draw();
 }
 TextBox DateInput(DateTime value){
 return new TextBox{Text=DateText(value),FontFamily=FontFamily,FontSize=16,MaxLength=10,Foreground=B(ink),Background=B(panel),CaretBrush=B(ink),BorderBrush=B("#272630"),Padding=new Thickness(8),FlowDirection=FlowDirection.LeftToRight,TextAlignment=TextAlignment.Center};
 }
}


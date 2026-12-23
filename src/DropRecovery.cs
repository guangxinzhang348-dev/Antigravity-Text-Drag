using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace AntigravityTextDrag {
 // An opt-in, local, pointer-only detector. No global input hooks, keystroke
 // logging or clipboard polling. Source text is read only on a candidate drag
 // over the verified Antigravity composer. Nothing is persisted.
 sealed class DropRecovery : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct POINT { public int X,Y; public POINT(Point p){X=p.X;Y=p.Y;} }
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int v);
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
  public static void ConfigureDpi(){try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}catch{}try{SetProcessDPIAware();}catch{}}
  static bool Left(){return (GetAsyncKeyState(1)&0x8000)!=0;}
  static bool Modifier(){return (GetAsyncKeyState(0x10)&0x8000)!=0||(GetAsyncKeyState(0x11)&0x8000)!=0||(GetAsyncKeyState(0x12)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0;}
  static IntPtr Root(Point p){var h=WindowFromPoint(new POINT(p));return h==IntPtr.Zero?IntPtr.Zero:GetAncestor(h,2);}
  static IntPtr RootWindow(IntPtr h){return h==IntPtr.Zero?IntPtr.Zero:GetAncestor(h,2);}
  static uint Pid(IntPtr h){uint p=0;if(h!=IntPtr.Zero)GetWindowThreadProcessId(h,out p);return p;}
  static string Installed {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","antigravity","Antigravity.exe");}}
  static bool IsTarget(IntPtr h){
   try{uint id=Pid(h);if(id==0)return false;using(var p=Process.GetProcessById((int)id))return String.Equals(p.MainModule.FileName,Installed,StringComparison.OrdinalIgnoreCase);}
   catch{return false;}
  }
  static bool Inside(System.Windows.Rect r,Point p){return !r.IsEmpty&&r.Contains(p.X,p.Y);}
  static bool Same(AutomationElement a,AutomationElement b){try{return a!=null&&b!=null&&Automation.Compare(a,b);}catch{return false;}}
  static string Canon(string s){return (s??"").Replace("\r\n","\n").Replace("\r","\n");}
  internal static bool Eligible(string before,string after,string selected,bool same,bool noSelection,bool normal){
   return same&&noSelection&&normal&&!String.IsNullOrWhiteSpace(selected)&&selected.Length<=Payload.Limit&&before!=null&&after!=null&&String.Equals(Canon(before),Canon(after),StringComparison.Ordinal);
  }
  internal static string Append(string draft,string selected){return (draft??"")+(selected??"");}

  sealed class Target {
   public IntPtr Window; public AutomationElement Element; public string Value; public bool NoSelection;
  }
  sealed class Candidate {public Target Baseline;public string Selected;public DateTime Captured;}
  readonly Form owner; readonly Action<string,string> offer; readonly Action<string> notice;
  readonly System.Windows.Forms.Timer timer;
  bool enable=true, wasDown, busy, disposed, recovering;
  int epoch; Point origin; IntPtr source; DateTime began,nextScan; Candidate candidate;
  public bool Enabled {get{return enable;}set{enable=value;Reset(); if(value)wasDown=Left();}}
  public DropRecovery(Form f,Action<string,string> showFallback,Action<string> alert){
   owner=f;offer=showFallback;notice=alert;wasDown=Left();
   timer=new System.Windows.Forms.Timer(){Interval=35};timer.Tick+=(s,e)=>{try{Tick();}catch{recovering=false;Reset();wasDown=Left();}};timer.Start();
  }
  void Reset(){epoch++;source=IntPtr.Zero;candidate=null;nextScan=DateTime.MinValue;}
  public void Dispose(){disposed=true;Reset();timer.Stop();timer.Dispose();}
  void Later(Action action){if(disposed||owner.IsDisposed)return;try{owner.BeginInvoke(action);}catch{}}
  void Tick(){
   if(disposed||!enable)return;
   bool down=Left();Point now=Cursor.Position;
   if(recovering){if(down){Reset();recovering=false;}wasDown=down;return;}
   if(down&&!wasDown){
    Reset();origin=now;source=Root(now);began=DateTime.UtcNow;
    if(source==IntPtr.Zero||Pid(source)==(uint)Process.GetCurrentProcess().Id||IsTarget(source)||Modifier())source=IntPtr.Zero;
   }
   if(down&&source!=IntPtr.Zero){
    if(Modifier()||DateTime.UtcNow-began>TimeSpan.FromSeconds(20)){Reset();}
    else if(candidate==null&&!busy&&DateTime.UtcNow>=nextScan&&(Math.Abs(now.X-origin.X)>8||Math.Abs(now.Y-origin.Y)>8)){
     IntPtr target=Root(now);
     // No selection read before the pointer has actually reached Antigravity.
     if(target!=IntPtr.Zero&&target!=source&&IsTarget(target)){
      var start=origin;var src=source;var hit=now;int token=epoch;
      busy=true;nextScan=DateTime.UtcNow.AddMilliseconds(100);
      Task.Factory.StartNew(()=>Capture(src,start,target,hit)).ContinueWith(task=>Later(()=>{
       busy=false;if(epoch!=token||!Left()||!enable)return;
       if(task.Status==TaskStatus.RanToCompletion&&task.Result!=null)candidate=task.Result;
      }));
     }
    }
   }
   if(!down&&wasDown){
    var c=candidate;int token=epoch;candidate=null;source=IntPtr.Zero;
    if(c!=null&&!Modifier()&&Root(now)==c.Baseline.Window&&Inside(c.Baseline.Element.Current.BoundingRectangle,now)&&DateTime.UtcNow-c.Captured<TimeSpan.FromSeconds(20)){
     recovering=true;var released=now;
     Task.Factory.StartNew(()=>VerifyFailure(c,released)).ContinueWith(task=>Later(()=>{
      if(epoch!=token||!enable||Left()||!recovering){recovering=false;return;}
      try{if(task.Status==TaskStatus.RanToCompletion&&task.Result!=null)Apply(c,task.Result,released);}catch{}finally{recovering=false;Reset();}
     }));
    }else Reset();
   }
   wasDown=down;
  }
  static Target FindTarget(IntPtr hwnd,Point point,bool requireInside=true){
   try{
    if(!IsTarget(hwnd)||Root(point)!=hwnd)return null;
    var win=AutomationElement.FromHandle(hwnd);
    var cond=new AndCondition(new PropertyCondition(AutomationElement.NameProperty,"Message input"),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));
    var found=win.FindAll(TreeScope.Descendants,cond);
    AutomationElement match=null;
    foreach(AutomationElement el in found){
     var i=el.Current;if(i.IsOffscreen||i.IsPassword||!i.IsEnabled||(requireInside&&!Inside(i.BoundingRectangle,point)))continue;
     if(match!=null)return null;match=el;
    }
    if(match==null)return null;
    object v,t;
    if(!match.TryGetCurrentPattern(ValuePattern.Pattern,out v)||!match.TryGetCurrentPattern(TextPattern.Pattern,out t))return null;
    var value=((ValuePattern)v).Current;
    if(value.IsReadOnly||value.Value==null||value.Value.Length>Payload.Limit)return null;
    var ranges=((TextPattern)t).GetSelection();
    bool noSel=ranges!=null&&ranges.Length<=1;
    if(noSel&&ranges.Length==1)noSel=String.IsNullOrEmpty(ranges[0].GetText(1));
    return new Target(){Window=hwnd,Element=match,Value=value.Value,NoSelection=noSel};
   }catch{return null;}
  }
  static string SelectionAt(IntPtr hwnd,Point pt){
   try{
    if(Root(pt)!=hwnd)return null;
    var el=AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y));
    for(int n=0;n<10&&el!=null;n++){
     var props=el.Current;if(props.IsPassword)return null;
     if(props.ControlType==ControlType.Window)break;
     object o;
     if(el.TryGetCurrentPattern(TextPattern.Pattern,out o)){
      var ranges=((TextPattern)o).GetSelection();
      if(ranges!=null&&ranges.Length==1){
       var range=ranges[0];bool originInside=false;
       foreach(var rect in range.GetBoundingRectangles())if(Inside(rect,pt)){originInside=true;break;}
       if(originInside){string s=range.GetText(Payload.Limit+1);if(!String.IsNullOrWhiteSpace(s)&&s.Length<=Payload.Limit)return s;return null;}
      }
     }
     el=TreeWalker.ControlViewWalker.GetParent(el);
    }
   }catch{}
   return null;
  }
  static Candidate Capture(IntPtr src,Point start,IntPtr dest,Point hit){
   try{
    if(!Left()||Modifier()||Root(hit)!=dest)return null;
    var b=FindTarget(dest,hit,false);if(b==null||!b.NoSelection)return null;
    string s=SelectionAt(src,start);
    if(s==null||!Left()||Modifier())return null;
    return new Candidate(){Baseline=b,Selected=s,Captured=DateTime.UtcNow};
   }catch{return null;}
  }
  static Target VerifyFailure(Candidate c,Point released){
   try{
    // Native drag is allowed to finish first. Any changed draft is a success/ambiguity:
    // do not write anything in either case.
    Thread.Sleep(300);
    if(Left()||Modifier()||Root(Cursor.Position)!=c.Baseline.Window)return null;
    var a=FindTarget(c.Baseline.Window,released);
    if(a==null||!Eligible(c.Baseline.Value,a.Value,c.Selected,Same(c.Baseline.Element,a.Element),a.NoSelection,true))return null;
    Thread.Sleep(120);
    var b=FindTarget(c.Baseline.Window,released);
    if(b==null||!Eligible(c.Baseline.Value,b.Value,c.Selected,Same(c.Baseline.Element,b.Element),b.NoSelection,true))return null;
    return b;
   }catch{return null;}
  }
  static bool FocusedInside(AutomationElement el){
   try{var f=AutomationElement.FocusedElement;for(int i=0;i<8&&f!=null;i++){if(Same(f,el))return true;f=TreeWalker.ControlViewWalker.GetParent(f);}return false;}catch{return false;}
  }
  void Apply(Candidate c,Target checkedTarget,Point released){
   // Last input-state check immediately before touching the composer.
   if(Left()||Modifier()||Root(Cursor.Position)!=checkedTarget.Window)return;
   var current=FindTarget(checkedTarget.Window,released);
   if(current==null||!Eligible(c.Baseline.Value,current.Value,c.Selected,Same(current.Element,checkedTarget.Element),current.NoSelection,true))return;
   var wanted=Append(current.Value,c.Selected);
   if(wanted.Length>Payload.Limit){offer(c.Selected,"文字过长，未自动插入。");return;}
   // Paste is the supported native editor input path. The UIA ValuePattern
   // exists but the installed app's contenteditable ignored SetValue in a
   // disposable test. Never issue Enter, nor paste until focus and unchanged
   // draft have both been verified again.
   System.Windows.Forms.IDataObject old=null;
   uint ownSequence=0;
   bool attempted=false;
   try{
    if(RootWindow(GetForegroundWindow())!=current.Window)SetForegroundWindow(current.Window);
    current.Element.SetFocus();
    Thread.Sleep(75);
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()){
     offer(c.Selected,"未确认输入焦点，已保留文字卡片。");return;
    }
    var focused=FindTarget(current.Window,released);
    if(focused==null||!Eligible(current.Value,focused.Value,c.Selected,Same(focused.Element,current.Element),focused.NoSelection,true))return;
    if(current.Value.Length>0)System.Windows.Forms.SendKeys.SendWait("^{END}");
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier())return;
    // Snapshot the existing clipboard object without inspecting its contents.
    old=System.Windows.Forms.Clipboard.GetDataObject();
    uint beforeClipboard=GetClipboardSequenceNumber();
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()||GetClipboardSequenceNumber()!=beforeClipboard)return;
    System.Windows.Forms.Clipboard.SetText(c.Selected,TextDataFormat.UnicodeText);
    ownSequence=GetClipboardSequenceNumber();
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier())return;
    var last=FindTarget(current.Window,released);
    if(last==null||!Eligible(current.Value,last.Value,c.Selected,Same(last.Element,current.Element),last.NoSelection,true))return;
    attempted=true;
    System.Windows.Forms.SendKeys.SendWait("^v");
    Thread.Sleep(400);
   }catch{
    if(!attempted)offer(c.Selected,"未能安全粘贴，已保留文字卡片。");
   }finally{
    if(ownSequence!=0){
     try{
      if(GetClipboardSequenceNumber()==ownSequence){
       if(old!=null)System.Windows.Forms.Clipboard.SetDataObject(old,true);
       else System.Windows.Forms.Clipboard.Clear();
      }
     }catch{notice("未能恢复先前剪贴板，请检查剪贴板。");}
    }
   }
   if(!attempted)return;

   var verify=new System.Windows.Forms.Timer(){Interval=350};
   verify.Tick+=(s,e)=>{
    verify.Stop();verify.Dispose();
    try{var after=FindTarget(current.Window,released);
     if(after!=null&&Same(after.Element,current.Element)&&(String.Equals(Canon(after.Value),Canon(wanted),StringComparison.Ordinal)||(Canon(current.Value)=="\n"&&String.Equals(Canon(after.Value),Canon(c.Selected),StringComparison.Ordinal)))){notice("已补救插入文字，未发送。");return;}
     // If the value changed unexpectedly, avoid more writing and don't duplicate.
     if(after!=null&&Same(after.Element,current.Element)&&String.Equals(Canon(after.Value),Canon(current.Value),StringComparison.Ordinal))offer(c.Selected,"原输入框未接受写入，已保留文字卡片，点击复制后粘贴。");
     else notice("无法确认补救结果，未重复插入。");
    }catch{notice("无法确认补救结果，未重复插入。");}
   };
   verify.Start();
  }
 }
}

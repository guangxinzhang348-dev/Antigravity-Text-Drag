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
 // over the verified Antigravity composer. Only bounded event codes persist.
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
   public System.Windows.Rect Bounds;
  }
  sealed class Candidate {
   public volatile Target Baseline; public volatile string Selected; public volatile bool TextSurface, PreRelease, SelectionBeforeRelease;
  }
  sealed class Verdict {
   public Target Safe; public bool Fallback; public string Code;
   public Verdict(Target safe,bool fallback,string code){Safe=safe;Fallback=fallback;Code=code;}
  }
  readonly Form owner; readonly Action<string,string> offer; readonly Action<string> notice;
  readonly System.Windows.Forms.Timer timer;
  bool enable=true, wasDown, disposed, released, applying;
  int workers,cycle; Point origin,releasePoint; IntPtr source,destination;
  DateTime began,nextScan,deadline;
  Candidate candidate,captureProgress;
  Task<Candidate> captureTask;
  Task<Verdict> verifyTask;
  public bool Enabled {get{return enable;}set{enable=value;cycle++;Reset();if(value)wasDown=Left();}}
  public DropRecovery(Form f,Action<string,string> showFallback,Action<string> alert){
   owner=f;offer=showFallback;notice=alert;wasDown=Left();
   timer=new System.Windows.Forms.Timer(){Interval=20};timer.Tick+=(s,e)=>{
    try{Tick();}catch{Trace("tick_exception");if(released&&candidate!=null&&candidate.Selected!=null)Fallback(candidate,"tick_exception");Reset();wasDown=Left();}
   };timer.Start();
  }
  void Reset(){source=IntPtr.Zero;destination=IntPtr.Zero;candidate=null;captureProgress=null;captureTask=null;verifyTask=null;released=false;nextScan=DateTime.MinValue;}
  public void Dispose(){disposed=true;Reset();timer.Stop();timer.Dispose();}
  // This log is bounded and contains only fixed event codes and timestamps.
  // No selection, draft, clipboard, file path, window title or key data.
  static void Trace(string code){
   try{
    var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AntigravityTextDrag");
    Directory.CreateDirectory(dir);var path=Path.Combine(dir,"DropRecovery.log");
    if(File.Exists(path)&&new FileInfo(path).Length>65536)File.WriteAllText(path,String.Empty);
    File.AppendAllText(path,DateTime.UtcNow.ToString("o")+" "+code+Environment.NewLine);
   }catch{}
  }
  Task<T> Work<T>(Func<T> run){
   if(Interlocked.Increment(ref workers)>2){Interlocked.Decrement(ref workers);return null;}
   return Task.Factory.StartNew(()=>{try{return run();}finally{Interlocked.Decrement(ref workers);}},CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
  }
  void StartCapture(IntPtr dest,Point hit,bool late){
   var src=source;var start=origin;
   var progress=new Candidate();captureProgress=progress;
   captureTask=Work(()=>Capture(src,start,dest,hit,late,progress));
   nextScan=DateTime.UtcNow.AddMilliseconds(120);
  }
  void Fallback(Candidate c,string code){
   Trace(code);
   if(c!=null&&!String.IsNullOrWhiteSpace(c.Selected))
    offer(c.Selected,"未能安全确认拖放，请先检查草稿，再复制或使用 TXT。");
   else if(c!=null&&c.TextSurface)
    offer(null,"未读取到原选区，请检查草稿；如需重试，Ctrl+C 后按 Ctrl+Alt+Shift+D。");
   else notice("未能确认拖放结果；请检查草稿。");
  }
  void Tick(){
   if(disposed||!enable||applying)return;
   bool down=Left();Point now=Cursor.Position;
   if(down&&!wasDown){
    if(released)Trace("interrupted_by_new_press");
    cycle++;Reset();origin=now;source=Root(now);began=DateTime.UtcNow;
    if(source==IntPtr.Zero||Pid(source)==(uint)Process.GetCurrentProcess().Id||IsTarget(source)||Modifier())source=IntPtr.Zero;
   }
   if(captureTask!=null&&captureTask.IsCompleted){
    var finished=captureTask;captureTask=null;
    if(finished.Status==TaskStatus.RanToCompletion)candidate=finished.Result;
   }
   if(released){
    if(down||Modifier()){Reset();wasDown=down;return;}
    if(verifyTask!=null&&verifyTask.IsCompleted){
     var done=verifyTask;verifyTask=null;
     var v=done.Status==TaskStatus.RanToCompletion?done.Result:null;
     applying=true;
     try{
      if(v!=null&&v.Safe!=null)Apply(candidate,v.Safe,releasePoint);
      else if(v!=null&&v.Fallback)Fallback(candidate,v.Code);
      else Trace(v==null?"verify_exception":v.Code);
     }catch{Fallback(candidate,"apply_exception");}
     finally{applying=false;Reset();}
    }else if(DateTime.UtcNow>=deadline){
     // The worker may still be in a slow accessibility provider. Never paste late.
     var partial=candidate??captureProgress;
     if(partial!=null&&partial.Baseline!=null&&partial.Baseline.Window==destination&&Inside(partial.Baseline.Bounds,releasePoint))Fallback(partial,"verification_timeout");
     else Trace("capture_timeout_no_confirmed_text");
     Reset();
    }else if(captureTask==null&&verifyTask==null){
     if(candidate!=null){
      var c=candidate;var p=releasePoint;var dest=destination;
      verifyTask=Work(()=>VerifyFailure(c,dest,p));
     }else{
      StartCapture(destination,releasePoint,true);
      if(captureTask==null){Trace("worker_limit");Reset();}
     }
    }
    wasDown=down;return;
   }
   if(down&&source!=IntPtr.Zero){
    if(Modifier()||DateTime.UtcNow-began>TimeSpan.FromSeconds(20)){Reset();}
    else if((candidate==null||String.IsNullOrWhiteSpace(candidate.Selected))&&captureTask==null&&DateTime.UtcNow>=nextScan&&(Math.Abs(now.X-origin.X)>8||Math.Abs(now.Y-origin.Y)>8)){
     var dest=Root(now);
     if(dest!=IntPtr.Zero&&dest!=source&&IsTarget(dest))StartCapture(dest,now,false);
    }
   }
   if(!down&&wasDown&&source!=IntPtr.Zero){
    var dest=Root(now);
    if(!Modifier()&&dest!=IntPtr.Zero&&dest!=source&&IsTarget(dest)&&(Math.Abs(now.X-origin.X)>8||Math.Abs(now.Y-origin.Y)>8)){
     // A release may happen before the background capture returns. Keep that
     // result alive instead of invalidating it on mouse-up.
     released=true;releasePoint=now;destination=dest;deadline=DateTime.UtcNow.AddSeconds(4);
     if(candidate!=null&&candidate.Baseline!=null&&candidate.Baseline.Window!=dest)candidate=null;
     if(candidate==null&&captureTask==null)StartCapture(dest,now,true);
     Trace("release_candidate");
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
    string full=((TextPattern)t).DocumentRange.GetText(Payload.Limit+1);
    if(value.IsReadOnly||full==null||full.Length>Payload.Limit)return null;
    var ranges=((TextPattern)t).GetSelection();
    bool noSel=ranges!=null&&ranges.Length<=1;
    if(noSel&&ranges.Length==1)noSel=String.IsNullOrEmpty(ranges[0].GetText(1));
    return new Target(){Window=hwnd,Element=match,Value=full,NoSelection=noSel,Bounds=match.Current.BoundingRectangle};
   }catch{return null;}
  }
  static string SelectionAt(IntPtr hwnd,Point pt,out bool textSurface){
   textSurface=false;
   try{
    if(Root(pt)!=hwnd)return null;
    var el=AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y));
    for(int n=0;n<10&&el!=null;n++){
     var props=el.Current;if(props.IsPassword)return null;
     if(props.ControlType==ControlType.Window)break;
     object o;
     if(el.TryGetCurrentPattern(TextPattern.Pattern,out o)){
      textSurface=true;var ranges=((TextPattern)o).GetSelection();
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
  static Candidate Capture(IntPtr src,Point start,IntPtr dest,Point hit,bool late,Candidate c){
   try{
    if(Modifier()||Root(hit)!=dest||!IsTarget(dest))return c;
    bool held=!late&&Left();
    var b=FindTarget(dest,hit,false);
    c.Baseline=b;
    c.PreRelease=held&&Left()&&b!=null&&!Modifier();
    bool textSurface;
    c.Selected=SelectionAt(src,start,out textSurface);
    c.TextSurface=textSurface;c.SelectionBeforeRelease=c.PreRelease&&Left()&&!Modifier();
    return c;
   }catch{return c;}
  }
  internal static bool SafeBeforeRelease(bool observedBeforeRelease,bool same,bool unchanged,bool noSelection){
   return observedBeforeRelease&&same&&unchanged&&noSelection;
  }
  internal static bool ShouldOfferLate(bool hasText,bool textSurface,bool alreadyPresent){return !alreadyPresent&&(hasText||textSurface);}
  static Verdict VerifyFailure(Candidate c,IntPtr destination,Point released){
   try{
    Thread.Sleep(300);
    if(Left()||Modifier())return new Verdict(null,false,"verification_interrupted");
    var a=FindTarget(destination,released);
    bool hasText=!String.IsNullOrWhiteSpace(c.Selected);
    bool wasInside=c.Baseline!=null&&c.Baseline.Window==destination&&Inside(c.Baseline.Bounds,released);
    if(a==null)return new Verdict(null,wasInside&&hasText,"target_unreadable");
    bool before=c.PreRelease&&c.Baseline!=null&&c.Baseline.Window==destination&&Same(c.Baseline.Element,a.Element);
    if(before&&!String.Equals(Canon(c.Baseline.Value),Canon(a.Value),StringComparison.Ordinal))return new Verdict(null,false,"native_draft_changed");
    if(!before){
     // A snapshot taken after mouse-up cannot prove failure. Never auto-paste.
     if(!ShouldOfferLate(hasText,c.TextSurface,hasText&&Canon(a.Value).IndexOf(Canon(c.Selected),StringComparison.Ordinal)>=0))return new Verdict(null,false,"late_capture_no_action");
     return new Verdict(null,ShouldOfferLate(hasText,c.TextSurface,false),"late_capture_manual_only");
    }
    Thread.Sleep(150);
    var b=FindTarget(destination,released);
    if(b==null||!Same(a.Element,b.Element))return new Verdict(null,hasText,"target_changed");
    if(!String.Equals(Canon(a.Value),Canon(b.Value),StringComparison.Ordinal))return new Verdict(null,false,"native_draft_changed");
    if(!hasText)return new Verdict(null,c.TextSurface,"source_selection_unavailable");
    if(!SafeBeforeRelease(before&&c.SelectionBeforeRelease,true,true,a.NoSelection&&b.NoSelection&&c.Baseline.NoSelection))return new Verdict(null,true,"selection_unsafe");
    return new Verdict(b,false,"verified_unchanged");
   }catch{return new Verdict(null,c.Selected!=null&&c.Baseline!=null&&Inside(c.Baseline.Bounds,released),"verify_exception");}
  }

  static bool FocusedInside(AutomationElement el){
   try{var f=AutomationElement.FocusedElement;for(int i=0;i<8&&f!=null;i++){if(Same(f,el))return true;f=TreeWalker.ControlViewWalker.GetParent(f);}return false;}catch{return false;}
  }
  void Apply(Candidate c,Target checkedTarget,Point released){
   // Last input-state check immediately before touching the composer.
   if(Left()||Modifier()||Root(Cursor.Position)!=checkedTarget.Window){Fallback(c,"cursor_or_input_changed");return;}
   var current=FindTarget(checkedTarget.Window,released);
   if(current==null){Fallback(c,"target_unreadable_before_paste");return;}
   if(!Eligible(c.Baseline.Value,current.Value,c.Selected,Same(current.Element,checkedTarget.Element),current.NoSelection,true)){if(String.Equals(Canon(c.Baseline.Value),Canon(current.Value),StringComparison.Ordinal))Fallback(c,"target_unsafe_before_paste");return;}
   var wanted=Append(current.Value.TrimEnd((char)10,(char)13),c.Selected);
   if(wanted.Length>Payload.Limit){Trace("draft_limit");offer(c.Selected,"文字过长，未自动插入。");return;}
   // Paste is the supported native editor input path. The UIA ValuePattern
   // exists but the installed app's contenteditable ignored SetValue in a
   // disposable test. Never issue Enter, nor paste until focus and unchanged
   // draft have both been verified again.
   System.Windows.Forms.IDataObject old=null;
   uint ownSequence=0;
   bool attempted=false;
   try{
    if(RootWindow(GetForegroundWindow())!=current.Window){Fallback(c,"focus_changed");return;}
    current.Element.SetFocus();
    Thread.Sleep(75);
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()){
     offer(c.Selected,"未确认输入焦点，已保留文字卡片。");return;
    }
    var focused=FindTarget(current.Window,released);
    if(focused==null){Fallback(c,"focused_target_unreadable");return;} if(!Eligible(current.Value,focused.Value,c.Selected,Same(focused.Element,current.Element),focused.NoSelection,true)){if(String.Equals(Canon(current.Value),Canon(focused.Value),StringComparison.Ordinal))Fallback(c,"focused_target_unsafe");return;}
    if(current.Value.TrimEnd((char)10,(char)13).Length>0)System.Windows.Forms.SendKeys.SendWait("^{END}");
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()){Fallback(c,"focus_or_input_changed");return;}
    // Snapshot the existing clipboard object without inspecting its contents.
    old=System.Windows.Forms.Clipboard.GetDataObject();
    uint beforeClipboard=GetClipboardSequenceNumber();
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()||GetClipboardSequenceNumber()!=beforeClipboard){Fallback(c,"clipboard_or_focus_changed");return;}
    System.Windows.Forms.Clipboard.SetText(c.Selected,TextDataFormat.UnicodeText);
    ownSequence=GetClipboardSequenceNumber();
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()){Fallback(c,"focus_or_input_changed");return;}
    var last=FindTarget(current.Window,released);
    if(last==null){Fallback(c,"last_target_unreadable");return;} if(!Eligible(current.Value,last.Value,c.Selected,Same(last.Element,current.Element),last.NoSelection,true)){if(String.Equals(Canon(current.Value),Canon(last.Value),StringComparison.Ordinal))Fallback(c,"last_target_unsafe");return;}
    if(RootWindow(GetForegroundWindow())!=current.Window||!FocusedInside(current.Element)||Left()||Modifier()||GetClipboardSequenceNumber()!=ownSequence){Fallback(c,"final_focus_or_clipboard_changed");return;}
    attempted=true;
    System.Windows.Forms.SendKeys.SendWait("^v");
    Thread.Sleep(400);
   }catch{
    if(!attempted)Fallback(c,"paste_setup_exception"); else Trace("paste_exception_after_attempt"); 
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
   Trace("paste_attempted_once"); int pasteCycle=cycle;

   var verify=new System.Windows.Forms.Timer(){Interval=350};
   verify.Tick+=(s,e)=>{
    verify.Stop();verify.Dispose(); if(pasteCycle!=cycle||!enable||Left()||disposed)return;
    try{var after=FindTarget(current.Window,released);
     if(after!=null&&Same(after.Element,current.Element)&&(String.Equals(Canon(after.Value).TrimEnd((char)10),Canon(wanted).TrimEnd((char)10),StringComparison.Ordinal)||(Canon(current.Value)=="\n"&&String.Equals(Canon(after.Value),Canon(c.Selected),StringComparison.Ordinal))) ){Trace("paste_confirmed");notice("已补救插入文字，未发送。");return;}
     // If the value changed unexpectedly, avoid more writing and don't duplicate.
     if(after!=null&&Same(after.Element,current.Element)&&String.Equals(Canon(after.Value),Canon(current.Value),StringComparison.Ordinal))offer(c.Selected,"原输入框未接受写入，已保留文字卡片，点击复制后粘贴。");
     else Fallback(c,"paste_result_uncertain");
    }catch{Fallback(c,"paste_result_unreadable");}
   };
   verify.Start();
  }
 }
}

using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Specialized;
using System.Diagnostics;

namespace AntigravityTextDrag {
 static class Payload {
  public const int Limit=262144;
  public static DataObject Text(string value) { var d=new DataObject(); d.SetData(DataFormats.UnicodeText,true,value); return d; }
  public static DataObject File(string path) {var d=new DataObject(); var f=new StringCollection(); f.Add(path); d.SetFileDropList(f); return d;}
  public static string SaveAttachment(string value) {
   string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AntigravityTextDrag","Attachments");
   Directory.CreateDirectory(dir);
   string path=Path.Combine(dir,"选中文字-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".txt");
   System.IO.File.WriteAllText(path,value,new UTF8Encoding(false));return path;
  }
 }
 sealed class TrayApp:Form {
  [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint vk);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
  const int WM_HOTKEY=0x312; const uint MOD_ALT=1,MOD_CONTROL=2,MOD_SHIFT=4,MOD_NOREPEAT=0x4000;
  readonly NotifyIcon tray; readonly Icon appIcon; readonly Label hint, card; readonly Button fileDrag, copy, hide;
  string selected; Point down; bool armed, fileArmed; int captureToken; bool selectionBusy; bool quitting;
  bool selHotkey,clipHotkey; DropRecovery recovery;
  public TrayApp(){
   Text="Antigravity 文字拖拽";FormBorderStyle=FormBorderStyle.FixedToolWindow;ShowInTaskbar=false;
   TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(390,180);
   BackColor=Color.FromArgb(247,249,252);Font=new Font("Microsoft YaHei UI",9f);
   hint=new Label(){Location=new Point(12,8),Size=new Size(366,32),Text="选中文字 → Ctrl+Alt+D → 拖入对话框",ForeColor=Color.FromArgb(57,73,94)};
   card=new Label(){Location=new Point(12,43),Size=new Size(366,90),BorderStyle=BorderStyle.FixedSingle,BackColor=Color.White,ForeColor=Color.FromArgb(20,48,82),Padding=new Padding(8),AutoEllipsis=true,Cursor=Cursors.Hand,Text="等待选中文字…"};
   fileDrag=new Button(){Text="拖入 TXT",Location=new Point(12,140),Size=new Size(108,30),Enabled=false,Cursor=Cursors.Hand};
   copy=new Button(){Text="复制文字",Location=new Point(129,140),Size=new Size(108,30),Enabled=false};
   hide=new Button(){Text="关闭浮窗",Location=new Point(246,140),Size=new Size(132,30)};
   Controls.AddRange(new Control[]{hint,card,fileDrag,copy,hide});
   card.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left&&selected!=null){down=e.Location;armed=true;fileArmed=false;}};
   fileDrag.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left&&selected!=null){down=e.Location;armed=true;fileArmed=true;}};
   card.MouseMove+=(s,e)=>DragMaybe(e,false,card);
   fileDrag.MouseMove+=(s,e)=>DragMaybe(e,true,fileDrag);
   card.MouseUp+=(s,e)=>armed=false; fileDrag.MouseUp+=(s,e)=>armed=false;
   hide.Click+=(s,e)=>ClearAndHide();
   copy.Click+=(s,e)=>{if(selected==null)return;try{Clipboard.SetText(selected,TextDataFormat.UnicodeText);ClearAndHide();}catch{hint.Text="剪贴板暂不可用，请重试。";}};
   appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Information; Icon=appIcon; var menu=new ContextMenuStrip(); var startupItem=new ToolStripMenuItem("开机自启（Windows 登录时）"){CheckOnClick=false}; menu.Items.Add(startupItem); Action refreshStartup=()=>{var st=Startup.GetState();startupItem.Checked=st==Startup.State.On;startupItem.Enabled=st==Startup.State.On||st==Startup.State.Off;startupItem.Text=st==Startup.State.OtherPath?"开机自启（其他安装路径）":st==Startup.State.Error?"开机自启（不可读）":"开机自启（Windows 登录时）";}; startupItem.Click+=(s,e)=>{bool desired=!startupItem.Checked; if(!Startup.SetEnabled(desired))tray.ShowBalloonTip(2500,"Antigravity 文字拖拽","未能改变开机自启设置。",ToolTipIcon.Warning); refreshStartup();};menu.Opening+=(s,e)=>refreshStartup(); refreshStartup(); var autoItem=new ToolStripMenuItem("普通文字拖放失败时自动补救"){CheckOnClick=true,Checked=true}; menu.Items.Add(autoItem); autoItem.CheckedChanged+=(s,e)=>{if(recovery!=null)recovery.Enabled=autoItem.Checked;};
   menu.Items.Add("使用剪贴板文字（Ctrl+Alt+Shift+D）",null,(s,e)=>CaptureClipboard());
   menu.Items.Add("打开保存的 TXT 文件夹",null,(s,e)=>{var d=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AntigravityTextDrag","Attachments");Directory.CreateDirectory(d);Process.Start("explorer.exe",d);});
   menu.Items.Add("退出文字拖拽助手",null,(s,e)=>{quitting=true;Close();});
   menu.Items.Insert(menu.Items.Count-1,new ToolStripMenuItem("打开拖放诊断日志",null,(s,e)=>{var p=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AntigravityTextDrag","DropRecovery.log");if(System.IO.File.Exists(p))Process.Start("notepad.exe","\""+p+"\"");else tray.ShowBalloonTip(2500,"Antigravity 文字拖拽","暂无拖放诊断记录。",ToolTipIcon.Info);}));
   tray=new NotifyIcon(){Icon=appIcon,Text="Antigravity 文字拖拽助手",Visible=true,ContextMenuStrip=menu};
   tray.DoubleClick+=(s,e)=>CaptureClipboard();
   var h=Handle; recovery=new DropRecovery(this,(value,issue)=>Display(value,issue),message=>tray.ShowBalloonTip(1600,"Antigravity 文字拖拽",message,ToolTipIcon.Info));
   selHotkey=RegisterHotKey(h,1,MOD_CONTROL|MOD_ALT|MOD_NOREPEAT,0x44);
   clipHotkey=RegisterHotKey(h,2,MOD_CONTROL|MOD_ALT|MOD_SHIFT|MOD_NOREPEAT,0x44);
   if(!selHotkey||!clipHotkey){tray.ShowBalloonTip(4500,"文字拖拽助手","快捷键发生冲突："+(!selHotkey?" Ctrl+Alt+D":"")+(!clipHotkey?" Ctrl+Alt+Shift+D":"")+"；仍可从托盘读取手动复制的文字。",ToolTipIcon.Warning);}
   FormClosing+=(s,e)=>{if(!quitting && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;ClearAndHide();}};
   FormClosed+=(s,e)=>{if(recovery!=null)recovery.Dispose();UnregisterHotKey(Handle,1);UnregisterHotKey(Handle,2);tray.Visible=false;tray.Dispose();appIcon.Dispose();Application.ExitThread();};
  }
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override void WndProc(ref Message m){
   if(m.Msg==WM_HOTKEY){if(m.WParam.ToInt32()==1)CaptureSelection();else if(m.WParam.ToInt32()==2)CaptureClipboard();return;}
   base.WndProc(ref m);
  }
  void CaptureSelection(){
   int token=++captureToken;
   selected=null; armed=false; SetEnabled(false); Hide();
   if(selectionBusy){Display(null,"正在等待原应用的文字访问，请稍后或先 Ctrl+C，再按 Ctrl+Alt+Shift+D。");return;}
   selectionBusy=true;
   var work=Task.Factory.StartNew<string>(new Func<string>(ReadSelectedText));
   work.ContinueWith(t=>{if(IsDisposed)return;try{BeginInvoke((Action)(()=>{selectionBusy=false;if(token!=captureToken)return;string v=t.Status==TaskStatus.RanToCompletion?t.Result:null;Display(v,null);}));}catch{}});
   var timer=new System.Windows.Forms.Timer(){Interval=2500};
   timer.Tick+=(s,e)=>{timer.Stop();timer.Dispose();if(token==captureToken&&selectionBusy){++captureToken;Display(null,"原应用未响应。先 Ctrl+C，再按 Ctrl+Alt+Shift+D。");}};
   timer.Start();
  }
  static string ReadSelectedText(){
   try{
    var node=AutomationElement.FocusedElement;
    if(node==null)return null;
    if(node.Current.IsPassword)return null;
    for(int i=0;i<5&&node!=null;i++){
     if(node.Current.IsPassword)return null;
     object obj;
     if(node.TryGetCurrentPattern(TextPattern.Pattern,out obj)){
      var p=(TextPattern)obj; var ranges=p.GetSelection();
      if(ranges!=null&&ranges.Length>0){
       var b=new StringBuilder();foreach(var r in ranges){string x=r.GetText(Payload.Limit+1);if(String.IsNullOrEmpty(x))continue;if(b.Length>0)b.AppendLine();b.Append(x);if(b.Length>Payload.Limit)return new string('x',Payload.Limit+1);}
       if(b.Length>0)return b.ToString();
      }
     }
     node=TreeWalker.ControlViewWalker.GetParent(node);
    }
   }catch{}
   return null;
  }
  void CaptureClipboard(){
   ++captureToken; string v=null;
   try{if(Clipboard.ContainsText(TextDataFormat.UnicodeText))v=Clipboard.GetText(TextDataFormat.UnicodeText);}catch{}
   Display(v,v==null?"没有可用的剪贴板文字。先选中并 Ctrl+C 后重试。":null);
  }
  void SetEnabled(bool on){copy.Enabled=on;fileDrag.Enabled=on;card.Cursor=on?Cursors.Hand:Cursors.Default;}
  void Display(string value,string issue){
   if(value!=null&&value.Length>Payload.Limit){value=null;issue="选中文字过长（最多 262144 字符），请分段。";}
   if(String.IsNullOrWhiteSpace(value))value=null;
   selected=value;armed=false;SetEnabled(value!=null);
   hint.Text=value==null?(issue??"当前应用没有提供选区。先 Ctrl+C，再 Ctrl+Alt+Shift+D。"):(issue??"按住下面文字卡片拖入 Antigravity；不发送。");
   card.Text=value==null?"没有抓取到选中文字。":value.Substring(0,Math.Min(value.Length,360))+(value.Length>360?"…":"");
   var m=Cursor.Position;var w=Screen.FromPoint(m).WorkingArea;
   Location=new Point(Math.Max(w.Left,Math.Min(m.X+16,w.Right-Width)),Math.Max(w.Top,Math.Min(m.Y+16,w.Bottom-Height)));
   if(!Visible)Show(); else BringToFront();
  }
  void ClearAndHide(){++captureToken;selected=null;armed=false;SetEnabled(false);card.Text="等待选中文字…";Hide();}
  void DragMaybe(MouseEventArgs e,bool asFile,Control control){
   if(!armed||fileArmed!=asFile||selected==null||e.Button!=MouseButtons.Left)return;
   Size d=SystemInformation.DragSize;
   if(Math.Abs(e.X-down.X)<d.Width/2&&Math.Abs(e.Y-down.Y)<d.Height/2)return;
   armed=false;
   var value=selected;
   try{
    DataObject payload;
    if(asFile){payload=Payload.File(Payload.SaveAttachment(value));}else{payload=Payload.Text(value);}
    var result=control.DoDragDrop(payload,DragDropEffects.Copy|DragDropEffects.Link);
    if(result!=DragDropEffects.None&&asFile)ClearAndHide();else if(result!=DragDropEffects.None)hint.Text="请确认输入框是否收到文字；若未收到，可复制后粘贴或拖入 TXT。";else hint.Text="未接受拖放。可改拖 TXT，或复制后按 Ctrl+V。";
   }catch{hint.Text="拖放未完成。可使用复制后粘贴。";}
  }
 }
 static class Program {
  [STAThread] static int Main(string[] args){ if(args.Length==1&&args[0]=="--startup-status") return (int)Startup.GetState(); if(args.Length==1&&args[0]=="--enable-startup") return Startup.SetEnabled(true)?0:20; if(args.Length==1&&args[0]=="--disable-startup") return Startup.SetEnabled(false)?0:20;
   if(args.Length==1&&args[0]=="--self-test"){ if(!Startup.SelfTest())return 16; if(DropRecovery.SafeBeforeRelease(false,true,true,true)||DropRecovery.SafeBeforeRelease(true,false,true,true)||DropRecovery.SafeBeforeRelease(true,true,false,true)||DropRecovery.SafeBeforeRelease(true,true,true,false)||!DropRecovery.SafeBeforeRelease(true,true,true,true))return 17; if(!DropRecovery.ShouldOfferLate(true,false,false)||!DropRecovery.ShouldOfferLate(false,true,false)||DropRecovery.ShouldOfferLate(true,true,true)||DropRecovery.ShouldOfferLate(false,false,false))return 18;
    string sample="测试文字："+"\r\n"+"第二行 🚀";
    var x=Payload.Text(sample);if((string)x.GetData(DataFormats.UnicodeText)!=sample)return 2;
    if(x.GetDataPresent(DataFormats.FileDrop)) return 3;
    var y=Payload.File(@"C:\mock\sample.txt");if(y.GetFileDropList().Count!=1||y.GetFileDropList()[0]!=@"C:\mock\sample.txt")return 4; if(!DropRecovery.Eligible("","",sample,true,true,true))return 5; if(DropRecovery.Eligible("old","old"+sample,sample,true,true,true))return 6; if(DropRecovery.Eligible("old","old",sample,false,true,true))return 7; if(DropRecovery.Eligible("old","old",sample,true,false,true))return 8; if(DropRecovery.Eligible("old","old",sample,true,true,false))return 9; if(DropRecovery.Append("old ",sample)!="old "+sample)return 10; if(!DropRecovery.Eligible("a\r\nb","a\nb",sample,true,true,true))return 11; if(DropRecovery.Eligible("","",null,true,true,true))return 12;
    return 0;
   }
   bool first;using(var m=new Mutex(true,"Local\\AntigravityTextDrag-1",out first)){
    if(!first)return 0;
    DropRecovery.ConfigureDpi(); Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    var f=new TrayApp(); Application.Run();f.Dispose();return 0;
   }
  }
 }
}
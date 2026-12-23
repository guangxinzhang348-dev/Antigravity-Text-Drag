using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AntigravityTextDrag {
 // Per-user startup; no scheduled task, service, elevation, or unrelated registry writes.
 internal static class Startup {
  const string KeyPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
  const string ValueName="AntigravityTextDrag";
  internal enum State { Off=1, On=0, OtherPath=2, Error=3 }
  internal static string Command(string executable) { return "\"" + Path.GetFullPath(executable) + "\""; }
  static string OwnCommand { get { return Command(System.Windows.Forms.Application.ExecutablePath); } }
  internal static State Classify(object value,string executable) {
   if(value==null)return State.Off;
   var raw=value as string;
   return raw!=null && String.Equals(raw,Command(executable),StringComparison.OrdinalIgnoreCase)?State.On:State.OtherPath;
  }
  internal static State GetState(){
   try{using(var key=Registry.CurrentUser.OpenSubKey(KeyPath,false)){return Classify(key==null?null:key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames),System.Windows.Forms.Application.ExecutablePath);}}
   catch{return State.Error;}
  }
  internal static bool SetEnabled(bool enabled){
   try{
    if(enabled){
     using(var key=Registry.CurrentUser.CreateSubKey(KeyPath)){
      if(key==null)return false;
      var state=Classify(key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames),System.Windows.Forms.Application.ExecutablePath);
      if(state==State.OtherPath||state==State.Error)return false;
      key.SetValue(ValueName,OwnCommand,RegistryValueKind.String);
     }
    }else{
     using(var key=Registry.CurrentUser.OpenSubKey(KeyPath,true)){
      if(key!=null){
       var state=Classify(key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames),System.Windows.Forms.Application.ExecutablePath);
       if(state==State.OtherPath||state==State.Error)return false;
       if(state==State.On)key.DeleteValue(ValueName,false);
      }
     }
    }
    return GetState()==(enabled?State.On:State.Off);
   }catch{return false;}
  }
  internal static bool SelfTest(){
   var p=@"C:\Sample Path\AntigravityTextDrag.exe";
   return Classify(null,p)==State.Off && Classify(Command(p),p)==State.On
    && Classify(@"""C:\Elsewhere\AntigravityTextDrag.exe""",p)==State.OtherPath
    && Classify(Command(p)+" --unexpected",p)==State.OtherPath;
  }
 }
}

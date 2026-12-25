using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Controls;
namespace LocalPilot {
internal static class Shortcut {
    internal const int Wake=0x8032;
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
    [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int process);
    internal static bool WakeExisting(){
        using(var me=Process.GetCurrentProcess()){
            // A hidden bar has no main window, so look at every top-level window.
            for(var h=FindWindowEx(IntPtr.Zero,IntPtr.Zero,null,null);h!=IntPtr.Zero;h=FindWindowEx(IntPtr.Zero,h,null,null)){
                int id;if(!Desk.Title(h).StartsWith("LocalPilot   /   Studio",StringComparison.Ordinal)||GetWindowThreadProcessId(h,out id)==0)continue;
                try{using(var p=Process.GetProcessById(id)){
                    if(p.Id==me.Id||p.SessionId!=me.SessionId||!string.Equals(p.MainModule.FileName,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))continue;
                    AllowSetForegroundWindow(p.Id);
                    if(PostMessage(h,Wake,IntPtr.Zero,IntPtr.Zero))return true;
                }}catch{}
            }
        }
        return false;
    }
    internal static void Make(string folder,string key){
        if(!new[]{"P","Y","U","I","B"}.Contains(key)||String.IsNullOrWhiteSpace(folder)||!Directory.Exists(folder))throw new Exception("Choose a shortcut and check your Desktop folder.");
        string path=Path.Combine(folder,"LocalPilot Studio.lnk");
        string exe=Assembly.GetExecutingAssembly().Location;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        dynamic link=shell.CreateShortcut(path);
        if(File.Exists(path)&&(!String.Equals((string)link.TargetPath,exe,StringComparison.OrdinalIgnoreCase)||(string)link.Arguments!="--summon"))
            throw new Exception("An unrelated LocalPilot Studio shortcut exists. Rename it and retry.");
        link.TargetPath=exe;link.Arguments="--summon";link.WorkingDirectory=Path.GetDirectoryName(exe);
        link.Description="Open LocalPilot Studio";link.IconLocation=exe+",0";link.Hotkey="CTRL+ALT+"+key;link.Save();
        dynamic check=shell.CreateShortcut(path);
        if(!File.Exists(path)||!String.Equals((string)check.TargetPath,exe,StringComparison.OrdinalIgnoreCase)||!((string)check.Hotkey).ToUpperInvariant().EndsWith("+"+key))throw new IOException("Check Shortcut key in the desktop shortcut properties.");
    }
    internal static int Test(){
        string dir=Path.Combine(Path.GetTempPath(),"PilotShortcut-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            Make(dir,"P");Make(dir,"Y");
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"shortcut-test.txt"),"PASS  Created a temporary Windows shortcut, changed its hotkey and verified the stored target and key. Desktop left unchanged.");return 0;
        }catch(Exception e){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"shortcut-test.txt"),e.Message);return 1;}
        finally{File.Delete(Path.Combine(dir,"LocalPilot Studio.lnk"));Directory.Delete(dir);}
    }
}
internal sealed partial class Shell{
    void SetShortcut(){
        EndTest("");
        try{
            var key=C<ComboBox>("OpenKey").Text;
            Shortcut.Make(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),key);
            L("TestNote").Text="Desktop shortcut saved. Press Ctrl + Alt + "+key+" to open LocalPilot. If another app uses it, choose another letter.";
        }catch(Exception e){L("TestNote").Text=e.Message;L("TestNote").ToolTip=e.Message;}
    }
}
}

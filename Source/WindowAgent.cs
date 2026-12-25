using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class WindowAgent {
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int state);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);

    static Target lastMinimized;
    static readonly string[] verbs={"Minimize","Maximize","Restore","Switch"};
    static readonly string[] english={@"minimi[sz]e",@"maximi[sz]e",@"restore",@"switch to|focus on|bring up|go to window"};
    static readonly string[] local={
        @"मिनिमाइज|मिनिमाइज़|छोटा|મિનિમાઇઝ|મિનિમાઈઝ|નાનું|નાની",
        @"मैक्सिमाइज|मैक्सिमाइज़|बड़ा|बड़ी|મેક્સિમાઇઝ|મેક્સિમાઈઝ|મોટું|મોટી",
        @"रिस्टोर|रीस्टोर|રિસ્ટોર|રીસ્ટોર",
        @"स्विच|સ્વિચ"
    };
    internal static Command Parse(string s){
        s=Regex.Replace(s.Trim().TrimEnd('.','!','?','।').ToLowerInvariant(),@"\s+"," ");
        s=Regex.Replace(s,@"^(?:please|can you|could you|कृपया|કૃપા કરીને) ","");
        for(int i=0;i<verbs.Length;i++){
            var m=Regex.Match(s,@"^(?:"+english[i]+@")(?: (?:the )?(.+))?$");
            if(!m.Success)m=Regex.Match(s,@"^(?:(.+?) (?:को |पर |ને |પર )?)?(?:"+local[i]+@") (?:करो|करें|कर दो|कर दीजिए|કરો|કરી દો|કર)$");
            if(!m.Success)continue;
            var name=m.Groups[1].Value.Trim();
            if(i==3&&name=="")return new Command("Help","Say switch to followed by an app name.","Choose app",false);
            if(i==2&&name==""&&lastMinimized!=null)name="@previous";
            else if(Regex.IsMatch(name,@"^(?:(?:active|current|this|my|यह|इस|આ) )?(?:window|app|विंडो|विंडो को|વિન્ડો|વિંડો)$")||name=="it"||name=="this")name="";
            else name=Regex.Replace(name,@" (?:window|विंडो|વિન્ડો|વિંડો)$","");
            return new Command("Window",i+"|"+name,verbs[i]);
        }
        return null;
    }
    static string Alias(string name){
        switch(name){
            case "google chrome":case "क्रोम":case "ક્રોમ":return "chrome";
            case "edge":case "microsoft edge":case "एज":case "એજ":return "msedge";
            case "file explorer":case "windows explorer":return "explorer";
            case "visual studio code":case "vs code":case "vscode":return "code";
            case "note pad":case "नोटपैड":case "નોટપેડ":return "notepad";
            case "calc":case "कैलकुलेटर":case "કેલ્ક્યુલેટર":return "calculator";
            case "paint":return "mspaint";
            case "word":case "microsoft word":return "winword";
            case "settings":case "सेटिंग्स":case "સેટિંગ્સ":return "systemsettings";
            default:return name;
        }
    }
    internal static Target Resolve(List<Target> windows,string name,Target active){
        if(name==""||name=="@previous"){
            var t=name==""?active:lastMinimized;
            if(t!=null&&windows.Any(x=>x.H==t.H&&x.Pid==t.Pid&&x.Title==t.Title&&x.Name==t.Name&&x.Birth==t.Birth))return t;
            throw new Exception("Window unavailable. Say the app name, for example “maximize Chrome”.");
        }
        var key=Alias(name);
        var hits=windows.Where(x=>x.Name.Equals(key,StringComparison.OrdinalIgnoreCase)||x.Title.Equals(name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(hits.Count==0&&name.Length>=3){
            var pattern=@"(?<!\w)"+Regex.Escape(name)+@"(?!\w)";
            hits=windows.Where(x=>Regex.IsMatch(x.Title,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)).ToList();
        }
        if(hits.Count!=1)throw new Exception(hits.Count==0?"No matching window. Open the app first.":"Several windows match. Say a unique window title.");
        return hits[0];
    }
    static void Check(Target t){
        int pid;
        if(t.Birth!=0)using(var actual=Process.GetProcessById(t.Pid)){
            if(actual.StartTime.ToUniversalTime().Ticks!=t.Birth)throw new Exception("App restarted. Select it again.");
        }
        if(GetWindowThreadProcessId(t.H,out pid)==0||pid!=t.Pid||!IsWindowVisible(t.H)||!IsWindowEnabled(t.H)||Desk.Title(t.H)!=t.Title)
            throw new Exception("Window changed or blocked. Try again.");
    }
    internal static async Task<string> Execute(Command c,Target active,CancellationToken ct,uint? baseline=null,IntPtr origin=default(IntPtr)){
        ct.ThrowIfCancellationRequested();
        uint stamp=baseline??Executor.Stamp();
        var parts=c.Value.Split(new[]{'|'},2);
        int op=int.Parse(parts[0]);
        if(c.Kind!="Window"||op<0||op>=verbs.Length)throw new Exception("Unknown window command.");
        var t=Resolve(Desk.Windows(true),parts[1],active);
        Check(t);ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
        if(origin!=IntPtr.Zero&&Desk.GetForegroundWindow()!=origin)throw new Exception("Focus changed. Check the intended window.");
        if(op==3){
            if(IsIconic(t.H))ShowWindowAsync(t.H,9);
            await Task.Delay(90,ct);
            Check(t);ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
            var current=Desk.GetForegroundWindow();
            if(origin!=IntPtr.Zero&&current!=origin&&current!=t.H)throw new Exception("Focus changed. Check the intended window.");
            Desk.SetForegroundWindow(t.H);
        }else ShowWindowAsync(t.H,op==0?6:op==1?3:9);
        for(int i=0;i<20;i++){
            await Task.Delay(60,ct);Check(t);Executor.Unchanged(stamp);
            bool done=op==0?IsIconic(t.H):!IsIconic(t.H)&&(op==1?IsZoomed(t.H):op==2?!IsZoomed(t.H):Desk.GetForegroundWindow()==t.H);
            if(done){
                if(op==0)lastMinimized=t;
                else if(lastMinimized!=null&&lastMinimized.H==t.H)lastMinimized=null;
                return new[]{"Minimized ","Maximized ","Restored ","Switched to "}[op]+t.Name+".";
            }
        }
        throw new Exception("Windows did not confirm the requested window change.");
    }
}
}

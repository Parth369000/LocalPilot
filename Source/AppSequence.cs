using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class AppSequence {
    const RegexOptions Opt=RegexOptions.CultureInvariant|RegexOptions.IgnoreCase;
    static readonly Regex Start=new Regex(@"^(?:(?:open|launch|start)(?: up)? )?(?:the )?(?<app>calc(?:ulator)?|note ?pad|(?:ms )?paint)(?: app)?$",Opt);
    static readonly Regex Arrange=new Regex(@"^(maximi[sz]e|minimi[sz]e|restore)(?: (?:it|that window|the window|this window))?$",Opt);
    static readonly Regex Separator=new Regex(@",? (?:and then|and|then) |, ",Opt);

    internal sealed class Entry {
        internal string Label,File,Package,Names,Action;
        internal string PathToExe {get{return Path.Combine(Environment.SystemDirectory,File);}}
        internal string Describe(){return "Open "+Label+(Action==null?"":" → "+Action);}
        internal bool Matches(Target t){return Regex.IsMatch(t.Name,"^(?:"+Names+")$",Opt);}
    }
    static Entry App(string app){
        switch(app.ToLowerInvariant()){
            case "calc":case "calculator":
                return new Entry{Label="Calculator",File="calc.exe",Package=@"Microsoft\.WindowsCalculator",Names="CalculatorApp|Calculator|calc"};
            case "notepad":case "note pad":
                return new Entry{Label="Notepad",File="notepad.exe",Package=@"Microsoft\.WindowsNotepad",Names="Notepad"};
            case "paint":case "ms paint":
                return new Entry{Label="Paint",File="mspaint.exe",Package=@"Microsoft\.(?:Paint|MSPaint)",Names="mspaint"};
            default:return null;
        }
    }
    static List<Entry> Read(string text){
        if(String.IsNullOrWhiteSpace(text)||text.Length>500)return null;
        text=text.Trim().TrimEnd('.','!','?','।');
        if(!Regex.IsMatch(text,@"^(?:open|launch|start) ",Opt))return null;
        var parts=Separator.Split(text);
        if(parts.Length<2||parts.Length>4)return null;
        var plan=new List<Entry>();
        foreach(var part in parts){
            var opening=Start.Match(part);
            if(opening.Success){
                var next=App(opening.Groups["app"].Value);
                if(next==null||plan.Count==2||plan.Any(x=>x.Label==next.Label))return null;
                plan.Add(next);continue;
            }
            var a=Arrange.Match(part);
            if(!a.Success||plan.Count==0||plan.Last().Action!=null)return null;
            var verb=a.Groups[1].Value.ToLowerInvariant();
            plan.Last().Action=verb.StartsWith("max")?"Maximize":verb.StartsWith("min")?"Minimize":"Restore";
        }
        return plan;
    }
    internal static Command Parse(string text){
        return Read(text)==null?null:new Command("AppSequence",text,"Review app steps");
    }
    internal static List<Entry> Plan(Command c){
        var result=c.Kind=="AppSequence"?Read(c.Value):null;
        if(result==null)throw new Exception("The requested app sequence is unavailable.");
        return result;
    }
    // Keep the ordered plan, trust checks and cancellation independent of desktop I/O.
    internal interface IPlatform {
        List<Target> Windows();
        bool Exists(string path);
        string Image(Target t);
        void Start(string path);
        IntPtr Foreground();
        void Check(Target t);
        Task Arrange(Command action,Target t,CancellationToken ct,uint stamp);
    }
    internal sealed class WindowsPlatform : IPlatform {
        public List<Target> Windows(){return Desk.Windows(true);}
        public bool Exists(string path){return File.Exists(path);}
        public string Image(Target t){
            using(var p=Process.GetProcessById(t.Pid)){
                if(p.StartTime.ToUniversalTime().Ticks!=t.Birth)return null;
                return p.MainModule.FileName;
            }
        }
        public void Start(string path){
            using(var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=false})){
                if(process==null)throw new Exception("Windows did not confirm the launch.");
            }
        }
        public IntPtr Foreground(){return Desk.GetForegroundWindow();}
        public void Check(Target t){Desk.Check(t);}
        public Task Arrange(Command action,Target t,CancellationToken ct,uint stamp){
            return WindowAgent.Execute(action,t,ct,stamp);
        }
    }
    static void RequireClosed(Entry app,List<Target> windows,IPlatform platform){
        if(windows.Any(app.Matches))throw new Exception(app.Label+" has an existing window. Use a single window command instead.");
        if(!platform.Exists(app.PathToExe))throw new Exception(app.Label+" is unavailable in the Windows system folder.");
    }
    static bool Same(Target a,Target b){
        return a.H==b.H&&a.Pid==b.Pid&&a.Birth==b.Birth&&a.Name==b.Name&&a.Title==b.Title;
    }
    // Windows may hand off system launchers to a separate packaged app.
    // Do not accept an arbitrary process or a title containing an app name.
    static bool Trusted(Entry app,string exe){
        if(String.IsNullOrEmpty(exe))return false;
        if(String.Equals(exe,app.PathToExe,StringComparison.OrdinalIgnoreCase))return true;
        string root=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if(String.IsNullOrEmpty(root))return false;
        string prefix=Path.Combine(root,"WindowsApps")+@"\";
        return Regex.IsMatch(exe,"^"+Regex.Escape(prefix)+app.Package+
            @"_[0-9.]+_(?:x64|x86|arm64|neutral)__8wekyb3d8bbwe\\(?:[^\\]+\\)*(?:"+app.Names+@")\.exe$",Opt);
    }
    static Target Find(Entry app,long since,Target expected,IPlatform platform){
        var hits=platform.Windows().Where(app.Matches).ToList();
        if(hits.Count==0&&expected==null)return null;
        if(hits.Count!=1)throw new Exception("Cannot identify a unique "+app.Label+" window.");
        var t=hits[0];
        if(t.Birth<since||(expected!=null&&!Same(expected,t))||!Trusted(app,platform.Image(t)))
            throw new Exception("The new "+app.Label+" window could not be verified.");
        return t;
    }
    internal static void Tests(){
        var plan=Read("Open Calculator and Notepad");
        if(plan==null||plan.Count!=2||plan[1].File!="notepad.exe")throw new Exception("Two local apps");
        plan=Read("Open Notepad then maximize it.");
        if(plan==null||plan.Count!=1||plan[0].Action!="Maximize")throw new Exception("Arrange new window");
        plan=Read("Start paint, minimize it and then open calculator then restore it");
        if(plan==null||plan.Count!=2||plan[1].Action!="Restore"||plan[0].Action!="Minimize")throw new Exception("Two arranged windows");
        foreach(var s in new[]{"open notepad","open notepad and write hello","open chrome then search for music",
            "launch calc.exe and paint","open cmd and paint","open notepad and note pad","open notepad then maximize Chrome",
            "open calculator and paint and notepad","open calculator then close it","do not open calculator and paint"})
            if(Parse(s)!=null)throw new Exception("Invalid app sequence accepted");
        var a=new Target{H=new IntPtr(1),Pid=2,Birth=3,Name="Notepad",Title="A"};
        var b=new Target{H=a.H,Pid=a.Pid,Birth=4,Name=a.Name,Title=a.Title};
        if(Same(a,b)||App("paint").Matches(a)||!App("notepad").Matches(a))throw new Exception("App identity check");
    }
    internal static async Task Execute(List<Entry> plan,IPlatform platform,CancellationToken ct,uint stamp,
        Action checkInput,Action<string,string> report){
        Action guard=()=>{
            ct.ThrowIfCancellationRequested();
            checkInput();
        };
        guard();
        var initial=platform.Windows();
        foreach(var app in plan)RequireClosed(app,initial,platform);
        int launched=0;
        try{
            foreach(var app in plan){
                guard();RequireClosed(app,platform.Windows(),platform);
                report("Opening "+app.Label,"Waiting for a new window");
                guard();
                long since=DateTime.UtcNow.Ticks;
                platform.Start(app.PathToExe);
                launched++;
                var timer=Stopwatch.StartNew();
                Target current=null;
                while(timer.ElapsedMilliseconds<7000){
                    await Task.Delay(120,ct);guard();
                    current=Find(app,since,null,platform);
                    if(current!=null&&platform.Foreground()==current.H)break;
                    current=null;
                }
                if(current==null)throw new Exception("No new foreground window was confirmed for "+app.Label+".");
                await Task.Delay(160,ct);guard();
                current=Find(app,since,current,platform);
                platform.Check(current);
                if(platform.Foreground()!=current.H)throw new Exception("The active window changed.");
                if(app.Action!=null){
                    report(app.Action,app.Label);
                    var action=WindowAgent.Parse(app.Action+" this window");
                    guard();
                    await platform.Arrange(action,current,ct,stamp);
                    guard();Find(app,since,current,platform);
                }
                guard();
            }
            report("App steps verified",String.Join(" · ",plan.Select(x=>x.Describe())));
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){throw new Exception(ex.Message+" Windows received "+launched+" launch request(s). Check open apps before retrying.");}
    }
}
internal sealed partial class Shell {
    async Task RunApps(Command c,int v,CancellationToken ct){
        var plan=AppSequence.Plan(c);
        ct.ThrowIfCancellationRequested();
        if(v!=rev||labTarget!=null)return;
        string text=String.Join("\n",plan.Select(x=>x.Describe()))+
            "\n\nOnly new Windows app windows are eligible. Apps may restore previous documents. Stop cancels pending steps and leaves opened apps running.";
        if(!Approve(text,"Review app steps","Run once")||v!=rev){
            if(v==rev)Report("Cancelled","No apps opened.");return;
        }
        uint stamp=acceptedInput;
        await AppSequence.Execute(plan,new AppSequence.WindowsPlatform(),ct,stamp,()=>{
            if(v!=rev)throw new OperationCanceledException();
            Executor.Unchanged(stamp);
        },Report);
    }
}
}

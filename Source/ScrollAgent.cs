using System;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;

namespace LocalPilot {
internal static class ScrollAgent {
    internal static Command Parse(string text){
        string s=Regex.Replace(text.Trim().TrimEnd('.','!','?','।').ToLowerInvariant(),@"\s+"," ");
        var m=Regex.Match(s,@"^(?:scroll (?:the )?(?<dir>up|down)(?<page> (?:one |a |1 )?page)?|(?:scroll )?(?<page>(?:one |a |1 )?page) (?<dir>up|down)|(?<page>(?:एक पेज|એક પેજ) )?(?<dir>ऊपर|नीचे|ઉપર|નીચે) (?<page>(?:एक पेज|એક પેજ) )?(?:स्क्रॉल|स्क्रोल|સ્ક્રોલ) (?:करो|करें|कीजिए|कर दो|कर दीजिए|કરો|કરી આપો|કરી દો))$");
        if(!m.Success||m.Groups["page"].Captures.Count>1)return null;
        string dir=m.Groups["dir"].Value;
        bool up=dir=="up"||dir=="ऊपर"||dir=="ઉપર";
        string action=(m.Groups["page"].Success?"page ":"")+(up?"up":"down");
        return new Command("Scroll",action,"Scroll "+action);
    }
    static bool Valid(string value){
        return value=="up"||value=="down"||value=="page up"||value=="page down";
    }
    static bool Percent(double n){return n>=0&&n<=100;}
    static bool Moved(double before,double after,bool up){
        return Percent(before)&&Percent(after)&&(up?after<before:after>before);
    }
    public sealed class Order {
        public long Window,Birth,Deadline;
        public int Pid;
        public uint Stamp;
        public string Title,App,Action;
        public Snapshot Expected;
    }
    public sealed class Snapshot {
        public string Id;
        public double Position;
    }
    [DllImport("advapi32.dll")]static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32.dll")]static extern bool GetTokenInformation(IntPtr token,int kind,out int value,int length,out int used);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    internal static void Restrict(Target t){
        Desk.Check(t);
        if(t.Birth==0||Desk.Block(t,new Item{Kind="Button",Name="Scroll"},"click")!=""||
           Regex.IsMatch(t.Title,@"(?i)\b(password|passcode|credentials?|payment|checkout|banking|sign in|log in|security|passwords|पासवर्ड|પાસવર્ડ)\b"))
            throw new Exception("Restricted window. Scroll manually.");
        using(var p=Process.GetProcessById(t.Pid)){
            IntPtr token;
            if(t.Name!=p.ProcessName||!OpenProcessToken(p.Handle,8,out token))
                throw new Exception("Cannot confirm window privileges.");
            try{
                int elevated,used;
                if(!GetTokenInformation(token,20,out elevated,4,out used)||used!=4||elevated!=0)
                    throw new Exception("Cannot scroll a privileged app.");
            }finally{CloseHandle(token);}
        }
    }
    static void Guard(Target t,Order request){
        Desk.Check(t);
        if(request.Expected!=null&&Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus.");
        Executor.Unchanged(request.Stamp);
        if(DateTime.UtcNow.Ticks>=request.Deadline)throw new Exception("Scroll permission expired.");
    }
    static Snapshot Read(Target t,out ScrollPattern scroll){
        scroll=null;
        var root=AutomationElement.FromHandle(t.H);
        if(root.Current.ProcessId!=t.Pid||root.FindFirst(TreeScope.Subtree,
            new PropertyCondition(AutomationElement.IsPasswordProperty,true))!=null)
            throw new Exception("Window identity or privacy check failed.");
        var nodes=root.FindAll(TreeScope.Subtree,new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty,true));
        Snapshot result=null;
        foreach(AutomationElement node in nodes){
            var info=node.Current;
            if(info.IsOffscreen||!info.IsEnabled)continue;
            if(info.IsPassword||info.ProcessId!=t.Pid)throw new Exception("Cannot verify the scrolling region.");
            var pattern=(ScrollPattern)node.GetCurrentPattern(ScrollPattern.Pattern);
            var state=pattern.Current;
            if(!state.VerticallyScrollable)continue;
            if(result!=null)throw new Exception("Several scroll regions are visible. Scroll manually.");
            int[] runtime=node.GetRuntimeId();
            double position=state.VerticalScrollPercent;
            if(runtime==null||runtime.Length==0||!Percent(position))throw new Exception("Scroll position is unavailable.");
            scroll=pattern;
            result=new Snapshot{Id=info.ControlType.Id+"|"+String.Join(".",runtime),Position=position};
        }
        if(result==null)throw new Exception("No single vertical scroll region exposes a position.");
        return result;
    }
    static Snapshot Execute(Order order){
        if(order==null||!Valid(order.Action)||order.Deadline>DateTime.UtcNow.AddSeconds(6).Ticks)
            throw new Exception("Invalid scroll request.");
        var t=new Target{Pid=order.Pid,H=new IntPtr(order.Window),Name=order.App,Title=order.Title,Birth=order.Birth};
        Guard(t,order);Restrict(t);
        ScrollPattern scroll;
        var before=Read(t,out scroll);
        bool up=order.Action.EndsWith("up",StringComparison.Ordinal);
        if(up?before.Position<=0:before.Position>=100)throw new Exception("Already at the "+(up?"top.":"bottom."));
        Guard(t,order);
        if(order.Expected==null)return before; // read-only discovery, before user review
        if(order.Expected.Id!=before.Id||order.Expected.Position!=before.Position)
            throw new Exception("Scroll target or position changed after review.");
        bool page=order.Action.StartsWith("page ",StringComparison.Ordinal);
        var distance=page?(up?ScrollAmount.LargeDecrement:ScrollAmount.LargeIncrement):
                          (up?ScrollAmount.SmallDecrement:ScrollAmount.SmallIncrement);
        Guard(t,order);
        scroll.Scroll(ScrollAmount.NoAmount,distance);
        foreach(int ms in new[]{100,220,400}){
            Thread.Sleep(ms);Guard(t,order);
            var after=Read(t,out scroll);
            Guard(t,order);
            if(before.Id!=after.Id)throw new Exception("Scroll target changed. Inspect the app.");
            if(Moved(before.Position,after.Position,up))return after;
            if(after.Position!=before.Position)break;
        }
        throw new Exception("Scroll requested once. Direction unverified.");
    }
    internal static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!Executor.FromStudio())return 1;
            Console.SetOut(new System.IO.StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string line=Console.ReadLine();
            if(line==null||line.Length>32000)return 1;
            var js=new JavaScriptSerializer();
            var order=js.Deserialize<Order>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
            var result=Task.Run(()=>Execute(order)).GetAwaiter().GetResult();
            Console.WriteLine("OK "+js.Serialize(result));return 0;
        }catch(Exception e){Console.WriteLine("ERR "+e.Message);return 0;}
    }
    internal static Snapshot Request(Target t,string action,Snapshot expected,uint stamp,long deadline,CancellationToken ct){
        var order=new Order{Window=t.H.ToInt64(),Pid=t.Pid,Birth=t.Birth,Title=t.Title,App=t.Name,Stamp=stamp,
            Action=action,Expected=expected,Deadline=deadline};
        var js=new JavaScriptSerializer();
        var info=Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--scroll-worker");
        string result=Intelligence.Exchange(info,js.Serialize(order),5200,ct);
        if(!result.StartsWith("OK "))throw new Exception(result.StartsWith("ERR ")?result.Substring(4):"No scroll readback.");
        var state=js.Deserialize<Snapshot>(result.Substring(3));
        if(state==null||String.IsNullOrEmpty(state.Id)||!Percent(state.Position)||
           expected!=null&&(state.Id!=expected.Id||!Moved(expected.Position,state.Position,action.EndsWith("up",StringComparison.Ordinal))))
            throw new Exception("Cannot verify scroll position.");
        return state;
    }
    internal static void Tests(){
        foreach(string phrase in new[]{"scroll down","scroll up","scroll down one page","page up","नीचे स्क्रॉल करो","ઉપર સ્ક્રોલ કરો"}){
            var c=Parse(phrase);
            if(c==null||c.Kind!="Scroll"||!Valid(c.Value))throw new Exception("Invalid scroll phrase "+phrase);
        }
        foreach(string phrase in new[]{"scroll","scroll down twice","scroll up and click Pay","don't scroll up","scroll to top"})
            if(Parse(phrase)!=null)throw new Exception("Overbroad scroll command.");
        if(Parse("scroll up a page").Value!="page up"||Parse("નીચે સ્ક્રોલ કરો").Value!="down"||
            !Moved(45,35,true)||!Moved(0,3,false)||Moved(45,45,false)||Moved(45,35,false)||Moved(0,-1,true)||Moved(0,Double.NaN,false))
            throw new Exception("Incorrect scroll verification.");
    }
}
internal sealed partial class Shell {
    async Task ScrollWindow(Command c,Target t,int v,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(v!=rev||!registered||!Same(t,target)||labTarget!=null)throw new Exception("Choose one window and enable global Stop.");
        bool visual=visualTarget!=null;
        if(visual&&(!Same(t,visualTarget)||screenAge.Elapsed.TotalSeconds>=60))throw new Exception("Check screen permission.");
        uint stamp=Executor.Stamp();
        Report("Checking scroll region",t.Name+" · Accessibility only");
        long expiry=DateTime.UtcNow.AddSeconds(5).Ticks;
        var before=await Task.Run(()=>ScrollAgent.Request(t,c.Value,null,stamp,expiry,ct),ct);
        ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);Desk.Check(t);
        if(v!=rev||!Same(t,target)||!registered)throw new OperationCanceledException();
        if(!Approve(t.Name+" / "+t.Title+"\n\n"+c.Label+" once in the only visible scroll region.\nCurrent position "+before.Position.ToString("0.##")+"%.",
            "Review scroll","Scroll once")||v!=rev){
            if(v==rev)Report("Cancelled","No scroll requested.");return;
        }
        stamp=await ReturnToTarget(t,ct);
        var age=Stopwatch.StartNew();
        CheckPlan(t,v,stamp,visual,age,ct);
        long left=TimeSpan.FromSeconds(5).Ticks;
        if(visual)left=Math.Min(left,TimeSpan.FromSeconds(60).Ticks-screenAge.Elapsed.Ticks);
        long deadline=DateTime.UtcNow.Ticks+left;
        Report("Scrolling once","Checking the scroll position in "+t.Name);
        var after=await Task.Run(()=>ScrollAgent.Request(t,c.Value,before,stamp,deadline,ct),ct);
        CheckPlan(t,v,stamp,visual,age,ct);
        Report("Verified scroll direction",before.Position.ToString("0.##")+"% → "+after.Position.ToString("0.##")+"%");
    }
}
}

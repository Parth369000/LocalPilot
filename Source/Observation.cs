using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;

namespace LocalPilot {
// One disposable worker per observation. UIA and PrintWindow may block inside another process.
// Only text, control identities, state and rectangles cross this pipe, never pixels.
internal sealed class Observation {
    internal List<Item> Controls,Text;
    internal int? Counter;
    internal bool Visual;
    internal const int Timeout=9000;
    public sealed class Query {
        public long Handle,Start,Expires;
        public int Pid;
        public string Name,Title;
        public bool Pixels;
    }
    public sealed class Row {
        public string Key,Name,Kind,State;
        public int Left,Top,Width,Height;
        public Row(){}
        public Row(Item a){
            Key=a.Key;Name=a.Name;Kind=a.Kind;State=a.State;
            Left=a.Area.Left;Top=a.Area.Top;Width=a.Area.Width;Height=a.Area.Height;
        }
        public Item Item(){return new Item{Key=Key,Name=Name,Kind=Kind,State=State,Area=new Rectangle(Left,Top,Width,Height)};}
    }
    public sealed class Reply {
        public Row[] Controls,Text;
        public int? Count;
    }
    internal static bool Practice(Target t){
        if(t==null||t.Title!="LocalPilot practice")return false;
        try{using(var p=Process.GetProcessById(t.Pid))
            return String.Equals(p.MainModule.FileName,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase);}
        catch{return false;}
    }
    static long Identity(Target t){
        Desk.Check(t);
        using(var p=Process.GetProcessById(t.Pid)){
            if(p.ProcessName!=t.Name)throw new Exception("Application changed.");
            long start=p.StartTime.ToUniversalTime().Ticks;
            if(t.Birth!=0&&t.Birth!=start)throw new Exception("Application restarted. Select it again.");
            return start;
        }
    }
    internal static Observation Take(Target t,bool pixels,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        long start=Identity(t);
        var q=new Query{Handle=t.H.ToInt64(),Start=start,Expires=DateTime.UtcNow.AddMilliseconds(Timeout).Ticks,
            Pid=t.Pid,Name=t.Name,Title=t.Title,Pixels=pixels};
        var js=new JavaScriptSerializer();
        var info=Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--observe-window");
        string raw=Intelligence.Exchange(info,js.Serialize(q),Timeout,ct);
        ct.ThrowIfCancellationRequested();
        if(!raw.StartsWith("OK "))throw new Exception(raw.StartsWith("ERR ")?raw.Substring(4):"No observation received. Choose the window again.");
        var reply=js.Deserialize<Reply>(raw.Substring(3));
        if(Identity(t)!=start)throw new Exception("Window identity changed.");
        return new Observation{Controls=reply.Controls.Select(a=>a.Item()).ToList(),Text=reply.Text.Select(a=>a.Item()).ToList(),Visual=pixels,Counter=reply.Count};
    }
    static int? PracticeCounter(Target t){
        if(!Practice(t))return null;
        var root=AutomationElement.FromHandle(t.H);
        var labels=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
        foreach(AutomationElement label in labels){
            var m=Regex.Match(label.Current.Name,@"^Count\s*/\s*(-?\d+)$");
            int n;if(m.Success&&Int32.TryParse(m.Groups[1].Value,out n))return n;
        }
        return null;
    }
    static Reply Observe(Query q){
        var t=new Target{H=new IntPtr(q.Handle),Name=q.Name,Title=q.Title,Pid=q.Pid,Birth=q.Start};
        var left=TimeSpan.FromTicks(q.Expires-DateTime.UtcNow.Ticks);
        if(left<=TimeSpan.Zero||left.TotalMilliseconds>Timeout+500||Identity(t)!=q.Start)throw new Exception("Observation expired.");
        using(var limit=new CancellationTokenSource(left)){
            var ct=limit.Token;
            Desk.Bounds before,after;
            if(!Desk.GetWindowRect(t.H,out before))throw new Exception("Cannot read window size.");
            var controls=Desk.Scan(t,ct);
            var text=q.Pixels?Vision.Read(t,ct).GetAwaiter().GetResult():new List<Item>();
            var count=PracticeCounter(t);
            ct.ThrowIfCancellationRequested();
            if(Identity(t)!=q.Start||!Desk.GetWindowRect(t.H,out after)||!before.Equals(after))
                throw new Exception("Window moved during observation. Try again.");
            return new Reply{Controls=controls.Select(a=>new Row(a)).ToArray(),Text=text.Select(a=>new Row(a)).ToArray(),Count=count};
        }
    }
    internal static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!Executor.FromStudio())return 1;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string input=Console.ReadLine();
            if(input==null||input.Length>16000)return 1;
            var js=new JavaScriptSerializer();
            var q=js.Deserialize<Query>(Encoding.UTF8.GetString(Convert.FromBase64String(input)));
            var reply=System.Threading.Tasks.Task.Run(()=>Observe(q)).GetAwaiter().GetResult();
            Console.WriteLine("OK "+js.Serialize(reply));return 0;
        }catch(Exception e){Console.WriteLine("ERR "+e.Message);return 0;}
    }
}
}

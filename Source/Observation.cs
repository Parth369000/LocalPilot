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
// Only text, control identities, state and rectangles cross this pipe, unless
// a picture is requested inside the screen permission. That stays in memory.
internal sealed class Observation {
    internal List<Item> Controls,Text;
    internal int? Counter;
    internal bool Visual;
    internal byte[] Image;
    internal Rectangle Frame;
    internal const int Timeout=9000;
    public sealed class Query {
        public long Handle,Start,Expires;
        public int Pid;
        public string Name,Title,Field;
        public bool Pixels,Picture;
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
        public string Image,Value;
        public int[] Frame;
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
    internal static Observation Take(Target t,bool pixels,CancellationToken ct,bool picture=false){
        ct.ThrowIfCancellationRequested();
        long start=Identity(t);
        var q=new Query{Handle=t.H.ToInt64(),Start=start,Expires=DateTime.UtcNow.AddMilliseconds(Timeout).Ticks,
            Pid=t.Pid,Name=t.Name,Title=t.Title,Pixels=pixels,Picture=pixels&&picture};
        var js=new JavaScriptSerializer{MaxJsonLength=16000000};
        var info=Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--observe-window");
        string raw=Intelligence.Exchange(info,js.Serialize(q),Timeout,ct);
        ct.ThrowIfCancellationRequested();
        if(!raw.StartsWith("OK "))throw new Exception(raw.StartsWith("ERR ")?raw.Substring(4):"No observation received. Choose the window again.");
        var reply=js.Deserialize<Reply>(raw.Substring(3));
        if(Identity(t)!=start)throw new Exception("Window identity changed.");
        return new Observation{Controls=reply.Controls.Select(a=>a.Item()).ToList(),Text=reply.Text.Select(a=>a.Item()).ToList(),Visual=pixels,Counter=reply.Count,
            Image=String.IsNullOrEmpty(reply.Image)?null:Convert.FromBase64String(reply.Image),
            Frame=reply.Frame!=null&&reply.Frame.Length==4?new Rectangle(reply.Frame[0],reply.Frame[1],reply.Frame[2],reply.Frame[3]):Rectangle.Empty};
    }
    // The text of one named, non-sensitive field, read only when the user asked to copy it.
    internal static string FieldText(Target t,Item field,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        long start=Identity(t);
        var q=new Query{Handle=t.H.ToInt64(),Start=start,Expires=DateTime.UtcNow.AddMilliseconds(Timeout).Ticks,Pid=t.Pid,Name=t.Name,Title=t.Title,Field=field.Key};
        var js=new JavaScriptSerializer{MaxJsonLength=16000000};
        string raw=Intelligence.Exchange(Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--observe-window"),js.Serialize(q),Timeout,ct);
        ct.ThrowIfCancellationRequested();
        if(!raw.StartsWith("OK "))throw new Exception(raw.StartsWith("ERR ")?raw.Substring(4):"Could not read "+field.Name+".");
        string value=js.Deserialize<Reply>(raw.Substring(3)).Value;
        if(Identity(t)!=start)throw new Exception("Window identity changed.");
        if(String.IsNullOrWhiteSpace(value))throw new Exception(field.Name+" is empty. Nothing to copy.");
        if(value.Length>500||value.Any(Char.IsControl))throw new Exception("Only a single line of up to 500 characters can be copied.");
        return value;
    }
    static string ValueOf(Target t,List<Item> controls,string key){
        var hits=controls.Where(x=>x.Key==key).ToList();object pattern;
        if(hits.Count!=1||hits[0].Kind!="Edit"||Desk.Block(t,hits[0],"write")!=""||hits[0].Element.Current.IsPassword||
           !hits[0].Element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))throw new Exception("That field cannot be read.");
        return ((ValuePattern)pattern).Current.Value;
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
    internal static bool Stable(List<Item> before,List<Item> after){
        return before.Count==after.Count&&before.Zip(after,(x,y)=>x.Key==y.Key&&x.Name==y.Name&&
            x.Kind==y.Kind&&x.State==y.State&&x.Area==y.Area).All(same=>same);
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
            if(!String.IsNullOrEmpty(q.Field))return new Reply{Value=ValueOf(t,controls,q.Field)};
            string image=null;
            Action<byte[]> keep=null;if(q.Picture)keep=x=>image=Convert.ToBase64String(x);
            var text=q.Pixels?Vision.Read(t,ct,keep).GetAwaiter().GetResult():new List<Item>();
            // A page can change without moving its window or changing its title.
            if(q.Pixels&&!Stable(controls,Desk.Scan(t,ct)))
                throw new Exception("Controls changed while reading screen text. Wait for the window to settle and try again.");
            var count=PracticeCounter(t);
            ct.ThrowIfCancellationRequested();
            if(Identity(t)!=q.Start||!Desk.GetWindowRect(t.H,out after)||!before.Equals(after))
                throw new Exception("Window moved during observation. Try again.");
            return new Reply{Controls=controls.Select(a=>new Row(a)).ToArray(),Text=text.Select(a=>new Row(a)).ToArray(),Count=count,Image=image,
                Frame=new[]{before.L,before.T,before.R-before.L,before.B-before.T}};
        }
    }
    internal static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!Executor.FromStudio())return 1;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string input=Console.ReadLine();
            if(input==null||input.Length>16000)return 1;
            var js=new JavaScriptSerializer{MaxJsonLength=16000000};
            var q=js.Deserialize<Query>(Encoding.UTF8.GetString(Convert.FromBase64String(input)));
            var reply=System.Threading.Tasks.Task.Run(()=>Observe(q)).GetAwaiter().GetResult();
            Console.WriteLine("OK "+js.Serialize(reply));return 0;
        }catch(Exception e){Console.WriteLine("ERR "+e.Message);return 0;}
    }
}
}

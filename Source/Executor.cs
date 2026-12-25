using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
namespace LocalPilot {
// Single-use worker, normal user privileges. A blocked UIA call cannot hang the shell.
internal static class Executor {
    [StructLayout(LayoutKind.Sequential)]struct LastInput{public uint Size,Time;}
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput value);
    [DllImport("kernel32.dll")]static extern IntPtr GetStdHandle(int id);
    [DllImport("kernel32.dll")]static extern bool GetNamedPipeServerProcessId(IntPtr handle,out uint id);
    internal static bool FromStudio(){
        uint id;
        if(!GetNamedPipeServerProcessId(GetStdHandle(-10),out id)||id==(uint)Process.GetCurrentProcess().Id)return false;
        using(var parent=Process.GetProcessById((int)id))
            return string.Equals(parent.MainModule.FileName,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase);
    }
    public static uint Stamp(){
        var l=new LastInput{Size=8};if(!GetLastInputInfo(ref l))throw new Exception("Cannot verify user input.");return l.Time;
    }
    public static void Unchanged(uint? stamp){
        if(stamp.HasValue&&Stamp()!=stamp.Value)throw new Exception("You took control. Check completed steps before continuing.");
    }
    public sealed class Order{
        public long Window,Expires,Start;public int Pid;
        public string Title,Name,Key,Label,Kind,State,Verb,Value;
        public int X,Y,W,H; public uint Stamp;
    }
    public static string Dispatch(Target t,Item old,string verb,string value,uint stamp,CancellationToken ct,long deadline=Int64.MaxValue){
        ct.ThrowIfCancellationRequested();Unchanged(stamp);Desk.Check(t);
        using(var process=Process.GetProcessById(t.Pid)){
            long start=process.StartTime.ToUniversalTime().Ticks;
            if(t.Birth!=0&&start!=t.Birth)throw new Exception("Application restarted. Choose the target again.");
            long expires=Math.Min(deadline,DateTime.UtcNow.AddSeconds(5).Ticks);
            if(expires<=DateTime.UtcNow.Ticks)throw new Exception("Permission expired. Step skipped.");
            var r=new Order{Window=t.H.ToInt64(),Pid=t.Pid,Title=t.Title,Name=t.Name,Key=old.Key,Label=old.Name,
                Kind=old.Kind,State=old.State,Verb=verb,Value=value,Stamp=stamp,X=old.Area.X,Y=old.Area.Y,W=old.Area.Width,H=old.Area.Height,
                Start=start,Expires=expires};
            var si=Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--approved-step");
            string output=Intelligence.Exchange(si,new JavaScriptSerializer().Serialize(r),6000,ct);
            if(output.StartsWith("OK "))return output.Substring(3);
            throw new Exception(output.StartsWith("ERR ")?output.Substring(4):"No readback. Check the window before retrying.");
        }
    }
    static string Execute(Order r){
        if(r==null||r.Expires<DateTime.UtcNow.Ticks||r.Expires>DateTime.UtcNow.AddSeconds(6).Ticks||r.Value==null||r.Value.Length>500)
            throw new Exception("Request expired or invalid.");
        if(!new[]{"click","turn on","turn off","select","write"}.Contains(r.Verb))throw new Exception("Unsupported action.");
        using(var p=Process.GetProcessById(r.Pid)){
            if(p.ProcessName!=r.Name||p.StartTime.ToUniversalTime().Ticks!=r.Start)throw new Exception("Application changed.");
        }
        var t=new Target{H=new IntPtr(r.Window),Pid=r.Pid,Name=r.Name,Title=r.Title,Birth=r.Start};
        var a=new Item{Key=r.Key,Name=r.Label,Kind=r.Kind,State=r.State,Area=new System.Drawing.Rectangle(r.X,r.Y,r.W,r.H)};
        Desk.Check(t);Unchanged(r.Stamp);
        using(var token=new CancellationTokenSource()){
            long left=r.Expires-DateTime.UtcNow.Ticks;if(left<=0)throw new Exception("Step expired.");
            token.CancelAfter(TimeSpan.FromTicks(left));
            return r.Verb=="write"?Flow.Write(t,a,r.Value,token.Token,r.Stamp):Desk.Act(t,a,r.Verb,token.Token,r.Stamp);
        }
    }
    public static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!FromStudio())return 1;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string request=Console.ReadLine();if(request==null||request.Length>32000)return 1;
            var r=new JavaScriptSerializer().Deserialize<Order>(Encoding.UTF8.GetString(Convert.FromBase64String(request)));
            string status=Execute(r);Console.WriteLine("OK "+status);return 0;
        }catch(Exception ex){Console.WriteLine("ERR "+ex.Message);return 0;}
    }
}
}


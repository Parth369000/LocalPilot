using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LocalPilot {
// Separate entry point. No interactive Studio startup, user preferences or live audio.
internal static class RouteTests {
    [STAThread] public static int Main(string[] args){
        if(args.Length!=1)return 2;
        if(new[]{"--practice","--scroll-fixture","--reveal-fixture"}.Contains(args[0])&&Console.IsInputRedirected&&Executor.FromStudio())
            Task.Run((Action)ReturnForTyping);
        if(new[]{"--practice","--scroll-fixture","--observe-window","--approved-step","--scroll-worker","--policy-test","--direct-test"}.Contains(args[0]))
            return Program.Main(args);
        if(args[0]=="--automation-test")return Offline();
        if(args[0]=="--voice-plan-test")return VoicePlanTests.Run();
        Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if(args[0]=="--route-test"||args[0]=="--review-timeout-test")return Shell.StudioTests(args[0]=="--review-timeout-test");
        if(args[0]=="--reveal-fixture")return Reveal();
        return 2;
    }
    // The foreground fixture can voluntarily hand back to its own verified parent
    // for the next typed command. Neither process requests focus from a third app.
    internal static void ReturnForTyping(){
        string line;
        while((line=Console.ReadLine())!=null){
            long handle;uint stamp;
            var parts=line.Split(' ');
            if(parts.Length!=2||!Int64.TryParse(parts[0],out handle)||!UInt32.TryParse(parts[1],out stamp))return;
            var owner=Desk.Windows().SingleOrDefault(x=>x.H.ToInt64()==handle&&
                (x.Title=="LocalPilot disposable route checks"||x.Title=="LocalPilot  /  Review"));
            if(owner==null)return;
            using(var p=Process.GetProcessById(owner.Pid))using(var me=Process.GetCurrentProcess()){
                if(p.MainModule.FileName!=me.MainModule.FileName||me.MainWindowHandle==IntPtr.Zero||
                   Desk.GetForegroundWindow()!=me.MainWindowHandle||Executor.Stamp()!=stamp)return;
                Desk.Check(owner);
                Desk.SetForegroundWindow(owner.H);
            }
        }
    }
    internal const string RevealTitle="LocalPilot disposable form";
    static int Reveal(){
        var w=new System.Windows.Forms.Form{Text=RevealTitle,ClientSize=new Size(375,265)};
        var show=new System.Windows.Forms.CheckBox{Text="Show options",Bounds=new Rectangle(20,20,230,45)};
        var extra=new System.Windows.Forms.CheckBox{Text="Extra hints",Bounds=new Rectangle(20,70,230,45),Visible=false};
        show.CheckedChanged+=(s,e)=>extra.Visible=show.Checked;
        var edit=new System.Windows.Forms.TextBox{AccessibleName="Draft",Bounds=new Rectangle(20,135,300,35)};
        var sensitive=new System.Windows.Forms.TextBox{AccessibleName="Passcode",Bounds=new Rectangle(20,185,300,35)};
        edit.KeyDown+=(s,e)=>{if(e.KeyCode==System.Windows.Forms.Keys.Enter)w.Text="Unexpected Enter";};
        w.Controls.AddRange(new System.Windows.Forms.Control[]{show,extra,edit,sensitive});
        System.Windows.Forms.Application.Run(w);
        return 0;
    }
    static int Offline(){
        var log=new List<string>();
        Action<bool,string> check=(ok,label)=>log.Add((ok?"PASS  ":"FAIL  ")+label);
        try{
            FileRouteTests.Run(check);
            foreach(string line in new[]{"search for file invoice on Google","search file receipt on YouTube"}){
                var c=Command.Parse(line);
                check(c.Kind=="Files"&&c.Value==line.Substring(line.IndexOf("file ")+5),"Explicit file request stays local: "+line);
            }
            var web=Command.Parse("search for jazz on YouTube");
            check(web.Kind=="Web"&&web.Label=="YouTube"&&Shell.NeedsReview(web),"Actual site request still goes to review");
            foreach(var line in new[]{"searchful green teeth","c for gn te","open not paid"}){
                var c=Command.Parse(line);
                check(!c.Explicit||Shell.NeedsReview(c),"Uncertain transcript cannot auto-dispatch: "+line);
            }
            var field=Command.Parse("please type alpha  beta into the Draft field");
            check(field.Kind=="Field"&&field.Value=="alpha  beta"&&field.FieldName=="Draft","Direct preserves literal draft spacing");
            check(!Command.Parse("type alpha\nbeta into the Draft field").Explicit,"No conversion of multiline input into a field action");
            check(Command.Parse("take a note hello  world").Value=="hello  world","Literal note spacing");
            var t=new Target{Name="Fixture",Title="Test",Pid=3,H=new IntPtr(4),Birth=5};
            var item=new Item{Name="Quiet hours",Kind="CheckBox",Key="q",Area=new Rectangle(5,5,90,30),State="Off"};
            var other=new Item{Name=item.Name,Kind=item.Kind,Key="other",Area=item.Area,State="Off"};
            var follow=Shell.FollowControl("turn on Quiet hours",t,item);
            check(follow.Bound==t&&follow.Expected==item&&Rejects(()=>Desk.Fresh(new List<Item>{other},follow.Expected)),
                  "Follow-up keeps the original control identity through replanning");
            check(Desk.FreshForAction(new List<Item>{item},item)==item,"A unique unchanged control remains eligible");
            check(Rejects(()=>Desk.FreshForAction(new List<Item>{item,other},item)),"Duplicate appearing in the last worker scan prevents action");
            var duplicate=new Item{Name="DRAFT",Kind="Edit",Key="other"};
            var draft=new Item{Name="Draft",Kind="Edit",Key="draft"};
            check(Rejects(()=>Desk.FreshForAction(new List<Item>{draft,duplicate},draft)),"Duplicate draft blocks a late write");
            var windows=new List<Target>{new Target{Name=t.Name,Title=t.Title,Pid=t.Pid,H=t.H,Birth=6}};
            check(Rejects(()=>WindowAgent.Resolve(windows,"",t)),"Reused window handle with new birth rejected");
            AppSequenceCases.Run(check);
        }catch(Exception e){check(false,e.ToString());}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"automation-tests.txt"),log);
        return log.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    static bool Rejects(Action act){
        try{act();return false;}catch(Exception e){return e.GetType()==typeof(Exception);}
    }
}
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class AppSequenceCases {
    enum Scenario { Normal, Existing, Multiple, Stale, Untrusted, Replaced, LostFocus, Takeover, Stop }

    // Every process and window operation is confined to this in-memory inventory.
    sealed class Fixture : AppSequence.IPlatform {
        internal readonly List<string> Events=new List<string>();
        readonly List<Target> windows=new List<Target>();
        readonly Scenario scenario;
        readonly CancellationTokenSource stop;
        IntPtr foreground;
        int observations;

        internal Fixture(Scenario mode,CancellationTokenSource source){
            scenario=mode;stop=source;
            if(mode==Scenario.Existing)windows.Add(Window("calc",1));
        }
        static Target Window(string name,int id){
            return new Target{H=new IntPtr(id),Pid=100+id,Birth=DateTime.UtcNow.Ticks,Name=name,Title="Fixture "+id};
        }
        public List<Target> Windows(){
            if(scenario==Scenario.Replaced&&windows.Count>0&&++observations==2){
                var old=windows[0];
                windows[0]=new Target{H=old.H,Pid=old.Pid,Birth=old.Birth,Name=old.Name,Title="Different document"};
            }
            return new List<Target>(windows);
        }
        public bool Exists(string path){return true;}
        public string Image(Target t){
            return Path.Combine(scenario==Scenario.Untrusted?@"C:\Fixture":Environment.SystemDirectory,t.Name+".exe");
        }
        public void Start(string path){
            var name=Path.GetFileNameWithoutExtension(path);
            Events.Add("open "+name);
            var t=Window(name,windows.Count+1);
            if(scenario==Scenario.Stale)t.Birth=1;
            windows.Add(t);
            if(scenario==Scenario.Multiple)windows.Add(Window(name,2));
            foreground=t.H;
        }
        public IntPtr Foreground(){return foreground;}
        public void Check(Target t){
            if(!windows.Contains(t))throw new Exception("Unknown fixture target");
            if(scenario==Scenario.LostFocus)foreground=IntPtr.Zero;
        }
        public void CheckInput(){
            if(scenario==Scenario.Takeover&&Events.Count==2)throw new Exception("Fixture input changed");
        }
        public Task Arrange(Command action,Target t,CancellationToken ct,uint stamp){
            if(ct!=stop.Token||stamp!=42||foreground!=t.H||!windows.Contains(t)||!action.Value.EndsWith("|"))
                throw new Exception("Wrong arrangement target or authorization");
            Events.Add(action.Label+" "+t.Name);
            if(scenario==Scenario.Stop)stop.Cancel();
            return Task.FromResult(0);
        }
    }
    const string One="open Notepad then maximize it";
    const string Two="open Notepad then maximize it and open Calculator then restore it";
    static bool Case(Scenario mode,string text,string events,string expectedError){
        using(var stop=new CancellationTokenSource()){
            var fixture=new Fixture(mode,stop);
            var plan=AppSequence.Plan(Command.Parse(text));
            string failure="";bool verified=false;
            try{
                Task.Run(()=>AppSequence.Execute(plan,fixture,stop.Token,42,fixture.CheckInput,
                    (title,detail)=>{if(title=="App steps verified")verified=true;})).GetAwaiter().GetResult();
            }catch(OperationCanceledException){failure=stop.IsCancellationRequested?"stopped":"unexpected cancellation";}
            catch(Exception e){failure=e.Message;}
            return String.Join(",",fixture.Events)==events&&verified==(expectedError=="")&&
                (expectedError==""?failure=="":failure.StartsWith(expectedError,StringComparison.Ordinal));
        }
    }
    internal static void Run(Action<bool,string> check){
        const string arranged="open notepad,Maximize notepad";
        check(Case(Scenario.Normal,One,arranged,""),"App sequence verifies a single new window before arranging it");
        check(Case(Scenario.Normal,Two,arranged+",open calc,Restore calc",""),"App sequence opens and arranges two windows once in order");
        check(Case(Scenario.Existing,Two,"","Calculator has an existing window"),"Pre-existing second app blocks both launches");
        check(Case(Scenario.Multiple,Two,"open notepad","Cannot identify a unique"),"Ambiguous discovery stops before arrangement");
        foreach(var mode in new[]{Scenario.Stale,Scenario.Untrusted,Scenario.Replaced})
            check(Case(mode,Two,"open notepad","The new Notepad window could not be verified"),mode+" window stops the app sequence");
        check(Case(Scenario.LostFocus,Two,"open notepad","The active window changed"),"Lost foreground blocks arrangement and second launch");
        check(Case(Scenario.Takeover,Two,arranged,"Fixture input changed"),"User takeover blocks the next launch");
        check(Case(Scenario.Stop,Two,arranged,"stopped"),"Stop after first arrangement prevents second launch and completion");
    }
}
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LocalPilot {
internal static class PolicyTests {
    static bool Reject(Action work){try{work();return false;}catch(Exception){return true;}}
    // Synthetic state only. No windows, model processes, microphone, OCR or web calls.
    internal static int Run(){
        var lines=new List<string>();
        Action<bool,string> check=(ok,what)=>{if(!ok)throw new Exception(what);lines.Add("PASS  "+what);};
        try{
            SpeechRepairTests.Run(check);
            GroundingTests.Run(check);
            foreach(var s in new[]{"random private phrase","copy my files","open cmd.exe","delete all files","https://invalid.example/"}){
                var request=Command.Parse(s);
                check(request.Kind=="Help"&&!request.Explicit,"Unmarked or unsupported input remains local");
            }
            foreach(var s in new[]{"google jazz","youtube music","open chrome and search for jazz","open gmail","take a note hello"}){
                check(Shell.NeedsReview(Command.Parse(s)),"Review required for "+s);
            }
            check(Command.Parse("ask window which options are on").Kind=="ScreenAsk","Window questions use a selected target");
            var t=new Target{Name="Fixture"};
            var toggle=new Item{Key="c",Kind="CheckBox",Name="Focus mode",Area=new Rectangle(20,20,180,40),State="Off"};
            var increase=new Item{Key="i",Kind="Button",Name="Increase",Area=new Rectangle(20,85,180,40),State=""};
            var items=new List<Item>{toggle,increase};
            var plan=Flow.Plan(t,"turn on Focus mode then click Increase",items);
            check(plan.Count==2&&plan[0].Control==toggle&&plan[1].Control==increase,"Practice order");
            check(Reject(()=>Flow.Plan(t,"click increment",items)),"No synonym dispatch");
            check(Reject(()=>Flow.Plan(t,"click Increase then turn on Focus mode",items)),"No click as an unverified intermediate step");
            check(Reject(()=>Flow.Plan(t,"click Send",new List<Item>{new Item{Name="Send",Kind="Button"}})),"Consequential control blocked");
            var before=new Observation{Controls=items,Text=new List<Item>(),Counter=0};
            var after=new Observation{Controls=new List<Item>{new Item{Key="c",Name="Focus mode",Kind="CheckBox",State="On",Area=toggle.Area},increase},Counter=1};
            check(PlanChecks.Verify(plan[0],before,after,true).StartsWith("Verified"),"State readback");
            check(Reject(()=>PlanChecks.Verify(plan[0],before,before,true)),"Unchanged checkbox cannot verify");
            check(PlanChecks.Verify(plan[1],before,after,true).Contains("0 → 1"),"Practice count change");
            check(Reject(()=>PlanChecks.Verify(plan[1],before,before,true)),"No success on unchanged practice count");
            check(PlanChecks.Verify(plan[1],before,after,false).Contains("unverified"),"Changed UI alone does not prove a general click");
            var wrong=new Observation{Visual=true,Controls=items,Text=new List<Item>{new Item{Name="Remove",Kind="Text",Area=new Rectangle(30,90,65,24)}}};
            check(Reject(()=>PlanChecks.Review(plan,wrong)),"Conflicting visible label");
            check(Reject(()=>PlanChecks.Validate(plan[0],after,before)),"Unexpected state change before dispatch");
            using(var stopped=new CancellationTokenSource()){
                stopped.Cancel();
                check(Reject(()=>Observation.Take(t,true,stopped.Token)),"Stop prevents starting an observation");
            }
            return 0;
        }catch(Exception e){lines.Add("FAIL  "+e.Message);return 1;}
        finally{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"policy-tests.txt"),lines);}
    }
}
}

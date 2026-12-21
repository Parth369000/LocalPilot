using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
namespace LocalPilot {
internal static class PlanChecks {
    internal static string Review(List<Step> steps,Observation seen){
        var lines=new List<string>();
        foreach(var s in steps){
            string evidence=seen.Visual?Grounding.Check(s.Control,seen.Text):"off";
            if(evidence=="conflict")throw new Exception("Screen text disagrees with "+s.Control.Name+". Check the window manually.");
            lines.Add((lines.Count+1)+".  "+s.Title+"  ·  "+s.Control.Kind+
                (String.IsNullOrEmpty(s.Control.State)?"":" ("+s.Control.State+")")+
                (seen.Visual?"  ·  OCR "+evidence:""));
        }
        return String.Join("\n",lines);
    }
    internal static void Validate(Step s,Observation frame,Observation initial){
        var a=Desk.Fresh(frame.Controls,s.Control);
        if(frame.Controls.Count(x=>x.Name.Equals(a.Name,StringComparison.OrdinalIgnoreCase))!=1)
            throw new Exception("Control label is no longer unique. Nothing further sent.");
        if(frame.Visual!=initial.Visual)throw new Exception("Observation permissions changed.");
        if(!frame.Visual)return;
        string now=Grounding.Check(a,frame.Text);
        if(now=="conflict"||(Grounding.Check(a,initial.Text)=="confirmed"&&now!="confirmed"))
            throw new Exception("Visible evidence changed. Check the window manually.");
    }
    internal static string Verify(Step step,Observation before,Observation after,bool practice){
        if(step.Verb=="click"){
            if(practice&&(step.Control.Name=="Increase"||step.Control.Name=="Decrease")&&before.Counter.HasValue&&after.Counter.HasValue){
                int delta=step.Control.Name=="Increase"?1:-1;
                if(after.Counter!=before.Counter+delta)throw new Exception("Counter did not change as expected. No retry.");
                return "Verified counter "+before.Counter+" → "+after.Counter+".";
            }
            bool changed=!before.Controls.Select(x=>x.Key+"|"+x.State).SequenceEqual(after.Controls.Select(x=>x.Key+"|"+x.State));
            bool visible=before.Visual&&!before.Text.Select(x=>x.Name).SequenceEqual(after.Text.Select(x=>x.Name));
            return "Invoked once. "+(visible?"Visible text changed. ":changed?"Controls changed. ":"")+"Outcome unverified. Inspect the app.";
        }
        string wanted=step.Verb=="select"?"Selected":step.Verb=="turn on"?"On":"Off";
        var matches=after.Controls.Where(a=>a.Key==step.Control.Key&&a.Name==step.Control.Name&&a.Kind==step.Control.Kind).ToList();
        if(matches.Count!=1||matches[0].State!=wanted||after.Visual&&Grounding.Check(matches[0],after.Text)=="conflict")
            throw new Exception("The requested state was not confirmed for "+step.Control.Name+". No retry.");
        return "Verified "+step.Control.Name+" · "+wanted+".";
    }
}
internal sealed partial class Shell {
    uint acceptedInput;
    void EndVoiceForReview(){
        if(mic==null)return;
        var old=mic;mic=null;LoopEnd();old.Dispose();Footer();
    }
    async Task<uint> ReturnToTarget(Target t,CancellationToken ct){
        uint stamp=acceptedInput;
        ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);Desk.Check(t);
        if(Desk.GetForegroundWindow()!=hwnd&&Desk.GetForegroundWindow()!=t.H)
            throw new Exception("Focus changed after review. Nothing sent.");
        Desk.SetForegroundWindow(t.H);await Task.Delay(200,ct);
        Executor.Unchanged(stamp);Desk.Check(t);
        if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Could not focus the reviewed window.");
        return stamp;
    }
    async Task<string> PerformPlan(Target t,List<Step> steps,Observation initial,int v,CancellationToken ct,bool allowPractice,uint originalStamp){
        if(!registered)throw new Exception("Global Stop unavailable. Close other copies before running steps.");
        bool practice=Observation.Practice(t);
        var details=PlanChecks.Review(steps,initial);
        uint stamp=originalStamp;
        if(!allowPractice||!practice||!ControlAgent.Automatic(steps)){
            ct.ThrowIfCancellationRequested();
            if(!Approve(t.Name+"  /  "+t.Title+"\n"+EvidenceSummary(initial)+"\n\n"+details+
              (steps.Any(s=>s.Verb=="click")?"\n\nCheck the final click yourself if its effect cannot be verified.":""))||rev!=v)
                throw new OperationCanceledException("Review cancelled. Nothing sent.");
            stamp=await ReturnToTarget(t,ct);
        }else Executor.Unchanged(stamp);
        var age=Stopwatch.StartNew();string result="";int sent=0;
        try{
            foreach(var step in steps){
                if(age.Elapsed.TotalSeconds>75)throw new Exception("Plan expired.");
                ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
                if(Desk.GetForegroundWindow()!=t.H)throw new Exception("User changed windows.");
                Report("Checking "+(sent+1)+" of "+steps.Count,step.Title);
                var before=await Observe(t,v,ct);
                PlanChecks.Validate(step,before,initial);
                ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
                if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window changed.");
                Report("Acting "+(sent+1)+" of "+steps.Count,step.Title+" · "+shortcut+" stops pending steps");
                string response=await Task.Run(()=>Executor.Dispatch(t,step.Control,step.Verb,"",stamp,ct),ct);
                sent++;ct.ThrowIfCancellationRequested();
                if(step.Verb!="click"&&!response.StartsWith("Verified"))throw new Exception(response);
                Report("Verifying "+sent+" of "+steps.Count,step.Title);
                await Task.Delay(step.Verb=="click"?280:120,ct);
                Executor.Unchanged(stamp);
                if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus during readback.");
                var after=await Observe(t,v,ct);
                Executor.Unchanged(stamp);
                result=PlanChecks.Verify(step,before,after,practice);
                if(mode!="Direct")Fill(after.Controls);
            }
            return sent+" step(s) · "+result;
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){throw new Exception(ex.Message+" Check completed actions. No automatic retry.");}
    }
}
}

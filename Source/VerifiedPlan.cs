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
    static Item SameControl(Step s,Observation frame,Observation initial){
        var old=s.Control;
        var hits=frame.Controls.Where(x=>String.Equals(x.Name,old.Name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(hits.Count!=1||String.IsNullOrEmpty(old.Key)||hits[0].Key!=old.Key||
           hits[0].Kind!=old.Kind||hits[0].Name!=old.Name||hits[0].Area!=old.Area)
            throw new Exception("Control moved, changed or became ambiguous. Check the window.");
        var a=hits[0];
        if(frame.Visual!=initial.Visual)throw new Exception("Observation permissions changed.");
        if(!frame.Visual)return a;
        string now=Grounding.Check(a,frame.Text);
        if(now=="conflict"||(Grounding.Check(old,initial.Text)=="confirmed"&&now!="confirmed"))
            throw new Exception("Visible evidence changed. Check the window manually.");
        return a;
    }
    internal static void Validate(Step s,Observation frame,Observation initial){
        if(SameControl(s,frame,initial).State!=s.Control.State)
            throw new Exception("Control state changed before dispatch. Review again.");
    }
    internal static void ValidatePlan(List<Step> plan,int completed,Observation frame,Observation initial){
        // All steps in a single review were visible together. Do not proceed
        // if a prior effect reverted or a later control already changed.
        for(int i=0;i<plan.Count;i++){
            if(i<completed)Verify(plan[i],initial,frame,false);
            else Validate(plan[i],frame,initial);
        }
    }
    internal static bool CounterAction(Step step,bool practice){
        return practice&&step.Verb=="click"&&(step.Control.Name=="Increase"||step.Control.Name=="Decrease");
    }
    // Only an unchanged, positively identified control is eligible for another read.
    // An unexpected effect, lost permission or conflicting evidence ends the plan.
    static string Result(Step step,Observation before,Observation after,bool practice){
        if(before.Visual!=after.Visual)throw new Exception("Observation permissions changed.");
        if(step.Verb=="click"){
            if(CounterAction(step,practice)){
                SameControl(step,after,before);
                if(!before.Counter.HasValue||!after.Counter.HasValue)
                    throw new Exception("Practice counter unavailable. Check the window.");
                if(after.Counter==before.Counter)return null;
                int delta=step.Control.Name=="Increase"?1:-1;
                if(after.Counter.Value!=(long)before.Counter.Value+delta)
                    throw new Exception("Counter did not change as expected.");
                return "Verified counter "+before.Counter+" → "+after.Counter+".";
            }
            bool changed=!before.Controls.Select(x=>x.Key+"|"+x.State).SequenceEqual(after.Controls.Select(x=>x.Key+"|"+x.State));
            bool visible=before.Visual&&!before.Text.Select(x=>x.Name).SequenceEqual(after.Text.Select(x=>x.Name));
            return "Invoked once. "+(visible?"Visible text changed. ":changed?"Controls changed. ":"")+"Outcome unverified. Inspect the app.";
        }
        string wanted=step.Verb=="select"?"Selected":step.Verb=="turn on"?"On":step.Verb=="turn off"?"Off":null;
        if(wanted==null)throw new Exception("Unsupported verification request.");
        var current=SameControl(step,after,before);
        if(current.State==step.Control.State)return null;
        if(current.State!=wanted)throw new Exception("Unexpected state for "+step.Control.Name+".");
        return "Verified "+step.Control.Name+" · "+wanted+".";
    }
    internal static string Verify(Step step,Observation before,Observation after,bool practice){
        var result=Result(step,before,after,practice);
        if(result==null)throw new Exception("No confirmed change for "+step.Control.Name+".");
        return result;
    }
    // No action callback is available here. A slow app can receive at most one
    // invocation even when all three post-action observations are needed.
    internal static async Task<string> WaitForEffect(Step step,Observation before,bool practice,
        Func<int,CancellationToken,Task<Observation>> read,CancellationToken ct){
        using(var budget=CancellationTokenSource.CreateLinkedTokenSource(ct,CancellationToken.None)){
            int limit=before.Visual?5000:3000;
            var clock=Stopwatch.StartNew();
            budget.CancelAfter(limit);
            var previous=before;
            try{
                foreach(int delay in new[]{step.Verb=="click"?180:50,220,420}){
                    budget.Token.ThrowIfCancellationRequested();
                    var frame=await read(delay,budget.Token);
                    budget.Token.ThrowIfCancellationRequested();
                    if(clock.ElapsedMilliseconds>=limit)break;
                    if(frame==null||frame==previous||frame==before)throw new Exception("A fresh observation is required.");
                    previous=frame;
                    string result=Result(step,before,frame,practice);
                    if(result!=null)return result;
                }
            }catch(Exception){
                ct.ThrowIfCancellationRequested();
                if(!budget.IsCancellationRequested)throw;
            }
        }
        ct.ThrowIfCancellationRequested();
        throw new Exception("Timed out waiting for "+step.Control.Name+". Outcome unverified.");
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
    void CheckPlan(Target t,int v,uint stamp,bool visual,Stopwatch age,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(v!=rev)throw new OperationCanceledException();
        if(!registered||age.Elapsed.TotalSeconds>=75)throw new Exception("Plan expired or Stop unavailable.");
        if(visual!=(visualTarget!=null)||visual&&(!Same(t,visualTarget)||screenAge.Elapsed.TotalSeconds>=60))
            throw new Exception("Screen permission expired or changed.");
        Executor.Unchanged(stamp);Desk.Check(t);
        if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus.");
    }
    async Task<string> PerformPlan(Target t,List<Step> steps,Observation initial,int v,CancellationToken ct,bool allowPractice,uint originalStamp,string overview=null,List<string> finished=null,Stopwatch approved=null){
        ct.ThrowIfCancellationRequested();
        if(v!=rev)throw new OperationCanceledException();
        // "approved" is the running clock of a review that already listed exactly these steps in this window.
        if(allowPractice||approved!=null)Executor.Unchanged(originalStamp);else originalStamp=Settled(originalStamp).Value; // a review follows
        if(!registered)throw new Exception("Global Stop unavailable. Close other copies before running steps.");
        bool practice=Observation.Practice(t);
        var details=PlanChecks.Review(steps,initial);
        if(overview!=null)details=overview+"\n\n"+details;
        uint stamp=originalStamp;
        if(approved==null&&(!allowPractice||!practice||!ControlAgent.Automatic(steps))){
            ct.ThrowIfCancellationRequested();
            if(!Approve(t.Name+"  /  "+t.Title+"\n"+EvidenceSummary(initial)+"\n\n"+details+
              (steps.Any(s=>s.Verb=="click")?"\n\nCheck the final click yourself if its effect cannot be verified.":""))||rev!=v)
                throw new OperationCanceledException("Review cancelled. Nothing sent.");
            stamp=await ReturnToTarget(t,ct);
        }else Executor.Unchanged(stamp);
        var age=approved??Stopwatch.StartNew();string result="";int sent=0;
        try{
            foreach(var step in steps){
                await WaitForSpeech(ct);
                CheckPlan(t,v,stamp,initial.Visual,age,ct);
                Report("Checking "+(sent+1)+" of "+steps.Count,step.Title);
                var before=await Observe(t,v,ct);
                // The user started speaking meanwhile. Hear them out, then look again.
                if(await WaitForSpeech(ct)){CheckPlan(t,v,stamp,initial.Visual,age,ct);before=await Observe(t,v,ct);}
                if(finished!=null&&sent>0){
                    // An earlier step may have rearranged the window. What is done must still hold.
                    // The rest is then not sent, and the goal looks again and asks again.
                    for(int i=0;i<sent;i++)PlanChecks.Verify(steps[i],initial,before,false);
                    try{PlanChecks.ValidatePlan(steps,sent,before,initial);}
                    catch(Exception){return sent+" step(s) · Window changed. Looking again.";}
                }else PlanChecks.ValidatePlan(steps,sent,before,initial);
                if(PlanChecks.CounterAction(step,practice)&&!before.Counter.HasValue)
                    throw new Exception("Could not read the initial practice count. Button skipped.");
                CheckPlan(t,v,stamp,initial.Visual,age,ct);
                Report("Acting "+(sent+1)+" of "+steps.Count,step.Title+" · "+shortcut+" stops pending steps");
                long left=TimeSpan.FromSeconds(75).Ticks-age.Elapsed.Ticks;
                if(initial.Visual)left=Math.Min(left,TimeSpan.FromSeconds(60).Ticks-screenAge.Elapsed.Ticks);
                long deadline=DateTime.UtcNow.Ticks+left;
                // Dispatch throws for worker errors. Its immediate state probe may
                // be premature. Only the independent fresh read below can advance.
                var log=running;string did=step.Verb+" "+step.Control.Name;
                if(log!=null)log.Sent=did;
                await Task.Run(()=>Executor.Dispatch(t,step.Control,step.Verb,"",stamp,ct,deadline),ct);
                sent++;
                CheckPlan(t,v,stamp,initial.Visual,age,ct);
                Report("Verifying "+sent+" of "+steps.Count,step.Title);
                Observation after=null;
                result=await PlanChecks.WaitForEffect(step,before,practice,async (delay,token)=>{
                    await Task.Delay(delay,token);
                    CheckPlan(t,v,stamp,initial.Visual,age,token);
                    after=await Observe(t,v,token);
                    CheckPlan(t,v,stamp,initial.Visual,age,token);
                    return after;
                },ct);
                CheckPlan(t,v,stamp,initial.Visual,age,ct);
                if(!simulating&&allowPractice&&Same(t,labTarget)&&step==steps.Last()&&
                    PassedExercise(practice,step.Verb=="click"&&step.Control.Name=="Increase",before.Counter,after.Counter)){
                    var signal=mic==null?"":mic.InputHint+" · ";
                    Stop();
                    Status("Voice test passed",signal+"Increase verified once · Count 0 → 1 · Microphone off");
                    return "Verified practice counter 0 → 1.";
                }
                if(finished!=null)finished.Add(step.Title);
                if(log!=null){log.Done.Add(did);log.Sent=null;}
                if(mode!="Direct")Fill(after.Controls);
            }
            return sent+" step(s) · "+result;
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){throw new Exception(ex.Message+" Check completed actions. No automatic retry.");}
    }
}
}

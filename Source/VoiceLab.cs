using System;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
namespace LocalPilot {
internal sealed partial class Shell{
    Target labTarget;
    bool simulating;
    // Only an actual dispatch with verified readback can pass a human trial.
    // Looking at Count 1 alone could misattribute a manual click to the microphone.
    void HumanLab(){
        if(!voiceAllowed||settingUp){OpenSetup();return;}
        if(labTarget!=null||review||busy||dispatching)return;
        Lab(false);
    }
    static string ExerciseWords(string lang){
        return lang=="gu"?"વધારો પર ક્લિક કરો":lang=="hi"?"बढ़ाओ पर क्लिक करो":"click increase";
    }
    internal static bool PassedExercise(bool fixture,bool increase,int? before,int? after){
        return fixture&&increase&&before==0&&after==1;
    }
    async void Lab(bool automated){
        var log=new List<string>();Process practice=null;
        bool passed=false;
        if(!automated&&!voiceAllowed){OpenSetup();return;}
        RevokeScreen();Mode("Direct");int v=rev;
        try{
            if(!registered)throw new Exception("Close other instances for the stop shortcut.");
            if(automated){voiceAllowed=true;Switch("en");v=rev;}
            practice=Process.Start(Assembly.GetExecutingAssembly().Location,"--practice");
            Target t=null;
            for(int i=0;i<45&&t==null;i++){
                await Task.Delay(100);if(v!=rev)return;
                t=Desk.Windows().FirstOrDefault(a=>a.Pid==practice.Id&&a.Title=="LocalPilot practice");
            }
            if(t==null)throw new Exception("The test window did not start.");
            Desk.SetForegroundWindow(t.H);await Task.Delay(350);if(v!=rev)return;
            if(Desk.GetForegroundWindow()!=t.H){
                Status("Select LocalPilot practice","Click the practice title bar within eight seconds. The microphone is still off.");
                for(int i=0;i<40&&Desk.GetForegroundWindow()!=t.H;i++){
                    await Task.Delay(200);if(v!=rev)return;
                    Desk.Check(t);
                }
            }
            if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Practice needs focus. No voice task was sent.");
            simulating=automated;
            BeginVoice(true);
            v=rev;
            if(mic==null)throw new Exception(L("Status").Text);
            labTarget=t;
            string example=ExerciseWords(language);
            if(!automated){
                // Keep hands-free scoped to the new fixture even when Auto actions is enabled.
                string instruction="Say “"+example+"” once, then pause. Keep this window in front.";
                caption.Text=instruction;Status("Voice test",instruction);return;
            }
            string tip="Practice only · Say “"+example+"”";
            caption.Text=tip;Status("Voice test",tip+" and watch the counter. Say stop to end.");
            var session=mic;
            if(!HandleSpeechControl("pause listening",true)||!HandleSpeechControl("click increase",true)||!paused)throw new Exception("Pause failed");
            if(!HandleSpeechControl("resume listening",true)||paused)throw new Exception("Resume failed");
            log.Add("PASS  Pause ignored a command and resume re-enabled tasks");
            foreach(string phrase in new[]{"turn on focus mode","click increase"}){
                int stamp=lastLine;
                await Task.Run(()=>VoiceActionTest.Feed(session,phrase));
                for(int j=0;j<160&&v==rev&&(lastLine==stamp||dispatching);j++)await Task.Delay(100);
                if(v!=rev||lastLine!=stamp+1||dispatching||L("State").Text!="Window action")throw new Exception("Dispatch failed "+phrase+" / "+L("State").Text+" / "+L("Status").Text);
                bool verified=await Task.Run(()=>phrase=="click increase"?AutomationElement.FromHandle(t.H).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"Count   /   1"))!=null:Desk.Scan(t,CancellationToken.None).Any(x=>x.Name=="Focus mode"&&x.State=="On"));
                if(!verified)throw new Exception("Readback failed for "+phrase);
                log.Add("PASS  WPF hands-free automatically ran "+phrase+" exactly once and verified the outcome");
            }
            if(mic!=session)throw new Exception("Listening ended too early");
            foreach(string line in new[]{"where is Quiet hours","turn it on"}){
                DispatchSpeech(line,v,t.H);
                for(int j=0;j<100&&v==rev&&dispatching;j++)await Task.Delay(80);
                if(v!=rev||dispatching||L("State").Text!=(line.StartsWith("where")?"Highlighted":"Window action"))throw new Exception("Context "+L("Status").Text);
            }
            if(!Desk.Scan(t,CancellationToken.None).Any(x=>x.Name=="Quiet hours"&&x.State=="On"))throw new Exception("Follow-up state missing");
            log.Add("PASS  Context routing highlighted a control and applied a follow-up in the same window");
            DispatchSpeech("turn off Focus mode then turn off Quiet hours then click Decrease",v,t.H);
            for(int j=0;j<200&&v==rev&&dispatching;j++)await Task.Delay(90);
            var endState=await Task.Run(()=>Observation.Take(t,false,CancellationToken.None));
            if(v!=rev||dispatching||endState.Counter!=0||endState.Controls.Count(x=>(x.Name=="Focus mode"||x.Name=="Quiet hours")&&x.State=="Off")!=2)
                throw new Exception("Three-step automatic practice verification failed. "+L("Status").Text);
            log.Add("PASS  Three steps verified in one Direct request, including the counter readback");
            // Exercise the actual transcript handler, including the two screenshot failures.
            int serial=session.LastSerial+1;
            string previous=input.Text;
            session.LastSerial=serial++;session.LastTruncated=true;session.Transcript("you",true);
            await Task.Delay(150);
            if(input.Text!=previous||paused||session!=mic||v!=rev)throw new Exception("Clipped filler replaced a complete request.");
            session.LastSerial=serial++;session.LastTruncated=true;session.Transcript("click Increase",true);
            await Task.Delay(180);
            if(paused||dispatching||session!=mic||input.Text!="click Increase"||L("State").Text!="Partial transcript")
                throw new Exception("Clipped phrase was not held for review.");
            session.LastSerial=serial++;session.LastTruncated=false;session.LastInputStamp=Executor.Stamp();session.LastOrigin=t.H;
            session.Transcript("click Decrease, no actually click Increase",true);
            await Task.Delay(150);
            for(int j=0;j<120&&v==rev&&dispatching;j++)await Task.Delay(90);
            var finalState=await Task.Run(()=>Observation.Take(t,false,CancellationToken.None));
            if(finalState.Counter!=1||mic!=session||paused||v!=rev||heard==null||!heard.Text.Contains("Decrease"))
                throw new Exception("Correction did not replace the original phrase.");
            log.Add("PASS  Clipped you left words intact, incomplete click did nothing, corrected phrase ran once");
            // A missing-slot turn and its response use no browser or live input.
            labTarget=null;
            var request=Command.Parse("search for");
            var stampNow=Executor.Stamp();
            Clarify("search for",request,t.H,stampNow);
            var filled=ResumeTurn("green tea",t.H,stampNow);
            if(filled==null||!NeedsReview(filled)||!filled.Value.EndsWith("green%20tea")||pending!=null)
                throw new Exception("Two-turn review failed.");
            Clarify("search for",request,t.H,stampNow);
            if(ResumeTurn("ignored",t.H,stampNow^1u)!=null)throw new Exception("Input takeover did not invalidate the choice.");
            log.Add("PASS  Missing query completed for review. Takeover invalidated the next pending turn");
            Stop();if(mic!=null||strip!=null)throw new Exception("Stop failed");
            log.Add("PASS  The same session handled two phrases and stopped");
            passed=true;
        }catch(Exception ex){if(v==rev){Reset();Status("Test paused",ex.Message);}log.Add("FAIL  "+ex.Message);}
        finally{
            if(practice!=null){if(automated&&!practice.HasExited)practice.CloseMainWindow();practice.Dispose();}
            if(automated){
                File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"handsfree-check.txt"),log);
                Application.Current.Shutdown(passed?0:1);
            }
        }
    }
}
}

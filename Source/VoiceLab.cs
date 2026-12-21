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
    async void HumanLab(){
        if(!voiceAllowed||settingUp){OpenSetup();return;}
        if(labTarget!=null)return;
        Lab(false);
        for(int i=0;i<70&&labTarget==null;i++)await Task.Delay(100);
        var t=labTarget;if(t==null)return;

        int start=lastLine;
        try{
            for(int i=0;i<450&&labTarget==t&&mic!=null;i++){

                if(lastLine>start&&!dispatching){
                    start=lastLine;
                    var count=await Task.Run(()=>AutomationElement.FromHandle(t.H).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"Count   /   1")));
                    if(labTarget!=t)return;
                    if(count!=null){Stop();Status("Voice test passed","Your voice changed the counter to one. The microphone is off.");return;}
                }
                await Task.Delay(100);
            }
            if(labTarget==t){Stop();Status("Voice test ended","Microphone off.");}
        }catch{if(labTarget==t)Stop();}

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
            if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Practice needs focus. Try again.");
            simulating=automated;
            BeginVoice(true);
            v=rev;
            if(mic==null)throw new Exception(L("Status").Text);
            labTarget=t;
            string example=language=="gu"?"વધારો પર ક્લિક કરો":language=="hi"?"बढ़ाओ पर क्लिक करो":"click increase";
            string tip="Practice only · Say “"+example+"”";
            caption.Text=tip;Status("Voice test",tip+" and watch the counter. Say stop to end.");
            if(!automated)return;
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

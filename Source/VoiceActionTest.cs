using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Speech.Synthesis;
using System.Speech.AudioFormat;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
namespace LocalPilot {
internal static class VoiceActionTest {
    static byte[] Audio(string line){
        using(var stream=new MemoryStream())using(var speaker=new SpeechSynthesizer()){
            speaker.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            speaker.Speak(line);speaker.SetOutputToNull();return stream.ToArray();
        }
    }
    internal static void Feed(SpeechSession session,string line){
        var data=Audio(line);
        for(int i=0;i<data.Length;i+=1600){
            int n=Math.Min(1600,data.Length-i);var part=new byte[n];Buffer.BlockCopy(data,i,part,0,n);session.Feed(part,n);
        }
        for(int i=0;i<23;i++)session.Feed(new byte[1600],1600);
    }
    internal static int Run(){
        var log=new List<string>{"Synthesized PCM + local recognizer + verified UI automation."};
        Process child=null;
        try{
            child=Process.Start(typeof(VoiceActionTest).Assembly.Location,"--practice");
            child.WaitForInputIdle(5000);Thread.Sleep(650);
            var t=Desk.Windows().Single(x=>x.Pid==child.Id&&x.Title=="LocalPilot practice");
            Desk.SetForegroundWindow(t.H);Thread.Sleep(350);
            if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Practice requires focus.");
            var ct=CancellationToken.None;
            foreach(string line in new[]{"turn on focus mode","click increase"}){
                string received="",reason="";
                using(var wait=new ManualResetEventSlim())using(var voice=new SpeechSession("en",false)){
                    voice.Transcript=(s,f)=>{if(f)received=s;};voice.Ended=x=>{reason=x;wait.Set();};
                    voice.Start(-1);Feed(voice,line);voice.Finish();
                    if(!wait.Wait(18000))throw new Exception("Decoder timed out.");
                    if(!voice.HasAudio)throw new Exception("No synthetic audio stream.");
                    log.Add("PASS  PCM frames received");
                    if(!voice.HasSpeech)throw new Exception("Synthetic speech was silent.");
                    log.Add("PASS  Speech activity detected");
                    if(reason!="")throw new Exception("Decoder did not produce a final phrase.");
                    if(voice.LastOrigin!=t.H||Desk.GetForegroundWindow()!=t.H)throw new Exception("Focus changed.");
                }
                var request=Command.Parse(received);
                if(request.Kind!="Control"||!request.Explicit||!request.Value.Equals(line,StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Expected test command not recognized."+" Synthetic output: "+received);
                log.Add("PASS  Recognized and routed "+line);
                var steps=ControlAgent.Plan(t,request.Value,Desk.Scan(t,ct));
                if(steps.Count!=1||!ControlAgent.Automatic(steps))throw new Exception("Unexpected plan.");
                uint stamp=Executor.Stamp();
                Task.Run(()=>ControlAgent.Execute(t,steps,stamp,ct)).GetAwaiter().GetResult();
                Thread.Sleep(240);
                bool changed=line=="turn on focus mode"?Desk.Scan(t,ct).Any(x=>x.Name=="Focus mode"&&x.State=="On"):
                    AutomationElement.FromHandle(t.H).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"Count   /   1"))!=null;
                if(!changed)throw new Exception("Action did not change practice.");
                log.Add("PASS  Automatic action verified in practice for "+line);
            }
            return 0;
        }catch(Exception e){log.Add("FAIL  "+e.Message);return 1;}
        finally{
            if(child!=null){if(!child.HasExited)child.CloseMainWindow();child.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"action-check.txt"),log);
        }
    }
}
}


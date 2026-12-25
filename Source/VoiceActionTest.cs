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
    internal static byte[] Audio(string line){
        using(var stream=new MemoryStream())using(var speaker=new SpeechSynthesizer()){
            speaker.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            speaker.Speak(line);speaker.SetOutputToNull();return stream.ToArray();
        }
    }
    internal static void Feed(SpeechSession session,string line){Feed(session,Audio(line));}
    internal static void Feed(SpeechSession session,byte[] data){
        for(int i=0;i<data.Length;i+=1600){
            int n=Math.Min(1600,data.Length-i);var part=new byte[n];Buffer.BlockCopy(data,i,part,0,n);session.Feed(part,n);
        }
        for(int i=0;i<23;i++)session.Feed(new byte[1600],1600);
    }
    // Separate recognition failures from desktop focus and user takeover.
    // This mode has no action dispatcher and creates no practice windows.
    internal static int Pipeline(bool extended=false){
        var log=new List<string>();
        try{
            int misses=0;
            var phrases=extended?new[]{"search for green teeth","search for green beans","search for black coffee","open paint",
                "click decrease","turn on quiet hours","turn off focus mode","scroll up","select grid view","open downloads",
                "search for white rice","search for fresh fruit","search for electric cars","what day is it","open pictures",
                "how many buttons are visible","what is checked","what is selected","search for jazz music","stop"}:
                new[]{"click increase","turn on focus mode","open calculator","search for green tea","search for jazz","open notepad","what time is it","scroll down","turn off quiet hours","stop listening"};
            foreach(string line in phrases){
                using(var done=new ManualResetEventSlim())using(var voice=new SpeechSession("en",false,true)){
                    int count=0;string received="",error="";
                    voice.Transcript=(s,final)=>{if(final){received=s;count++;}};
                    voice.Ended=why=>{error=why;done.Set();};
                    voice.Start(-1);
                    for(int i=0;i<100&&!voice.Loaded;i++)Thread.Sleep(50);
                    if(!voice.Loaded)throw new Exception("Offline recognizer did not become ready for "+line);
                    Feed(voice,line);voice.Finish();
                    if(!done.Wait(20000)||count!=1||voice.LastTruncated||error!="")throw new Exception("Incomplete synthetic phrase "+line);
                    var c=Command.Parse(received);var expected=Command.Parse(line);
                    if(voice.LastOriginal!=null)log.Add("SECOND PASS  "+voice.LastOriginal+" => "+received+" (editor review required)");
                    log.Add("HEARD  "+line+" => "+received);
                    bool stop=SpeechIntent.SessionWord(line)=="stop";
                    bool routed=stop?SpeechIntent.SessionWord(received)=="stop":
                        c.Kind==expected.Kind&&c.Explicit&&Shell.NeedsReview(c)==Shell.NeedsReview(expected);
                    if(!stop&&c.Suggested&&c.Kind==expected.Kind&&c.Value==expected.Value&&Shell.NeedsReview(c)){
                        log.Add("REVIEW  "+line+" heard as "+received+". Right app, explicit review required.");
                        misses++;continue;
                    }
                    if(!routed||(!stop&&!String.Equals(c.Value,expected.Value,StringComparison.OrdinalIgnoreCase))){
                        log.Add("FAIL  Synthetic phrase "+line+" heard as "+received+(routed&&Shell.NeedsReview(c)?" (review still required)":""));
                        misses++;
                    }else log.Add("PASS  One final, correct route and review policy for "+line);
                }
            }
            return misses==0?0:1;
        }catch(Exception e){log.Add("FAIL  "+e.Message);return 1;}
        finally{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,extended?"extended-speech.txt":"pipeline-check.txt"),log);}
    }
    internal static int Run(){
        var log=new List<string>{"Synthesized PCM + local recognizer + verified UI automation."};
        Process child=null;
        try{
            child=Process.Start(typeof(VoiceActionTest).Assembly.Location,"--practice");
            child.WaitForInputIdle(5000);Thread.Sleep(650);
            var t=Desk.Windows().Single(x=>x.Pid==child.Id&&x.Title=="LocalPilot practice");
            Desk.SetForegroundWindow(t.H);Thread.Sleep(350);
            for(int i=0;i<40&&Desk.GetForegroundWindow()!=t.H;i++){Thread.Sleep(200);Desk.Check(t);}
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


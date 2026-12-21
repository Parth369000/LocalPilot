using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
namespace LocalPilot {
internal static class VoiceTests{
    [StructLayout(LayoutKind.Sequential,Pack=2)] struct PcmFormat {
        public ushort format,channels;public uint rate,bytes;public ushort align,bits,extra;
    }
    [DllImport("winmm.dll")] static extern int waveInOpen(IntPtr handle,uint device,ref PcmFormat format,IntPtr cb,IntPtr state,uint flags);
    public static int Run(string samples){
        int failures=0;
        var results=new List<string>{"LocalPilot 0.8 | Offline speech checks","No live microphone captured. Playback uses PCM files in memory."};
        Action<string,bool> ok=(msg,yes)=>{results.Add((yes?"PASS   ":"FAIL   ")+msg);if(!yes)failures++;};
        try{
            var devices=AudioDevice.List();
            results.Add(devices.Count+" input endpoints detected");
            if(devices.Count>0){
                var fmt=new PcmFormat{format=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
                int r=waveInOpen(IntPtr.Zero,(uint)devices[0].Number,ref fmt,IntPtr.Zero,IntPtr.Zero,1);
                ok("First input accepts 16 kHz PCM format (Windows WAVE_FORMAT_QUERY), result "+r,r==0);
            }
            var items=new List<Item>{new Item{Name="Focus mode",Key="f",State="Off",Kind="CheckBox"},new Item{Name="Increase",Kind="Button",Key="i"}};
            var target=new Target{Name="Practice"};
            foreach(var request in new[]{"turn on focus mode then click increase","फोकस मोड चालू करो फिर बढ़ाओ पर क्लिक करो","ફોકસ મોડ ચાલુ કરો પછી વધારો પર ક્લિક કરો"}){
                var plan=Flow.Plan(target,Phrases.Translate(request,items),items);
                ok("Reviewed command mapping · "+request,plan.Count==2&&plan[0].Verb=="turn on"&&plan[1].Verb=="click");
            }
            ok("Hindi guide alias",Phrases.Translate("फोकस मोड दिखाओ",items)=="show Focus mode");
            ok("Gujarati guide alias",Phrases.Translate("ફોકસ મોડ બતાવો",items)=="show Focus mode");
            ok("Stop phrases",Phrases.StopWord("stop")&&Phrases.StopWord("रुको")&&Phrases.StopWord("રોકો"));
            int pushed=0;var sg=new Segmenter{Push=phrase=>pushed++};
            for(int i=0;i<40;i++)sg.Add(new byte[1600],1600);sg.Finish();
            ok("Silence sends no utterance",pushed==0&&!sg.HasSpeech);
            if(samples!=null){
                foreach(string lang in new[]{"en","hi","gu"}){
                    for(int i=0;i<2;i++){
                        var path=Path.Combine(samples,lang+"-natural"+i+".pcm");if(!File.Exists(path))throw new Exception("Missing PCM test file.");
                        var audio=File.ReadAllBytes(path);var words=new List<string>();string problem=null;
                        using(var end=new ManualResetEventSlim())using(var voice=new SpeechSession(lang,true)){
                            voice.Transcript=(s,final)=>{if(final&&s.Length>0)words.Add(s);};
                            voice.Ended=reason=>{problem=reason;end.Set();};
                            var timer=Stopwatch.StartNew();voice.Start(-1);Feed(voice,audio,false);voice.Finish();
                            if(!end.Wait(30000))throw new Exception("Sample timeout: "+lang);
                            string transcript=string.Join(" ",words);
                            var need=new[]{new[]{"communication","west"},new[]{"nouns","capital"},new[]{"अस्थिर","अणुओं"},new[]{"ग्रीनलैंड","सगास"},new[]{"મનુષ્ય","કાર્બન"},new[]{"સમાજ","પરિવહન"}};
                            int id=(lang=="en"?0:lang=="hi"?2:4)+i;
                            ok(lang+" FLEURS test sample "+(i+1)+", both expected keywords · "+timer.ElapsedMilliseconds+" ms "+problem,string.IsNullOrEmpty(problem)&&need[id].All(z=>transcript.Contains(z)));
                            results.Add("   "+transcript.Substring(0,Math.Min(40,transcript.Length)));
                        }
                    }
                }
                var speech=File.ReadAllBytes(Path.Combine(samples,"en2.pcm"));
                using(var signal=new ManualResetEventSlim())using(var one=new SpeechSession("en",false)){
                    int interim=0;string final="";
                    one.Transcript=(s,done)=>{if(done)final=s;else interim++;};one.Ended=s=>signal.Set();
                    one.Start(-1);Feed(one,speech,true);signal.Wait(12000);
                    ok("Real-time feed · partial transcript",interim>0);
                    ok("Pause automatically finalizes the phrase",final.Contains("hello")&&one.Draining);
                }
                using(var signal=new ManualResetEventSlim())using(var two=new SpeechSession("en",true)){
                    int count=0;two.Transcript=(s,done)=>{if(done){results.Add("Loop heard "+s);if(s.Contains("hello"))count++;}};two.Ended=s=>signal.Set();
                    two.Start(-1);Feed(two,speech,false);Feed(two,speech,false);two.Finish();
                    ok("Voice loop · two utterances in sequence",signal.Wait(12000)&&count==2);
                }
            }
        }catch(Exception e){ok(e.ToString(),false);}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-checks.txt"),results,Encoding.UTF8);return failures==0?0:1;
    }
    static void Feed(SpeechSession session,byte[] audio,bool pace){
        byte[] chunk=new byte[1600];
        for(int i=0;i<audio.Length;i+=1600){
            int n=Math.Min(1600,audio.Length-i);Buffer.BlockCopy(audio,i,chunk,0,n);session.Feed(chunk,n);
            if(pace)Thread.Sleep(50);
        }
        for(int i=0;i<20;i++)session.Feed(new byte[1600],1600);
    }
}
}



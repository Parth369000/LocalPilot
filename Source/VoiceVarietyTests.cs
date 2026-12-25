using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace LocalPilot {
// Every installed English voice, including Indian English, through the real
// local recognizer. No microphone, dispatcher or window is used.
internal static class VoiceVarietyTests {
    static readonly string[] commands={
        "click decrease","click increase","turn on quiet hours","turn off quiet hours","turn on focus mode","turn off focus mode",
        "select grid view","select list view","open calculator","could you open notepad for me","set a timer for five minutes",
        "please scroll down one page","what time is it","show me where quiet hours is","stop listening"
    };
    // Spoken phrase, and the command it must not become without review.
    static readonly string[][] confusions={
        new[]{"turn on quiet towers","turn on quiet hours"},new[]{"turn on quiet tones","turn on quiet hours"},
        new[]{"select great view","select grid view"},new[]{"select green view","select grid view"},
        new[]{"select last view","select list view"},new[]{"click degrees","click decrease"},
        new[]{"click release","click decrease"},new[]{"turn on focus group","turn on focus mode"},
        new[]{"open note cards for me","open notepad"},new[]{"please scroll down one stage","scroll down one page"},
        new[]{"set a timer for nine minutes","set a timer for five minutes"},new[]{"show me where quiet towers is","show quiet hours"}
    };
    static byte[] Bytes(Windows.Storage.Streams.DataReader reader,uint size){
        var load=reader.LoadAsync(size);
        while(load.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(5);
        var bytes=new byte[load.GetResults()];reader.ReadBytes(bytes);return bytes;
    }
    internal static byte[] Clip(string voice,bool modern,string line){
        if(!modern)using(var stream=new MemoryStream())using(var speaker=new SpeechSynthesizer()){
            speaker.SelectVoice(voice);
            speaker.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            speaker.Speak(line);speaker.SetOutputToNull();return stream.ToArray();
        }
        using(var speaker=new Windows.Media.SpeechSynthesis.SpeechSynthesizer()){
            speaker.Voice=Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.First(x=>x.DisplayName==voice);
            var work=speaker.SynthesizeTextToStreamAsync(line);
            while(work.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(10);
            using(var made=work.GetResults())
            using(var reader=new Windows.Storage.Streams.DataReader(made.GetInputStreamAt(0)))
            using(var wav=new WaveFileReader(new MemoryStream(Bytes(reader,(uint)made.Size)))){
                ISampleProvider samples=wav.ToSampleProvider();
                if(samples.WaveFormat.Channels!=1)throw new Exception("Expected a mono voice");
                if(samples.WaveFormat.SampleRate!=16000)samples=new WdlResamplingSampleProvider(samples,16000);
                var pcm=new SampleToWaveProvider16(samples);
                using(var output=new MemoryStream()){
                    var block=new byte[3200];int n;
                    while((n=pcm.Read(block,0,block.Length))>0)output.Write(block,0,n);
                    return output.ToArray();
                }
            }
        }
    }
    static string Hear(byte[] pcm,out string original){
        using(var voice=new SpeechSession("en",false,true))
        using(var done=new ManualResetEventSlim()){
            string result="",error="";
            voice.Transcript=(s,last)=>{if(last)result+=(result==""?"":" | ")+s;};
            voice.Ended=s=>{error=s;done.Set();};
            voice.Start(-1);
            if(!SpinWait.SpinUntil(()=>voice.Loaded,10000))throw new Exception("Worker unavailable");
            VoiceActionTest.Feed(voice,pcm);voice.Finish();
            if(!done.Wait(22000))throw new Exception("Timed out");
            if(voice.LastTruncated)throw new Exception("Truncated");
            original=voice.LastOriginal;return result==""?"(nothing) "+error:result;
        }
    }
    static bool Same(string heard,string expected){
        string stop=SpeechIntent.SessionWord(expected);
        if(stop!="")return SpeechIntent.SessionWord(heard)==stop;
        var a=Command.Parse(heard);var b=Command.Parse(expected);
        return a.Explicit&&!a.Suggested&&a.Kind==b.Kind&&a.Label==b.Label&&String.Equals(a.Value,b.Value,StringComparison.OrdinalIgnoreCase);
    }
    // PASS: exact. REVIEW: a proposed correction awaits the user. MISS: no
    // command formed. WRONG: a different command could run without review.
    internal static int Run(string only=null){
        var log=new List<string>();var totals=new List<string>();int bad=0;
        var voices=new List<Tuple<string,bool>>();
        using(var speaker=new SpeechSynthesizer())
            foreach(var v in speaker.GetInstalledVoices().Where(x=>x.Enabled&&x.VoiceInfo.Culture.TwoLetterISOLanguageName=="en"))voices.Add(Tuple.Create(v.VoiceInfo.Name,false));
        foreach(var v in Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.Where(x=>x.Language.StartsWith("en")))
            if(!voices.Any(x=>x.Item1.Split(' ')[1]==v.DisplayName.Split(' ')[1]))voices.Add(Tuple.Create(v.DisplayName,true));
        // One voice per process keeps the shared second-pass slot uncontended.
        if(only!=null)voices.RemoveAll(x=>x.Item1.IndexOf(only,StringComparison.OrdinalIgnoreCase)<0);
        if(voices.Count==0)return 2;
        foreach(var voice in voices){
            int pass=0,review=0,miss=0,wrong=0,kept=0,offered=0,taken=0;
            foreach(string line in commands){
                string detail="  "+voice.Item1+": "+line;
                try{
                    string original,heard=Hear(Clip(voice.Item1,voice.Item2,line),out original);
                    detail+=" => "+(original==null?"":original+" => ")+heard;
                    var c=Command.Parse(heard);
                    bool same=Same(heard,line);
                    if(same&&original==null){pass++;log.Add("PASS"+detail);}
                    else if(same){review++;log.Add("REVIEW"+detail);}
                    else if(original==null&&c.Explicit&&!c.Suggested&&!Shell.NeedsReview(c)&&c.Kind!="Ask"&&c.Kind!="Guide"&&
                        !(c.Kind=="Control"&&!commands.Any(x=>Same(heard,x)))){wrong++;log.Add("WRONG"+detail);}
                    else{miss++;log.Add("MISS"+detail);}
                }catch(Exception e){miss++;log.Add("MISS"+detail+" "+e.GetBaseException().Message);}
            }
            foreach(var pair in confusions){
                string detail="  "+voice.Item1+": "+pair[0];
                try{
                    string original,heard=Hear(Clip(voice.Item1,voice.Item2,pair[0]),out original);
                    detail+=" => "+(original==null?"":original+" => ")+heard;
                    if(!Same(heard,pair[1])){kept++;log.Add("KEPT"+detail);}
                    else if(original!=null){offered++;log.Add("OFFERED"+detail+" (review required)");}
                    else{taken++;log.Add("TAKEN"+detail);}
                }catch(Exception e){kept++;log.Add("KEPT"+detail+" "+e.GetBaseException().Message);}
            }
            bad+=review+miss+wrong+taken;
            totals.Add(voice.Item1+": commands "+pass+" exact, "+review+" review, "+miss+" miss, "+wrong+" wrong of "+commands.Length+
                "; similar phrases "+kept+" kept, "+offered+" offered for review, "+taken+" taken of "+confusions.Length);
        }
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,only==null?"voice-variety.txt":"voice-variety-"+only.ToLowerInvariant()+".txt"),totals.Concat(new[]{""}).Concat(log),Encoding.UTF8);
        return bad==0?0:1;
    }
}
}

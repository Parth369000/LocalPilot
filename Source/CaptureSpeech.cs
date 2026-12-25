using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using NAudio.Wave;
namespace LocalPilot {
internal sealed class AudioDevice {
    internal string Title; internal int Number;
    public override string ToString(){return Title;}
    public static List<AudioDevice> List(){
        var devices=new List<AudioDevice>();
        for(int i=0;i<WaveInEvent.DeviceCount;i++){
            try{
                string title=WaveInEvent.GetCapabilities(i).ProductName;
                if(title.Count(c=>c=='(')>title.Count(c=>c==')'))title+="…)";
                devices.Add(new AudioDevice{Title=title,Number=i});
            }catch{}
        }
        return devices.OrderBy(d=>System.Text.RegularExpressions.Regex.IsMatch(d.Title,"(?i)stereo mix|virtual|cable|loopback|output")?3:
            System.Text.RegularExpressions.Regex.IsMatch(d.Title,"(?i)microphone|headset|mic ") ? 0:1).ToList();
    }
}
internal sealed class Phrase {
    public byte[] Audio; public IntPtr Origin; public int Index; public bool Final;
    public uint? InputStamp;
    public int Serial;
    public bool Truncated;
    // A pause pass has no UI callback. Only the matching final can consume it.
    internal PauseDecode Pause;
    internal string CachedReply(){
        return Final&&!Truncated&&Pause!=null&&!Pause.Withdrawn&&
            Pause.Index==Index&&Pause.Serial==Serial&&Object.ReferenceEquals(Pause.Audio,Audio)
            ?Pause.Reply:null;
    }
}
internal sealed class PauseDecode {
    internal byte[] Audio;
    internal int Index,Serial;
    internal volatile bool Withdrawn;
    internal string Reply; // Written and read only on the one decoder thread.
}
// Buffers contain signed mono PCM16 sampled at 16 kHz. The detector sees 50 ms blocks.
internal sealed class Segmenter {
    const int BytesPerMs=32,EndQuiet=850*BytesPerMs,Limit=18300*BytesPerMs;
    readonly List<byte> current=new List<byte>();
    readonly Queue<byte[]> lead=new Queue<byte[]>();
    double noise=55,peak,secondPeak,low,high;
    int prominent;
    int voiced,quiet,sequence,partial,span,steady;
    bool active,attempted,submitted;
    PauseDecode pause;
    // Measured on the selected PCM stream. A single transient cannot move the
    // indicator to active. Only the small classification crosses to the UI.
    volatile int signal;
    int audibleBytes,signalBytes,samplePeak;
    internal string InputHint{get{
        switch(signal){
            case 3:return "Active signal";
            case 2:return "Weak signal";
            case 1:return "Silent input";
            default:return "No samples";
        }
    }}
    bool hold;
    internal bool HoldDone{get;private set;}
    internal bool Hold{
        get{return hold;}
        set{
            if(!value||hold)return;
            hold=true;Withdraw();
            // The hotkey can be armed just after WaveIn delivers its first
            // frame. Preserve that audio and its input stamp on transition.
            if(!active&&lead.Count>0){
                if(voiced==0&&Onset!=null)Onset();
                while(lead.Count>0)current.AddRange(lead.Dequeue());
                active=true;
            }
        }
    }
    public double Level;public int Samples;public bool Speaking{get{return active;}}
    public bool HasSpeech{get{return submitted||active&&(Hold?signal>=2:span>steady);}}
    public Action<Phrase> Push;
    internal Action<Phrase> Precompute;
    public Action Onset;
    // Track a continuous band of similar energy, including frames on both
    // sides of the gate. A single quiet frame must not set a new noise floor.
    void Track(double rms,int n){
        span+=n;
        // One bump against the microphone must not prove that the subsequent
        // fan noise was a spoken phrase. Require two prominent frames.
        secondPeak=Math.Max(secondPeak,Math.Min(peak,rms));
        peak=Math.Max(peak,rms);
        if(rms>=.45*peak)prominent++;
        if(steady==0||Math.Max(high,rms)>1.4*Math.Min(low,rms)){
            low=high=rms;steady=0;
        }
        low=Math.Min(low,rms);high=Math.Max(high,rms);steady+=n;
    }
    void Withdraw(){
        if(pause!=null)pause.Withdrawn=true;
        pause=null;
    }
    void ResetPhrase(){
        current.Clear();lead.Clear();active=attempted=false;
        peak=secondPeak=0;voiced=quiet=partial=span=steady=prominent=0;
    }
    // Keep 600 ms of trailing silence on every clip. Clips above 120000 bytes
    // previously dropped to 10500 bytes while shorter clips kept 19200; local
    // Voice.exe probes on long synthetic phrases showed the shorter tail could
    // corrupt the final word. Keep one endpoint with no VAD or query changes.
    static int Tail(int length){return 19200;}
    void TryPause(){
        if(Precompute==null||attempted||Hold||quiet==0||current.Count>6*32000)return;
        // Keep the original trailing audio. As soon as all of those samples
        // are present, the idle worker can start while the 850 ms gate waits.
        int spoken=current.Count-quiet,tail=Tail(spoken+EndQuiet);
        if(quiet<tail)return;
        attempted=true;
        var audio=new byte[spoken+tail];
        current.CopyTo(0,audio,0,audio.Length);
        pause=new PauseDecode{Audio=audio,Index=sequence};
        Precompute(new Phrase{Audio=audio,Index=sequence,Pause=pause});
    }
    public void Add(byte[] audio,int n){
        if(Hold){
            if(HoldDone)return;
            n=Math.Min(n,Limit-current.Count);
        }
        if(n<2)return;
        Samples+=n/2;
        double p=0;
        for(int i=0;i+1<n;i+=2){
            int v=(short)(audio[i]|(audio[i+1]<<8));
            p+=v*v;samplePeak=Math.Max(samplePeak,Math.Abs(v));
        }
        double rms=Math.Sqrt(p/(n/2));
        if(rms>=3)audibleBytes+=n;
        if(rms>=80)signalBytes+=n;
        signal=signalBytes>=100*BytesPerMs?3:audibleBytes>=100*BytesPerMs?2:1;
        Level=Math.Max(0,Math.Min(1,(20*Math.Log10((rms+1)/32768)+65)/60));
        if(Hold){
            // Review-only push-to-talk has an explicit start and end. Store
            // soft speech regardless of the automatic gate and keep all pauses.
            if(!active){if(Onset!=null)Onset();active=true;}
            if(n==audio.Length)current.AddRange(audio);
            else for(int i=0;i<n;i++)current.Add(audio[i]);
            if(current.Count>=Limit)Finish(true);
            return;
        }
        bool loud=rms>Math.Max(43,Math.Min(1500,noise*2.25));
        if(!active&&!loud)noise=0.87*noise+.13*Math.Max(7,rms);
        if(!active){
            var block=new byte[n];Buffer.BlockCopy(audio,0,block,0,n);
            lead.Enqueue(block);if(lead.Count>16)lead.Dequeue();
            if(!loud){voiced=span=steady=prominent=0;peak=secondPeak=0;return;}
            if(voiced==0&&Onset!=null)Onset();
            Track(rms,n);
            if(++voiced<2)return;
            active=true;
            while(lead.Count>0)current.AddRange(lead.Dequeue());
        }else{
            Track(rms,n);
            if(n==audio.Length)current.AddRange(audio);
            else for(int i=0;i<n;i++)current.Add(audio[i]);
        }
        if(loud){quiet=0;Withdraw();}else quiet+=n;
        // A fan present when the mic opens can be above the initial threshold
        // indefinitely. Learn a sustained, flat baseline without transcribing it.
        bool flat=steady==span&&steady>=700*BytesPerMs;
        bool settling=span-steady<=350*BytesPerMs&&secondPeak<1.8*high&&high>=35;
        if((flat||settling&&steady>=1000*BytesPerMs)&&high<=1500){
            noise=(low+high)/2;Withdraw();ResetPhrase();return;
        }
        // If speech ended over a fan, raw energy may never cross the original
        // silence threshold. Require a sustained drop of at least ~10 dB and a
        // narrow band for the entire endpoint before accepting it as background.
        bool fan=steady>=EndQuiet&&high>=35&&high<=1500&&secondPeak>=3.2*high;
        // A short startup impact followed only by a stable fan is not speech.
        // Never apply this filter to a held recording or a normal silent tail.
        if(fan&&span-steady<=350*BytesPerMs&&prominent<=2&&peak<=secondPeak*1.1){
            noise=(low+high)/2;Withdraw();ResetPhrase();return;
        }
        if(quiet>=EndQuiet||fan){
            if(fan){quiet=Math.Max(quiet,steady);noise=(low+high)/2;}
            Finish();return;
        }
        if(current.Count>=Limit){Finish(true);return;}
        TryPause();
        if(!settling&&quiet<=200*BytesPerMs&&span>steady&&span-partial>=(partial==0?16000:41600)&&current.Count<340000){
            partial=span;Push(new Phrase{Audio=current.ToArray(),Index=sequence,Final=false});
        }
    }
    public void Finish(bool truncated=false){
        if(Hold){
            if(HoldDone)return;
            HoldDone=true;
            // Voice.exe ignores clips below 0.0015 peak. Skip silence and
            // isolated button noise here without requiring the normal VAD.
            if(samplePeak<50||audibleBytes<100*BytesPerMs){ResetPhrase();return;}
            int length=Math.Min(Limit,Math.Max(12800,current.Count+6500));
            var held=new byte[length];
            current.CopyTo(0,held,0,Math.Min(length,current.Count));
            submitted=true;ResetPhrase();
            Push(new Phrase{Audio=held,Index=sequence++,Final=true,Truncated=truncated});
            return;
        }
        if(active&&current.Count>2000){
            int count=Math.Max(0,current.Count-Math.Max(0,quiet-Tail(current.Count)));
            int pad=quiet<6000?6500:0;
            byte[] audio;
            if(pause!=null&&!truncated&&pad==0&&count==pause.Audio.Length){
                // Only silence has been appended since the immutable prefix.
                audio=pause.Audio;
            }else{
                Withdraw();
                audio=new byte[Math.Max(count+pad,12800)];
                current.CopyTo(0,audio,0,count);
            }
            var result=new Phrase{Audio=audio,Index=sequence++,Final=true,Truncated=truncated,Pause=pause};
            pause=null;submitted=true;ResetPhrase();
            Push(result);
        }
    }
}
internal sealed class SpeechSession:IDisposable {
    readonly object sync=new object();readonly BlockingCollection<Phrase> queue=new BlockingCollection<Phrase>(6);
    readonly Segmenter seg=new Segmenter();
    readonly string language;
    readonly bool direct;
    readonly bool continuous;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly ReadinessGate gate=new ReadinessGate();
    Timer deadline;
    WaveInEvent input;
    volatile bool finished,aborted,decoding,handling;
    // A phrase has ended but its words have not been delivered yet.
    internal bool Pending{get{return handling||queue.Count>0;}}
    volatile int lastQueued=-1;
    int finals;
    internal volatile bool Loaded;
    internal bool HasAudio{get{return seg.Samples>0;}}
    internal string InputHint{get{return seg.InputHint;}}
    internal bool HasSpeech{get{return seg.HasSpeech;}}
    internal double Meter{get{return seg.Level;}}
    internal bool Speaking{get{return seg.Speaking;}}
    internal bool Draining{get{return finished;}}
    IntPtr speakingIn;
    uint? speechStamp;
    int serial;
    internal int CurrentSerial{get{return Volatile.Read(ref serial);}}
    // Written on the single decoder thread immediately before Transcript is called.
    internal int LastSerial;
    internal bool LastTruncated;
    internal string LastOriginal;
    internal uint? LastInputStamp;
    internal IntPtr LastOrigin;internal Action<string,bool> Transcript;
    internal Action<string> Ended;
    internal SpeechSession(string code,bool loop,bool directCommands=false){
        language=code;continuous=loop;direct=directCommands;
        // Record focus and last physical input on the first candidate speech frame.
        // A missing stamp is safe for transcription but never for automatic action.
        seg.Onset=()=>{
            Interlocked.Increment(ref serial);
            speakingIn=Desk.GetForegroundWindow();
            try{speechStamp=Executor.Stamp();}catch{speechStamp=null;}
        };
        seg.Precompute=seg.Push=q=>{
            if(aborted||queue.IsAddingCompleted)return;
            if(!q.Final&&(decoding||queue.Count!=0||!Loaded))return;
            q.Origin=speakingIn;q.InputStamp=speechStamp;q.Serial=CurrentSerial;
            if(!q.Final&&q.Pause!=null)q.Pause.Serial=q.Serial;
            if(q.Final)lastQueued=q.Index;
            if(!queue.TryAdd(q)){
                if(q.Final)Abort("Speech is arriving faster than it can be processed. Try shorter phrases.");
                return;
            }
            if(q.Final&&!continuous)CloseInput();
        };
    }
    public void Start(int device,int maxSeconds=0,Action onListening=null){
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Speech\Voice.exe");
        if(!File.Exists(exe)||!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Speech","Models",language,"model.int8.onnx")))
            throw new Exception("Extract the complete package, including the Speech folder.");
        // The local worker takes measurable time to load (719 ms measured offline).
        // Open the microphone and report "Listening" only after it prints READY,
        // so early speech is not captured while the recognizer is unavailable.
        Task.Run(()=>Decode(exe));
        Task.Run(()=>{
            if(!gate.WaitForReady()){
                if(!aborted&&!finished)Abort("The offline recognizer did not become ready. Check the Speech folder.");
                return;
            }
            try{StartReady(()=>{if(device>=0)OpenInput(device,maxSeconds);},onListening);}
            catch(Exception ex){Abort("Cannot open this microphone. Check Windows microphone access and the selected device. "+ex.Message);}
        });
    }
    // Serialize startup with Finish and Dispose. A late READY must never
    // create an input after Release has already run.
    internal void StartReady(Action open,Action listening){
        lock(sync){
            if(aborted||finished)return;
            open();
            if(!aborted&&!finished&&listening!=null)listening();
        }
    }
    void OpenInput(int device,int maxSeconds){
        var w=new WaveInEvent{DeviceNumber=device,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=50,NumberOfBuffers=6};
        input=w;
        w.DataAvailable+=(s,e)=>Feed(e.Buffer,e.BytesRecorded);
        w.RecordingStopped+=(s,e)=>{if(!finished&&!aborted)Abort("Microphone stopped. Reconnect the input or select another device.");};
        w.StartRecording();
        // Release even if the UI dispatcher stalls. A time-limited fragment
        // can still be displayed for editing, but must never auto-submit.
        int limit=continuous?60:20;
        if(maxSeconds>0)limit=Math.Min(limit,maxSeconds);
        lock(sync){
            if(!finished&&!aborted)deadline=new Timer(_=>Finish(true),null,limit*1000,Timeout.Infinite);
        }
    }
    internal void Feed(byte[] bytes,int length){
        lock(sync){
            if(finished||aborted)return;
            seg.Add(bytes,length);
            if(seg.HoldDone)CloseInput();
        }
    }
    internal void HoldUntilRelease(){
        lock(sync){if(!finished&&!aborted)seg.Hold=true;}
    }
    internal void Finish(bool truncated=false){
        lock(sync){if(finished||aborted)return;seg.Finish(truncated);CloseInput();}
    }
    void Release(){
        var timer=Interlocked.Exchange(ref deadline,null);
        if(timer!=null)timer.Dispose();
        var w=Interlocked.Exchange(ref input,null);
        if(w!=null)Task.Run(()=>{try{w.StopRecording();}catch{}try{w.Dispose();}catch{}});
    }
    void CloseInput(){
        if(finished)return;
        finished=true;Release();queue.CompleteAdding();
    }
    void Abort(string reason){
        if(aborted)return;Dispose();Ended(reason);
    }
    internal static string Reply(Process p){
        var read=p.StandardOutput.ReadLineAsync();
        if(!read.Wait(22000))throw new Exception("Recognition timed out. Use a shorter phrase.");
        string result=read.Result;
        if(result==null||result.StartsWith("ERROR"))throw new Exception("The offline speech model could not run. Check the Speech folder.");
        return result;
    }
    // Only a reviewed directional request may use the independent raw
    // decode. Do not infer a direction, search topic, app, or control label.
    internal static bool DirectionCandidate(string text){
        return System.Text.RegularExpressions.Regex.IsMatch(text,@"^scr[a-z]{1,6} (?:up|down)$")&&
            !Command.Parse(text).Explicit&&Dialogue.SafeTopic(text);
    }
    internal static string ResolveDirection(string first,string raw){
        if(!DirectionCandidate(first)||!raw.StartsWith("scroll ",StringComparison.Ordinal))return first;
        return first.Substring(first.IndexOf(' '))==raw.Substring(raw.IndexOf(' '))&&ScrollAgent.Parse(raw)!=null?raw:first;
    }
    static byte[] Slower(byte[] pcm){
        // A second acoustic view at 90% speed, only for a short, unresolved
        // direction. The original samples remain intact.
        var output=new byte[2*((pcm.Length/2)*10/9)];
        for(int i=0;i<output.Length/2;i++){
            int index=i*9/10;
            double fraction=(i*9%10)/10.0;
            short a=BitConverter.ToInt16(pcm,index*2);
            short b=BitConverter.ToInt16(pcm,Math.Min(index*2+2,pcm.Length-2));
            short value=(short)Math.Round(a+(b-a)*fraction);
            output[2*i]=(byte)value;output[2*i+1]=(byte)(value>>8);
        }
        return output;
    }
    void Decode(string path){
        try{
            if(aborted)return;
            var p=Recognizer.Take(path,language,()=>aborted);
            if(p==null)return;
            // Stop ends a worker that is busy with a phrase. An idle one is kept for the next phrase.
            using(stop.Token.Register(()=>{if(decoding)Intelligence.End(p);})){
                try{
                    Loaded=true;gate.WorkerReady();
                    foreach(var q in queue.GetConsumingEnumerable(stop.Token)){try{
                        handling=true;
                        if(aborted)break;
                        if(!q.Final&&(q.Index<=lastQueued||q.Pause!=null&&q.Pause.Withdrawn))continue;
                        string reply=q.CachedReply();
                        if(reply==null){
                            decoding=true;
                            p.StandardInput.WriteLine(Convert.ToBase64String(q.Audio));p.StandardInput.Flush();
                            reply=Reply(p);
                            decoding=false;
                        }
                        if(!q.Final&&q.Pause!=null){
                            if(!aborted&&!q.Pause.Withdrawn)q.Pause.Reply=reply;
                            continue;
                        }
                        if(!reply.StartsWith("TEXT ")||aborted)continue;
                        string text=reply.Substring(5).Trim();
                        LastOriginal=null;
                        if(direct&&language=="en"&&q.Final&&!q.Truncated&&q.Audio.Length<5*32000){
                            string checkedText=EnglishCommandCheck.Refine(text,q.Audio,stop.Token);
                            if(aborted)break;
                            if(checkedText!=text){LastOriginal=text;text=checkedText;}
                        }
                        if(direct&&language=="en"&&q.Final&&!q.Truncated&&q.Audio.Length<4*32000&&
                            DirectionCandidate(text)){
                            decoding=true;
                            p.StandardInput.WriteLine("RAW "+Convert.ToBase64String(Slower(q.Audio)));p.StandardInput.Flush();
                            string other=Reply(p);
                            decoding=false;
                            if(aborted)break;
                            if(other.StartsWith("TEXT "))text=ResolveDirection(text,other.Substring(5).Trim());
                        }
                        LastOrigin=q.Origin;LastInputStamp=q.InputStamp;LastSerial=q.Serial;LastTruncated=q.Truncated;
                        if(q.Final){if(text.Length>0)finals++;Transcript(text,true);}
                        else if(q.Index>lastQueued&&text.Length>0)Transcript(text,false);
                    }finally{handling=false;}}
                }finally{
                    if(decoding){Intelligence.End(p);p.Dispose();}else Recognizer.Return(p,language);
                }
            }
            if(!aborted)Ended(finals>0?"":InputHint+" · "+(!HasAudio?"Select a connected microphone.":
                !HasSpeech?"No speech detected. Check the selected mic and speak closer.":"Speech was unclear. Check the selected language and try again."));
        }catch(Exception ex){if(!aborted)Abort(ex.Message);}
    }
    public void Dispose(){
        lock(sync){if(aborted)return;aborted=true;stop.Cancel();CloseInput();}
        gate.Close();
    }
}
// Deterministic readiness ordering for the worker and the microphone. No real
// device, process or UI is touched, so this is directly testable offline.
internal sealed class ReadinessGate {
    readonly object sync=new object();
    readonly int timeoutMs;
    bool ready,closed;
    internal ReadinessGate(int timeoutMs=20000){this.timeoutMs=timeoutMs;}
    internal void WorkerReady(){
        lock(sync){if(closed||ready)return;ready=true;Monitor.PulseAll(sync);}
    }
    internal void Close(){
        lock(sync){closed=true;Monitor.PulseAll(sync);}
    }
    internal bool WaitForReady(){
        var sw=Stopwatch.StartNew();
        lock(sync){
            while(!ready&&!closed){
                int left=timeoutMs-(int)sw.ElapsedMilliseconds;
                if(left<=0)return false;
                Monitor.Wait(sync,left);
            }
            return ready&&!closed;
        }
    }
}
}



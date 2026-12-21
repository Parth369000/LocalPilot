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
}
// Buffers contain signed mono PCM16 sampled at 16 kHz. The detector sees 50 ms blocks.
internal sealed class Segmenter {
    readonly List<byte> current=new List<byte>();
    readonly Queue<byte[]> lead=new Queue<byte[]>();
    double noise=55;int voiced,quiet,sequence,partial;bool active;
    public double Level;public int Samples;public bool Speaking{get{return active;}}
    public bool HasSpeech;
    public Action<Phrase> Push;
    public Action Onset;
    public void Add(byte[] audio,int n){
        if(n<2)return;
        Samples+=n/2;
        double p=0;
        for(int i=0;i+1<n;i+=2){double v=(short)(audio[i]|(audio[i+1]<<8));p+=v*v;}
        double rms=Math.Sqrt(p/(n/2));
        Level=Math.Max(0,Math.Min(1,(20*Math.Log10((rms+1)/32768)+65)/60));
        bool loud=rms>Math.Max(43,Math.Min(1500,noise*2.25));
        if(!active&&!loud)noise=0.87*noise+.13*Math.Max(7,rms);
        var block=new byte[n];Buffer.BlockCopy(audio,0,block,0,n);
        if(!active){
            lead.Enqueue(block);if(lead.Count>16)lead.Dequeue();
            if(loud&&voiced==0&&Onset!=null)Onset();
            voiced=loud?voiced+1:Math.Max(0,voiced-1);
            if(voiced<2)return;
            active=HasSpeech=true;quiet=0;partial=0;
            while(lead.Count>0)current.AddRange(lead.Dequeue());
        }else current.AddRange(block);
        if(loud)quiet=0;else quiet+=n;
        if(quiet>=27200||current.Count>=585600){Finish(current.Count>=585600&&quiet<27200);return;}
        if(quiet<8000&&current.Count-partial>=(partial==0?25600:41600)&&current.Count<340000){
            partial=current.Count;Push(new Phrase{Audio=current.ToArray(),Index=sequence,Final=false});
        }
    }
    public void Finish(bool truncated=false){
        if(active&&current.Count>2000){
            int count=Math.Max(0,current.Count-Math.Max(0,quiet-(current.Count<120000?19200:10500)));
            int pad=quiet<6000?6500:0;
            byte[] audio=new byte[Math.Max(count+pad,12800)];
            current.CopyTo(0,audio,0,count);
            var result=new Phrase{Audio=audio,Index=sequence++,Final=true,Truncated=truncated};
            current.Clear();lead.Clear();active=false;voiced=quiet=partial=0;
            Push(result);
        }
    }
}
internal sealed class SpeechSession:IDisposable {
    readonly object sync=new object();readonly BlockingCollection<Phrase> queue=new BlockingCollection<Phrase>(6);
    readonly Segmenter seg=new Segmenter();
    readonly string language;
    readonly bool continuous;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    Timer deadline;
    WaveInEvent input;
    volatile bool finished,aborted,decoding;
    volatile int lastQueued=-1;
    int finals;
    internal volatile bool Loaded;
    internal bool HasAudio{get{return seg.Samples>0;}}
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
    internal uint? LastInputStamp;
    internal IntPtr LastOrigin;internal Action<string,bool> Transcript;
    internal Action<string> Ended;
    internal SpeechSession(string code,bool loop){
        language=code;continuous=loop;
        // Record focus and last physical input on the first candidate speech frame.
        // A missing stamp is safe for transcription but never for automatic action.
        seg.Onset=()=>{
            Interlocked.Increment(ref serial);
            speakingIn=Desk.GetForegroundWindow();
            try{speechStamp=Executor.Stamp();}catch{speechStamp=null;}
        };
        seg.Push=q=>{
            if(aborted||queue.IsAddingCompleted)return;
            if(!q.Final&&(decoding||queue.Count!=0||!Loaded))return;
            q.Origin=speakingIn;q.InputStamp=speechStamp;q.Serial=CurrentSerial;
            if(q.Final)lastQueued=q.Index;
            if(!queue.TryAdd(q)){Abort("Speech is arriving faster than it can be processed. Try shorter phrases.");return;}
            if(q.Final&&!continuous)CloseInput();
        };
    }
    public void Start(int device,int maxSeconds=0){
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Speech\Voice.exe");
        if(!File.Exists(exe)||!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Speech","Models",language,"model.int8.onnx")))
            throw new Exception("Extract the complete package, including the Speech folder.");
        if(device>=0){
            var w=new WaveInEvent{DeviceNumber=device,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=50,NumberOfBuffers=6};
            input=w;
            w.DataAvailable+=(s,e)=>Feed(e.Buffer,e.BytesRecorded);
            w.RecordingStopped+=(s,e)=>{if(!finished&&!aborted)Abort("Microphone stopped. Reconnect the input or select another device.");};
            try{
                w.StartRecording();
                // Release even if the UI dispatcher stalls. A time-limited fragment
                // can still be displayed for editing, but must never auto-submit.
                int limit=continuous?60:20;
                if(maxSeconds>0)limit=Math.Min(limit,maxSeconds);
                lock(sync){
                    if(!finished&&!aborted)deadline=new Timer(_=>Finish(true),null,limit*1000,Timeout.Infinite);
                }
            }catch(Exception ex){Dispose();throw new Exception("Cannot open this microphone. Check Windows microphone access and the selected device. "+ex.Message);}
        }
        Task.Run(()=>Decode(exe));
    }
    internal void Feed(byte[] bytes,int length){
        lock(sync){if(finished||aborted)return;seg.Add(bytes,length);}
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
    static string Reply(Process p){
        var read=p.StandardOutput.ReadLineAsync();
        if(!read.Wait(22000))throw new Exception("Recognition timed out. Use a shorter phrase.");
        string result=read.Result;
        if(result==null||result.StartsWith("ERROR"))throw new Exception("The offline speech model could not run. Check the Speech folder.");
        return result;
    }
    void Decode(string path){
        try{
            if(aborted)return;
            using(var p=Process.Start(Intelligence.Setup(path,language)))
            using(stop.Token.Register(()=>Intelligence.End(p))){
                try{
                    p.ErrorDataReceived+=(s,e)=>{};p.BeginErrorReadLine();
                    if(Reply(p)!="READY")throw new Exception("Speech engine failed to start.");
                    Loaded=true;
                    foreach(var q in queue.GetConsumingEnumerable(stop.Token)){
                        if(aborted)break;
                        if(!q.Final&&q.Index<=lastQueued)continue;
                        decoding=true;
                        p.StandardInput.WriteLine(Convert.ToBase64String(q.Audio));p.StandardInput.Flush();
                        var reply=Reply(p);
                        decoding=false;
                        if(!reply.StartsWith("TEXT ")||aborted)continue;
                        string text=reply.Substring(5).Trim();
                        LastOrigin=q.Origin;LastInputStamp=q.InputStamp;LastSerial=q.Serial;LastTruncated=q.Truncated;
                        if(q.Final){if(text.Length>0)finals++;Transcript(text,true);}
                        else if(q.Index>lastQueued&&text.Length>0)Transcript(text,false);
                    }
                }finally{Intelligence.End(p);}
            }
            if(!aborted)Ended(finals>0?"":!HasAudio?"No audio stream. Select a connected microphone.":!HasSpeech?"No speech detected. Check the level meter and microphone selection.":"Speech was unclear. Check the selected language and try again.");
        }catch(Exception ex){if(!aborted)Abort(ex.Message);}
    }
    public void Dispose(){
        lock(sync){if(aborted)return;aborted=true;stop.Cancel();CloseInput();}
    }
}
}



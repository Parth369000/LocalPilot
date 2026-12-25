using System;
using System.Collections.Generic;
using System.Threading.Tasks;
namespace LocalPilot {
// Deterministic 50 ms PCM frames. No microphone, files, ASR or input hooks.
internal static class EndpointTests {
    static void Check(bool condition,string name){
        if(!condition)throw new InvalidOperationException("Speech endpoint: "+name);
    }
    static void Feed(Segmenter seg,int frames,params int[] levels){
        var block=new byte[1600];
        for(int k=0;k<frames;k++){
            int level=levels[k%levels.Length];
            for(int i=0;i<block.Length;i+=2){
                int sample=(i&2)==0?level:-level;
                block[i]=unchecked((byte)sample);block[i+1]=unchecked((byte)(sample>>8));
            }
            seg.Add(block,block.Length);
        }
    }
    internal static void Run(){
        var finals=new List<Phrase>();var probes=new List<Phrase>();
        Func<Segmenter> fresh=()=>{
            finals.Clear();probes.Clear();
            return new Segmenter{
                Push=q=>{if(q.Final)finals.Add(q);},
                Precompute=q=>{probes.Add(q);q.Pause.Reply="TEXT test";}
            };
        };
        var s=fresh();
        Feed(s,24,0);Feed(s,1,3000);Feed(s,18,0);s.Finish();
        Check(!s.HasSpeech&&finals.Count==0&&probes.Count==0,"silence and a single transient");
        s=fresh();
        Feed(s,60,205,192,210);
        Check(!s.HasSpeech&&!s.Speaking&&finals.Count==0&&probes.Count==0,"steady fan at startup");
        Feed(s,10,900,1600);Feed(s,17,205,192,210);
        Check(finals.Count==1&&!finals[0].Truncated,"speech after initial noise calibration");
        s=fresh();
        Feed(s,1,4000);Feed(s,3,130,165,175);Feed(s,45,225,215);
        Check(!s.HasSpeech&&!s.Speaking&&finals.Count==0&&probes.Count==0,"startup bump and gain settling");
        s=fresh();
        Feed(s,10,1000,2000);Feed(s,16,220,235,250);
        Check(finals.Count==0,"wait through 800 ms of fan noise");
        Feed(s,1,235);Feed(s,25,215,220);
        Check(finals.Count==1&&!finals[0].Truncated&&!s.Speaking,"fan tail ends once and resets baseline");
        s=fresh();
        Feed(s,10,750,1850);Feed(s,15,0);
        Check(probes.Count==1&&!probes[0].Final&&probes[0].CachedReply()==null&&finals.Count==0,
            "a pause pass cannot authorize a command");
        Feed(s,2,0);s.Finish();
        Check(finals.Count==1&&finals[0].CachedReply()=="TEXT test","stable final reuses its exact audio");
        finals[0].Serial++;
        Check(finals[0].CachedReply()==null,"a different utterance cannot reuse a paused result");
        s=fresh();
        Feed(s,12,700,1300);Feed(s,14,0);Feed(s,8,1000,2200);Feed(s,17,0);
        Check(probes.Count==1&&probes[0].Pause.Withdrawn&&finals.Count==1&&finals[0].CachedReply()==null,
            "speech resumed after a pause, one final with the complete correction");
        s=fresh();
        Feed(s,10,950,2500);Feed(s,12,0);s.Finish(true);
        Check(probes.Count==1&&probes[0].Pause.Withdrawn&&finals.Count==1&&finals[0].Truncated&&
            finals[0].CachedReply()==null,"deadline cancels speculative work");
        s=fresh();s.Hold=true;
        Feed(s,10,700,1600);Feed(s,24,0);Feed(s,12,1600,900);Feed(s,20,220);
        Check(probes.Count==0&&finals.Count==0,"held speech waits through silence and background noise");
        s.Finish();
        Check(finals.Count==1&&!finals[0].Truncated,"release yields one phrase");
        s=fresh();s.Hold=true;
        Feed(s,366,1500,450);
        Feed(s,2,700);s.Finish();
        Check(finals.Count==1&&finals[0].Truncated&&finals[0].Audio.Length==585600,"held input obeys the clip limit once");
        s=fresh();s.Hold=true;
        Check(s.InputHint=="No samples","waiting for selected input");
        Feed(s,24,0);s.Finish();
        Check(s.InputHint=="Silent input"&&finals.Count==0,"a silent hold produces no recognition job");
        s=fresh();
        int onsets=0;
        s.Onset=()=>onsets++;
        Feed(s,1,60);s.Hold=true;Feed(s,22,55,70);Feed(s,20,0);
        Check(s.InputHint=="Weak signal"&&finals.Count==0&&probes.Count==0,"weak held input retained until release");
        s.Finish();
        Check(onsets==1&&finals.Count==1&&finals[0].Audio[0]==60&&finals[0].Audio[1600]==55&&
            !finals[0].Truncated,"hold keeps pre-arm PCM and weak phrase without a VAD onset");
        s=fresh();s.Hold=true;
        Feed(s,25,350);s.Finish();
        Check(s.InputHint=="Active signal"&&finals.Count==1,"hold preserves sustained audio despite automatic noise calibration");
        // Negative/ambiguous VAD boundary: mildly modulated steady noise (1.2x) and
        // flat hum must stay rejected. A flat-energy relaxation with a 1.15x cap
        // was measured to emit false phrases on these exact cases.
        s=fresh();
        Feed(s,80,462,554);
        Check(!s.HasSpeech&&!s.Speaking&&finals.Count==0&&probes.Count==0,
            "modulated steady noise below the flat-band cap is not transcribed");
        s=fresh();
        Feed(s,80,400,405,398,402);
        Check(!s.HasSpeech&&!s.Speaking&&finals.Count==0&&probes.Count==0,
            "steady hum is not transcribed");
        Check(Shell.ProbeResult("","Weak signal","you",false).Contains("No complete phrase")&&
            Shell.ProbeResult("","Active signal","open calculator",true).Contains("limit")&&
            Shell.ProbeResult("","Active signal","open calculator",false).Contains("open calculator"),
            "setup separates fragment, forced cutoff and recognized phrase");
        // Readiness ordering: the microphone and the "Listening" indicator must
        // not start before Voice.exe has printed READY, and must fail closed on
        // timeout or cancellation (Stop / review).
        var gate=new ReadinessGate(3000);
        var waiting=Task.Run(()=>gate.WaitForReady());
        Check(!waiting.IsCompleted,"readiness gate holds the microphone before worker READY");
        gate.WorkerReady();
        Check(waiting.Wait(2000)&&waiting.Result,"worker READY releases the waiting microphone start");
        var timeout=new ReadinessGate(30);
        Check(!timeout.WaitForReady(),"readiness timeout fails closed");
        var cancelled=new ReadinessGate(3000);
        var released=Task.Run(()=>cancelled.WaitForReady());
        cancelled.Close();
        Check(released.Wait(2000)&&!released.Result,"Stop/cancel releases a waiting start as false");
        cancelled.WorkerReady();
        Check(!released.Result,"READY after cancellation never opens the microphone");
        int opens=0,announcements=0;
        using(var stopped=new SpeechSession("en",false)){
            stopped.Dispose();
            stopped.StartReady(()=>opens++,()=>announcements++);
            Check(opens==0&&announcements==0,"cancel before the device opens blocks a late worker");
        }
        using(var interrupted=new SpeechSession("en",false)){
            interrupted.StartReady(()=>{opens++;interrupted.Dispose();},()=>announcements++);
            Check(opens==1&&announcements==0,"cancel during startup suppresses Listening");
        }
        // Early speech at t=0 (before any noise calibration) must keep its onset.
        s=fresh();int earlyOnsets=0;
        s.Onset=()=>earlyOnsets++;
        Feed(s,30,200,240,130,220);Feed(s,20,0);s.Finish();
        Check(earlyOnsets==1&&finals.Count==1&&!finals[0].Truncated&&
            finals[0].Audio[0]==200&&finals[0].Audio[1600]==240,
            "speech starting at capture t=0 keeps onset and pre-roll");
        // Background speech-like noise must not create a false phrase.
        s=fresh();
        Feed(s,2,4000);Feed(s,3,130,165,175);Feed(s,70,250,270,260,240,280);
        Check(!s.HasSpeech&&!s.Speaking&&finals.Count==0&&probes.Count==0,
            "background speech-like noise after startup settling is not transcribed");
        // A forced deadline with a speculative pass must withdraw that pass.
        s=fresh();
        Feed(s,10,950,2500);Feed(s,16,0);s.Finish(true);
        Check(probes.Count==1&&probes[0].Pause.Withdrawn&&finals.Count==1&&finals[0].Truncated,
            "deadline truncation withdraws speculative recognition");
        // At 1000 ms the 850 ms endpoint has already submitted a complete phrase.
        s=fresh();
        Feed(s,10,950,2500);Feed(s,20,0);s.Finish(true);
        Check(probes.Count==1&&finals.Count==1&&!finals[0].Truncated&&finals[0].CachedReply()=="TEXT test",
            "a later deadline cannot truncate or repeat an already finalized phrase");
    }
}
}

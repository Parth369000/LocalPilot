using System;
using System.Diagnostics;
using System.Threading;

namespace LocalPilot {
// Keeps one loaded speech worker between phrases. Loading it for every phrase took about two seconds,
// and words spoken in that time were lost. It holds no audio, and closes after five idle minutes.
internal static class Recognizer {
    static readonly object gate=new object();
    static Process spare;static string spareLanguage;static bool closed;
    static readonly Timer idle=new Timer(_=>Drop());
    const int KeepMs=300000;
    // Returns null if the caller gave up while it was loading. The worker is then kept for the next phrase.
    internal static Process Take(string path,string language,Func<bool> gaveUp){
        lock(gate){
            idle.Change(Timeout.Infinite,Timeout.Infinite);
            var p=spare;spare=null;
            if(p!=null&&(p.HasExited||spareLanguage!=language)){Intelligence.End(p);p.Dispose();p=null;}
            if(p==null){
                if(closed||gaveUp())return null;
                p=Process.Start(Intelligence.Setup(path,language));
                try{
                    p.ErrorDataReceived+=(s,e)=>{};p.BeginErrorReadLine();
                    if(SpeechSession.Reply(p)!="READY")throw new Exception("Speech engine failed to start.");
                }catch(Exception){Intelligence.End(p);p.Dispose();throw;}
            }
            if(gaveUp()){Keep(p,language);return null;}
            return p;
        }
    }
    // Only a worker with no unanswered request may be kept.
    internal static void Return(Process p,string language){lock(gate)Keep(p,language);}
    static void Keep(Process p,string language){
        if(closed||spare!=null||p.HasExited){Intelligence.End(p);p.Dispose();return;}
        spare=p;spareLanguage=language;idle.Change(KeepMs,Timeout.Infinite);
    }
    internal static void Warm(string path,string language){
        try{lock(gate){
            if(closed||spare!=null&&!spare.HasExited&&spareLanguage==language)return;
            int asked=0;Take(path,language,()=>asked++>0); // loads it, then keeps it
        }}catch(Exception){}
    }
    static void Drop(){lock(gate){if(spare!=null){Intelligence.End(spare);spare.Dispose();spare=null;}}}
    internal static void Close(){lock(gate){closed=true;Drop();}}
}
}

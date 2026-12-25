using System;
using System.Collections.Generic;
using System.Linq;

namespace LocalPilot {
// Synthetic PCM only. No microphone, model worker, window or network access.
internal static class CaptureTests {
    static byte[] Tone(int voiceBytes,int quietBytes){
        var data=new byte[voiceBytes+quietBytes];
        for(int i=0;i+1<voiceBytes;i+=2){
            double env=Math.Min(1,i/1600.0)*Math.Min(1,(voiceBytes-i)/1600.0);
            short v=(short)(Math.Sin(2*Math.PI*220*(i/2)/16000.0)*12000*env);
            data[i]=(byte)(v&0xff);data[i+1]=(byte)(v>>8);
        }
        return data;
    }
    static int FirstVoice(byte[] b,int threshold=100){
        for(int i=0;i+1<b.Length;i+=2){
            int v=(short)(b[i]|(b[i+1]<<8));
            if(Math.Abs(v)>=threshold)return i;
        }
        return -1;
    }
    static int LastVoice(byte[] b,int threshold=100){
        for(int i=b.Length-2;i>=0;i-=2){
            int v=(short)(b[i]|(b[i+1]<<8));
            if(Math.Abs(v)>=threshold)return i;
        }
        return -1;
    }
    static Phrase Capture(byte[] data){
        var seg=new Segmenter();Phrase final=null;
        seg.Push=p=>{if(p.Final)final=p;};
        for(int i=0;i<data.Length;i+=1600){
            int n=Math.Min(1600,data.Length-i);
            var part=new byte[n];Buffer.BlockCopy(data,i,part,0,n);
            seg.Add(part,n);
        }
        seg.Finish();
        return final;
    }
    internal static void Run(Action<bool,string> check){
        // 3.6 s voiced + 1.2 s quiet crosses the old 120000-byte short-clip cut.
        var longPcm=Tone(115200,38400);
        var longFinal=Capture(longPcm);
        check(longFinal!=null&&!longFinal.Truncated,"Long synthetic phrase finalizes without truncation");
        check(FirstVoice(longFinal.Audio)==FirstVoice(longPcm),"Long synthetic phrase keeps onset");
        check(longFinal.Audio.Length-LastVoice(longFinal.Audio)>=19000,
            "Long synthetic phrase keeps 600 ms trailing silence");
        check(Convert.ToBase64String(longFinal.Audio).Length<=900000,"Long phrase stays under worker input limit");
        var shortPcm=Tone(38400,38400);
        var shortFinal=Capture(shortPcm);
        check(shortFinal!=null&&!shortFinal.Truncated,"Short synthetic phrase finalizes without truncation");
        check(FirstVoice(shortFinal.Audio)==FirstVoice(shortPcm),"Short synthetic phrase keeps onset");
        check(shortFinal.Audio.Length-LastVoice(shortFinal.Audio)>=19000,
            "Short synthetic phrase keeps 600 ms trailing silence");
        // Lock in the investigated misrecognition boundary: never silently rewrite
        // a search topic or auto-launch a phonetic app guess.
        var search=Command.Parse("search for green teeth");
        check(search.Kind=="Web"&&search.Value.EndsWith("=green%20teeth")&&Shell.NeedsReview(search),
            "Misheard search topic stays literal and requires review");
        var notepad=Command.Parse("open notdee padd");
        check(notepad.Kind=="App"&&notepad.Label=="Notepad"&&notepad.Suggested&&
            notepad.Original=="open notdee padd"&&Shell.NeedsReview(notepad),
            "Phonetic app guess stays a review suggestion with original words");
        var notePadd=Command.Parse("open note padd");
        check(notePadd.Kind=="App"&&notePadd.Label=="Notepad"&&notePadd.Suggested&&Shell.NeedsReview(notePadd),
            "Phonetic note padd stays a review suggestion");
    }
}
}

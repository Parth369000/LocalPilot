using System;
namespace LocalPilot {
internal static class SpeechRepairTests {
    // In-memory checks. No microphone, local model, foreground app or network required.
    internal static void Run(Action<bool,string> check){
        string replacement;
        bool across;
        check(SpeechIntent.Repair("click Increase, no, click Decrease instead",out replacement,out across)
            && !across && replacement=="click Decrease","One phrase replaces the original request");
        check(SpeechIntent.Repair("no, click Decrease instead",out replacement,out across)
            && across && replacement=="click Decrease","A correction can begin a new phrase");
        var increase=Command.Parse("click Increase");
        check(SpeechIntent.Replaces(increase,Command.Parse(replacement))
            && !SpeechIntent.Replaces(null,increase)
            && !SpeechIntent.Replaces(increase,Command.Parse("click increase"))
            && !SpeechIntent.Replaces(increase,Command.Parse("that other one")),
            "A cross-phrase replacement needs a different, complete command and prior context");
        check(SpeechIntent.Correct("कैलकुलेटर खोलो नहीं नोटपैड खोलो")=="नोटपैड खोलो","Hindi self-correction");
        check(SpeechIntent.Correct("નોટપેડ ખોલો ના કેલ્ક્યુલેટર ખોલો")=="કેલ્ક્યુલેટર ખોલો","Gujarati self-correction");
        check(SpeechIntent.Correct("click Increase no wait")==""&&
            SpeechIntent.Correct("click Increase actually click Decrease actually click Increase")=="",
            "Incomplete or competing instructions do not choose a command");
        foreach(string text in new[]{
            "take a note no actually open notepad",
            "open notepad and write I mean click Increase",
            "search for no actually open calculator",
            "ask what does I mean stand for",
            "find file correction March",
            "नोटपैड में लिखो नहीं मेरा मतलब खोलो",
            "નોટપેડમાં લખો મારો મતલબ વધારો"
        })check(SpeechIntent.Correct(text)==text,"Preserve literal contents of "+text);
        var a=new IntPtr(11);var b=new IntPtr(12);
        check(SpeechIntent.SameInput(7,7,a,a)&&!SpeechIntent.SameInput(null,null,a,a)
            &&!SpeechIntent.SameInput(7,8,a,a)&&!SpeechIntent.SameInput(7,7,a,b)
            &&!SpeechIntent.SameInput(7,7,IntPtr.Zero,IntPtr.Zero),
            "Input or focus change during speech blocks automatic action");
        int last=0;
        check(SpeechIntent.FreshPhrase(1,false,0,ref last)&&last==0
            &&SpeechIntent.FreshPhrase(1,true,0,ref last)&&last==1
            &&!SpeechIntent.FreshPhrase(1,true,0,ref last)&&!SpeechIntent.FreshPhrase(1,false,0,ref last)
            &&!SpeechIntent.FreshPhrase(2,true,2,ref last)&&SpeechIntent.FreshPhrase(3,true,2,ref last),
            "One final per phrase, no late partial or pre-pause replay");
        int onsets=0,finals=0;
        var seg=new Segmenter{Onset=()=>onsets++,Push=p=>{if(p.Final)finals++;}};
        var block=new byte[1600];for(int i=1;i<block.Length;i+=2)block[i]=8;
        for(int phrase=0;phrase<2;phrase++){
            for(int i=0;i<4;i++)seg.Add(block,block.Length);
            seg.Finish();
        }
        check(onsets==2&&finals==2,"Two independent phrases each capture one onset and one final");
        bool clipped=false;
        seg.Push=p=>clipped=p.Final&&p.Truncated;
        for(int i=0;i<4;i++)seg.Add(block,block.Length);
        seg.Finish(true);
        check(clipped,"A forced cutoff marks an incomplete phrase for review");
    }
}
}

using System;
using System.Threading;
using System.Text.RegularExpressions;
using System.Windows.Controls;
namespace LocalPilot {
internal static class SpeechIntent {
    static string Clean(string line){
        return Regex.Replace(line.Trim().TrimEnd('.','!','?','।',','),@"\s+"," ").ToLowerInvariant();
    }
    public static string SessionWord(string line){
        var s=Clean(line);
        s=Regex.Replace(s,@"^(?:(?:hey |okay )?(?:local ?pilot|pilot)[, ]+)?(?:please |कृपया |કૃપા કરીને )?","");
        s=Regex.Replace(s,@"(?:,? please| now)$","");
        // The English recognizer occasionally repeats the last consonant.
        // Only normalize a standalone session control, never search or draft content.
        if(Regex.IsMatch(s,@"^s+t+o+p+(?: (?:listening|listen|recording|pilot|everything|the task|the session))?$"))return "stop";
        // Dismiss only the current pending clarification/choice. Never used for an executing task.
        // "cancel that" is intentionally treated as stop (safer during execution).
        if(Regex.IsMatch(s,@"^(?:never ?mind|skip that|forget it|forget that|drop it)$"))return "dismiss";
        if(Phrases.StopWord(s)||Regex.IsMatch(s,@"^(?:stop listening|end session|stop pilot|stop everything|cancel (?:task|that|it)|सुनना बंद (?:करो|कर दो|कर दीजिए)|સાંભળવાનું બંધ (?:કરો|કરી દો|કરી આપો))$"))return "stop";
        if(Regex.IsMatch(s,@"^(?:pause listening|pause actions|pause commands|pause session|hold on|थोड़ा रुको|थोड़ी देर रुको|થોડી વાર રોકો|થોભો)$"))return "pause";
        if(Regex.IsMatch(s,@"^(?:resume listening|resume actions|resume commands|resume|continue listening|फिर से सुनो|दोबारा सुनो|ફરી સાંભળો|ફરી શરૂ કરો)$"))return "resume";
        return "";
    }
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string Marker=@"(?:no(?:[, ]+(?:actually|instead|wait|i mean))?|actually|i mean|correction|नहीं(?: बल्कि| मेरा मतलब)?|मेरा मतलब|ના(?: ખરેખર| મારો મતલબ)?|મારો મતલબ)";
    static readonly Regex RepairMarker=new Regex(@"(?:^|[\s,।]+)"+Marker+@"(?:[\s,:।]+|$)",Opt);
    static readonly Regex ReplaceSuffix=new Regex(@" (?:instead|की जगह|ના બદલે)[.!?।]*$",Opt);
    static bool Literal(string text){
        // A payload can begin with a correction word. Never parse it as an instruction.
        if(Regex.IsMatch(text,@"^(?:search|find|ask|look up|youtube|you tube|google|web|write|type|take a note|make a note|create a note|नोटपैड में लिखो|નોટપેડમાં લખો|सर्च|खोजो|पूछो|સર્ચ|શોધો|પૂછો)(?:[ :]|$)",Opt))return true;
        var c=Command.Parse(text);
        return c.Kind=="Note"||c.Kind=="Field"||c.Kind=="Ask"||c.Kind=="ScreenAsk"||c.Kind=="Files"||c.Kind=="Browser"||
            (c.Kind=="Web"&&c.Value.Contains("?"))||
            Regex.IsMatch(text,@" (?:सर्च करो|खोजो|खोजें|શોધો|સર્ચ કરો)[.!?।]*$",Opt);
    }
    // Only a complete replacement instruction is eligible. Never infer an omitted
    // verb from a previous phrase or replay a completed action.
    public static bool Repair(string line,out string replacement,out bool newPhrase){
        replacement=line;newPhrase=false;
        if(line.Length>500)return false;
        var match=RepairMarker.Match(line);
        if(!match.Success)return false;
        string before=line.Substring(0,match.Index).Trim();
        newPhrase=before.Length==0;
        if(!newPhrase&&(Literal(line)||!Command.Parse(before).Explicit||Literal(before)))return false;
        string after=line.Substring(match.Index+match.Length).Trim();
        if(!Literal(after)){
            after=ReplaceSuffix.Replace(after,"").Trim();
            // A second correction needs clarification. Do not guess which one wins.
            if(RepairMarker.IsMatch(after))after="";
        }
        replacement=after;
        return true;
    }
    public static string Correct(string line){
        string replacement;bool across;
        return Repair(line,out replacement,out across)?replacement:line;
    }
    internal static bool SameInput(uint? start,uint? now,IntPtr origin,IntPtr foreground){
        return start.HasValue&&start==now&&origin!=IntPtr.Zero&&origin==foreground;
    }
    internal static bool FreshPhrase(int serial,bool final,int invalidThrough,ref int completed){
        if(serial<=completed||serial<=invalidThrough)return false;
        if(final)completed=serial;
        return true;
    }
    internal static bool Replaces(Command prior,Command next){
        if(prior==null||!prior.Explicit||!next.Explicit)return false;
        return prior.Kind!=next.Kind||prior.Label!=next.Label||
            !string.Equals(prior.Value,next.Value,StringComparison.OrdinalIgnoreCase);
    }

    // While a spoken command is executing, ignore new non-control utterances so
    // they cannot replace the visible transcript or be queued as stale work.
    // Stop/cancel remains available. A full correction can still interrupt.
    public static bool BlockWhileDispatching(string line, bool directMode, bool dispatching){
        if(!directMode||!dispatching)return false;
        string replacement; bool across;
        if(Repair(line, out replacement, out across)) return false;
        return SessionWord(line)!="stop";
    }
    public static string Preview(string s){
        if(s.Length>500)return "Hearing speech";
        if(SessionWord(s)!="")return "Session control";
        var c=Command.Parse(Correct(s));
        if(!c.Explicit)return "Hearing speech";
        switch(c.Kind){
            case "Browser":case "Web":return "Online · "+c.Label;
            case "Control":case "Guide":case "Follow":return "Window control";
            case "Window":return "Windows · "+c.Label;
            case "Note":return "New local note";
            case "Files":return "File search";
            default:return c.Label;
        }
    }
}
internal sealed partial class Shell {
    bool paused;
    uint? spokenInputStamp;
    int invalidSpeechThrough;
    string interim="";
    Button pauseButton;
    void PauseActions(bool value){
        if(mode!="Direct"||mic==null||!loop||value==paused)return;
        paused=value;interim="";ClearContext();ClearTurn();
        // Commands captured before a pause or before a manual resume must not
        // arrive from the decoder and run after resuming.
        invalidSpeechThrough=Math.Max(invalidSpeechThrough,mic.CurrentSerial);
        if(paused){
            cancel.Cancel();cancel=new CancellationTokenSource();
            if(ring!=null){ring.Close();ring=null;}
        }
        if(pauseButton!=null)pauseButton.Content=paused?"Resume":"Pause";
        string message=paused?"Mic on · Say “resume listening” or “stop”.":"Listening again. Say the next task.";
        if(caption!=null)caption.Text=message;
        Status(paused?"Actions paused":"Listening",message);
    }
    static bool CanApplySpeech(uint? start,IntPtr origin){
        try{return SpeechIntent.SameInput(start,Executor.Stamp(),origin,Desk.GetForegroundWindow());}
        catch{return false;}
    }
    void InterruptSpeech(string title,string message){
        if(loop&&mode=="Direct")PauseActions(true);
        else Reset();
        Report(title,message);
    }
    bool HandleSpeechControl(string line,bool final){
        if(mode=="Draft")return false;
        var word=SpeechIntent.SessionWord(line);
        if(word=="stop"&&(final||loop)){
            bool practice=labTarget!=null&&!simulating;
            Stop();
            if(practice)Status("Voice test stopped","Spoken Stop detected. Microphone off.");
            return true;
        }
        if(mode!="Direct")return false;
        if(word=="pause"||word=="resume"){
            if(final){if(loop)PauseActions(word=="pause");else Stop();}
            return true;
        }
        if(word=="dismiss"&&final&&pending!=null&&!dispatching&&!busy){
            ClearTurn();
            Report("Cancelled suggestion","Listening for a new task.");
            return true;
        }
        return paused;
    }
}
}

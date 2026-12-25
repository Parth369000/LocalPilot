using System;
using System.IO;
using System.Linq;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
// Compare the *audio* with the original hypothesis and the small built-in
// control vocabulary. A change is editable and cannot authorize dispatch.
internal static class EnglishCommandCheck {
    static readonly string[] commands={
        "click decrease","click increase","turn on quiet hours","turn off quiet hours",
        "turn on focus mode","turn off focus mode","select grid view","select list view"
    };
    static readonly SemaphoreSlim slot=new SemaphoreSlim(1,1);
    internal static string Candidate(string heard){
        if(heard.Length>64||!Regex.IsMatch(heard,@"^[a-z]+(?: [a-z]+){1,6}$")||
            !Dialogue.SafeTopic(heard)||SpeechIntent.SessionWord(heard)!="")return null;
        string line=NaturalSpeech.WithoutCourtesy(heard);
        if(commands.Contains(line)||Regex.IsMatch(line,@"\b(?:and|then|or|instead|except|never|stop|cancel|actually|without)\b"))return null;
        string lead=heard.Substring(0,heard.Length-line.Length);
        // For longer commands keep the direction, unit, quantity and
        // courtesy wording fixed. Never propose a different destination.
        var scroll=Regex.Match(line,@"^scr[a-z]{1,6} ((?:up|down) (?:one |a )?page)$");
        if(scroll.Success&&!line.StartsWith("scroll ",StringComparison.Ordinal))
            return lead+"scroll "+scroll.Groups[1].Value;
        var timer=Regex.Match(line,@"^((?:start|set) a ti[a-z]+(?: [a-z])?) (for [a-z]+ (?:minutes?|seconds?|hours?))$");
        if(timer.Success){
            string prefix=line.StartsWith("set ")? "set a timer":"start a timer";
            string proposed=prefix+" "+timer.Groups[2].Value;
            var parsed=TimeAgent.Parse(proposed);
            if(parsed!=null&&parsed.Value!="invalid"&&Dialogue.Nearby(timer.Groups[1].Value,prefix)>0)
                return lead+proposed;
        }
        var app=Regex.Match(line,@"^(open [a-z]+(?: [a-z]+)?) (for me|please)$");
        if(app.Success&&Command.Parse(app.Groups[1].Value).Suggested&&Command.Parse(heard).Kind=="Help")
            return lead+"open note pad "+app.Groups[2].Value;
        var matches=commands.Where(cmd=>{
            var target=Request.Parse(cmd);
            if(target.Verb=="click"){
                // Permit a single verb error only with an exact button name.
                return Regex.IsMatch(line,@"^c[a-z]{3,5} "+target.Label+"$")&&Dialogue.Nearby(line,cmd)==1;
            }
            string prefix=target.Verb+" ";
            if(!line.StartsWith(prefix,StringComparison.Ordinal))return false;
            string label=line.Substring(prefix.Length);
            return label.Split(' ').Length==2&&Dialogue.Nearby(label,target.Label)>0;
        }).Take(2).ToArray();
        return matches.Length==1?lead+matches[0]:null;
    }
    static string Listen(byte[] pcm,string heard,string candidate,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var recognizer=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.TwoLetterISOLanguageName=="en");
        if(recognizer==null)return heard;
        string lead=heard.Substring(0,heard.Length-NaturalSpeech.WithoutCourtesy(heard).Length);
        using(var engine=new SpeechRecognitionEngine(recognizer))
        using(var stream=new MemoryStream(pcm,false)){
            // Include the original words as a competing choice. A constrained
            // grammar containing only the proposed action would force a match.
            var options=commands.Select(c=>lead+c).Concat(new[]{candidate,heard}).Distinct().ToArray();
            var grammar=new GrammarBuilder{Culture=recognizer.Culture};
            grammar.Append(new Choices(options));
            engine.LoadGrammar(new Grammar(grammar));
            engine.SetInputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            ct.ThrowIfCancellationRequested();
            var result=engine.Recognize();
            return result!=null&&result.Confidence>=.65f&&result.Text==candidate?candidate:heard;
        }
    }
    internal static string Refine(string heard,byte[] pcm,CancellationToken ct){
        string candidate=Candidate(heard);
        if(candidate==null||!slot.Wait(0,ct))return heard;
        // If an installed engine is slow or unavailable, keep the local ONNX
        // transcript. A late result has no callback or execution path.
        var task=Task.Run(()=>{
            try{return Listen(pcm,heard,candidate,ct);}
            catch(Exception){return heard;}
            finally{slot.Release();}
        });
        bool done=task.Wait(1600,ct);
        ct.ThrowIfCancellationRequested();
        return done?task.Result:heard;
    }
}
}

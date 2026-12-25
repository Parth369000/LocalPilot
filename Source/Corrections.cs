using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace LocalPilot {
// What a sentence said during a task means for that task. Pure text rules, no model.
// None: not for us. Change: Text replaces the task. Next: Text follows it. Skip: Text names a control to leave alone.
// Halt: drop the task. Ask: the user objected, but not clearly enough to act on.
internal sealed class Correction {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal string Kind,Text="";
    // The user marked it as a correction, or as an addition, in so many words.
    internal bool Led;
    static Correction Is(string kind,string text="",bool led=false){return new Correction{Kind=kind,Text=text,Led=led};}
    static readonly Regex Objects=new Regex(@"^(?:(?:oh|sorry|no|nope|wait|actually|i mean(?:t)?|correction|नहीं|मेरा मतलब|ના|મારો મતલબ)(?:[\s,.;:।]+|$))+",Opt);
    static readonly Regex Adds=new Regex(@"^(?:and then|after that|and also|then|also|next|and|फिर|उसके बाद|और|પછી|ત્યાર પછી|અને)[\s,]+",Opt);
    static readonly Regex Instead=new Regex(@"[\s,]+(?:instead|की जगह|ના બદલે)$",Opt);
    static readonly Regex Fine=new Regex(@"^(?:(?:no|actually|yes|yeah|ok|okay|and|that|that's|it's|it|is|all|good|great|fine|perfect|right|correct|thanks|thank you|problem|worries|go on|go ahead|continue|carry on|never mind|keep going)(?:[\s,]+|$))+$",Opt);
    static readonly Regex Leave=new Regex(@"^(?:please )?(?:(?:do not|don't|dont|not)(?: (?:touch|change|click|press|select|use|do|turn on|turn off))?|skip|leave(?: out)?|without)(?: the)? (.+?)(?: alone| out| as it is)?$",Opt);
    static readonly Regex Flip=new Regex(@"^(?:turn |switch )?(?:it |that )?(?:back )?(on|off)(?: again)?$",Opt);
    static string Clean(string s){return Regex.Replace((s??"").Replace('’','\'').Trim().TrimEnd('.','!','?','।',',').Trim(),@"\s+"," ");}
    static bool Full(string s){
        if(s=="")return false;
        var c=Command.Parse(s);return c.Explicit&&!c.Suggested&&c.Kind!="Help"&&c.Kind!="About";
    }
    static Item Named(string label,IEnumerable<Item> seen){
        label=Regex.Replace(label,@"^the |(?: button| checkbox| option| tab)$","",Opt).Trim();
        var hits=(seen??new Item[0]).Where(x=>x.Kind!="Text"&&String.Equals(x.Name,label,StringComparison.OrdinalIgnoreCase)).ToList();
        return hits.Count==1?hits[0]:null;
    }
    internal static Correction Read(string said,Command now,string task,IList<Item> seen){
        string s=Clean(said);
        if(s==""||s.Length>300)return Is("None");
        // "no" alone is an objection. "no problem" is not.
        if(Regex.IsMatch(s,@"^(?:no|nope|wait|नहीं|ના)(?:[\s,]+(?:no|nope|wait|नहीं|ના))*$",Opt))return Is("Halt","",true);
        if(Fine.IsMatch(s))return Is("None");
        string rest=Clean(Objects.Replace(s,""));bool led=rest!=s;
        if(Instead.IsMatch(rest)){rest=Clean(Instead.Replace(rest,""));led=true;}
        if(rest=="")return Is("Ask","",true);
        var leave=Leave.Match(rest);
        if(leave.Success&&!Full(rest)){
            var a=Named(leave.Groups[1].Value,seen);
            if(a!=null)return now!=null&&now.Kind=="Goal"?Is("Skip",a.Name,true):Is("Halt","",true);
            return led?Is("Ask","",true):Is("None");
        }
        if(led){
            // A second correction inside the first needs a clearer sentence.
            string after;bool across;
            if(SpeechIntent.Repair(rest,out after,out across))return Full(after)?Is("Change",after,true):Is("Ask","",true);
            string whole=rest;
            rest=Clean(Regex.Replace(rest,@"^(?:make (?:it|that)|change (?:it|that) to|use|do) (?=\S)","",Opt));
            var one=now!=null&&now.Kind=="Control"&&AdaptiveSteps.Split(now.Value).Length==1?Request.Parse(now.Value):null;
            var flip=Flip.Match(rest);
            // "it" is the control just named. Without exactly one, there is nothing safe to assume.
            if(flip.Success)return one!=null&&one.Verb.StartsWith("turn ",StringComparison.Ordinal)?Is("Change","turn "+flip.Groups[1].Value.ToLowerInvariant()+" "+one.Label,true):Is("Ask","",true);
            if(Full(rest))return Is("Change",rest,true);
            var item=Named(rest,seen);
            if(one!=null&&item!=null){
                // The same verb on another control of a fitting kind. It is reviewed like any other change.
                string verb=item.Kind=="Button"?"click":item.Kind=="TabItem"||item.Kind=="RadioButton"?"select":item.Kind=="CheckBox"&&one.Verb.StartsWith("turn ",StringComparison.Ordinal)?one.Verb:null;
                return verb==null?Is("Ask","",true):Is("Change",verb+" "+item.Name,true);
            }
            if(now!=null&&now.Kind=="Goal")return Amend(now.Value," Correction: ",whole);
            return Is("Ask","",true);
        }
        string more=Clean(Adds.Replace(rest,""));bool adds=more!=rest;
        string fixedText;bool newPhrase;
        if(SpeechIntent.Repair(more,out fixedText,out newPhrase)&&!newPhrase)more=fixedText;
        if(Full(more))return Is("Next",more,adds);
        if(Regex.IsMatch(rest,@"^also ",Opt)&&now!=null&&now.Kind=="Goal")return Amend(now.Value," Also: ",more);
        return Is("None");
    }
    static Correction Amend(string goal,string word,string words){
        string text=goal.TrimEnd('.',' ')+"."+word+words;
        return GoalAgent.Suitable(text)&&GoalAgent.Suitable(words)?Is("Change","goal: "+text,true):Is("Ask","",true);
    }
}
internal sealed partial class Shell {
    // The task in progress, kept so a correction can refer to it and so nothing already done is repeated.
    sealed class Unfinished {
        internal string Text;internal Command Now;internal List<Item> Seen;internal Task Ending;
        internal readonly List<string> Done=new List<string>();
        internal string Sent; // sent, but not yet read back
        internal readonly Stopwatch Age=Stopwatch.StartNew();
        internal List<string> History(){
            var all=Done.Select(x=>x+" -> done").ToList();
            if(Sent!=null)all.Add(Sent+" -> sent, result not checked");
            return all;
        }
        internal string Summary(){
            return (Done.Count==0?"":"Already done: "+String.Join(", ",Done)+". ")+(Sent==null?"":"May already have happened: "+Sent+". ");
        }
    }
    Unfinished running,paperwork;bool correcting;string carried="";
    List<string> goalSoFar;readonly HashSet<string> leaveAlone=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> nextUp=new Queue<string>();
    SpeechSession ear;bool earFailed;

    // A second, clearly shown listener while a task runs. It can change or stop the task. It can never approve anything.
    void EarTick(){
        bool working=bar&&(busy||dispatching||review||correcting);
        if(!working)earFailed=false;
        if(ear!=null){
            if(!talk||!bar||!w.IsVisible||settingUp||closing||mic!=null){EndEar();return;}
            if(!working&&!ear.Pending&&!ear.Speaking)return; // TalkAgain hands over to the normal listener
            EarFace();return;
        }
        if(!working||!talk||earFailed||mic!=null||!voiceAllowed||settingUp||closing||!w.IsVisible||mode!="Direct")return;
        var found=simulating?new AudioDevice{Number=-1,Title="Test input"}:selectedDevice==null?null:AudioDevice.List().FirstOrDefault(a=>a.Number==selectedDevice.Number&&a.Title==selectedDevice.Title);
        if(found==null){earFailed=true;return;}
        var session=new SpeechSession(language,true,true);
        session.Transcript=(s,final)=>{
            uint? stamp=session.LastInputStamp;bool cut=session.LastTruncated,unsure=session.LastOriginal!=null;var origin=session.LastOrigin;
            w.Dispatcher.BeginInvoke(new Action(()=>{if(ear==session&&!closing)Overheard(s,final,cut,unsure,stamp,origin);}));
        };
        session.Ended=reason=>w.Dispatcher.BeginInvoke(new Action(()=>{if(ear==session){if(reason!=""&&!session.HasSpeech&&!session.HasAudio)earFailed=true;EndEar();}}));
        ear=session;P<TextBlock>("Caption").Text="";
        try{session.Start(found.Number);}catch(Exception){earFailed=true;EndEar();return;}
        BarState();EarFace();
    }
    void EndEar(){
        if(ear==null)return;
        var old=ear;ear=null;try{old.Dispose();}catch(Exception){}
        if(!closing)Footer();
    }
    void EarFace(){
        P<TextBlock>("Phase").Text=!ear.Loaded?"Getting ready…":ear.Speaking||ear.Pending?"Hearing you. The next step waits.":teaching?"Listening. Say “next”, “do it for me” or “stop”.":review?"Listening. Say what to change, or “stop”. Approve with the button.":"Listening while I work. Say “actually…”, “then…” or “stop”.";
        int i=0;foreach(Border b in P<StackPanel>("Levels").Children){b.Height=5+Math.Min(17,ear.Meter*(i%5==2?26:i%2==1?20:14));i++;}
    }
    void Overheard(string s,bool final,bool cut,bool unsure,uint? stamp,IntPtr origin){
        if(!talk)return;
        s=s.Trim();if(s=="")return;
        var word=SpeechIntent.SessionWord(s);
        if(word=="stop"){Stop();return;}
        P<TextBlock>("Caption").Text=s;
        if(!final)return;
        if(!busy&&!dispatching&&!review&&!correcting){
            // The task ended while this was being said. It is simply the next request.
            if(cut||unsure||word!=""||Dialogue.Fragment(s))return;
            EndEar();spokenInputStamp=stamp;BarSpoken(SpeechIntent.Correct(s),origin);return;
        }
        if(correcting)return;
        if(cut||unsure){Hint("I did not catch that. Say it again.");return;}
        if(word=="pause"){Halt("Paused by you");return;}
        if(LessonWord(s))return;
        if(Regex.IsMatch(s,@"^(?:yes|yeah|approve|ok|okay|do it|run it|go ahead|हाँ|हां|હા)[.!]*$",RegexOptions.IgnoreCase)&&review){Hint("Approve with the button or Ctrl+Enter. Voice cannot approve.");return;}
        Apply(Correction.Read(s,running==null?null:running.Now,running==null?"":running.Text,running==null?null:running.Seen),running,s,stamp);
    }
    void Hint(string text){P<TextBlock>("Caption").Text=text;}
    void Halt(string title){
        string done=running==null?"":running.Summary();
        nextUp.Clear();carried="";goalSoFar=null;Reset();
        Report("Stopped",title+". "+(done==""?"Nothing was changed.":done));
    }
    void Apply(Correction c,Unfinished from,string said,uint? stamp){
        switch(c.Kind){
            case "Halt":Halt("You said “"+said+"”");return;
            case "Ask":
                Halt("You said “"+said+"”. Say the whole change, for example “actually turn on Focus mode”");return;
            case "Skip":
                if(from==null)return;
                if(from.Done.Concat(new[]{from.Sent??""}).Any(x=>x.EndsWith(" "+c.Text,StringComparison.OrdinalIgnoreCase))){Halt(c.Text+" was already used");return;}
                leaveAlone.Add(c.Text);Change("goal: "+from.Now.Value,from,stamp);return;
            case "Change":Change(c.Text,from,stamp);return;
            case "Next":
                if(nextUp.Count>=3){Hint("Three tasks are already waiting.");return;}
                nextUp.Enqueue(c.Text);Hint("Next: "+c.Text);return;
            default:Hint("Heard “"+ShortWords(said,60)+"”. Say “actually…” to change the task.");return;
        }
    }
    // Stops the running task, waits until it has really ended, then starts the changed one through the normal path and its review.
    async void Change(string next,Unfinished from,uint? stamp){
        correcting=true;int v=0;
        try{
            v=Reset();Report("Changing the task",next);
            if(from!=null&&from.Ending!=null){
                await Task.WhenAny(from.Ending,Task.Delay(4000));
                if(v!=rev)return;
                if(!from.Ending.IsCompleted){Report("Could not change the task","The earlier task is still ending. Check the window, then say it again.");return;}
            }
            carried="Changed to “"+Regex.Replace(next,"^goal: ","")+"”."+(leaveAlone.Count==0?"":" Leaving alone: "+String.Join(", ",leaveAlone)+".")+(from==null||from.Summary()==""?"":" "+from.Summary().Trim());
            var c=Command.Parse(next);
            goalSoFar=c.Kind=="Goal"&&from!=null?from.History():null;
            if(c.Kind!="Goal")leaveAlone.Clear();
            fromSpeech=true;try{input.Text=Regex.Replace(next,"^goal: ","");input.CaretIndex=input.Text.Length;}finally{fromSpeech=false;}
            TakeAgain();
            // Tasks with no review of their own ask first if the mouse or keyboard was used while speaking.
            bool reviewed=c.Kind=="Goal"||c.Kind=="Across"||c.Kind=="Teach"||c.Kind=="Control"||NeedsReview(c);
            if(!reviewed&&stamp.HasValue&&Executor.Stamp()!=stamp.Value&&!OnlyMoved(Desk.GetForegroundWindow()==hwnd,barTouch,touchMark)){
                if(!Approve("Run “"+next+"”?\nYou used the mouse or keyboard while speaking.","Check your words","Run it")||v!=rev){if(v==rev)Report("Cancelled","Nothing sent.");return;}
            }
            correcting=false;
            await Direct(next,v);
        }finally{correcting=false;if(v==rev){carried="";goalSoFar=null;leaveAlone.Clear();BarState();}}
    }
    // Typing in the bar pauses the task at once. If the typed line is a correction, it applies to that task.
    void RememberTyped(){
        if(bar&&running!=null&&(busy||dispatching))paperwork=running;
    }
    bool TypedCorrection(string text){
        var from=paperwork;paperwork=null;
        if(!bar||from==null||from.Age.Elapsed.TotalSeconds>120)return false;
        var c=Correction.Read(text,from.Now,from.Text,from.Seen);
        if(!c.Led||c.Kind=="None")return false;
        if(c.Kind=="Next"){
            // The first task was paused by typing. It continues only if none of it had been done.
            if(from.Done.Count>0||from.Sent!=null){Change(c.Text,from,null);return true;}
            nextUp.Clear();nextUp.Enqueue(c.Text);Change(from.Now!=null&&from.Now.Kind=="Goal"?"goal: "+from.Now.Value:from.Text,from,null);return true;
        }
        Apply(c,from,text,null);return true;
    }
    // Starts what was asked to follow. If the task before it did not finish, it is dropped, not run.
    bool RunNext(){
        if(nextUp.Count==0||BarActive||ear!=null&&(ear.Speaking||ear.Pending)||pending!=null)return false;
        string title=L("State").Text;
        if(GoalAgent.Dropped(actionStatus)||Matters(title)&&!title.StartsWith("Timer",StringComparison.Ordinal)||title.StartsWith("Stopped",StringComparison.Ordinal)){
            string lost=String.Join(", ",nextUp);nextUp.Clear();
            Report(title,L("Status").Text+" Not started: "+lost+".");return false;
        }
        string next=nextUp.Dequeue();
        fromSpeech=true;try{input.Text=next;input.CaretIndex=next.Length;}finally{fromSpeech=false;}
        int v=Reset();TakeAgain();RunQueued(next,v);return true;
    }
    async void RunQueued(string next,int v){await Direct(next,v);}
    // While the user is speaking, the next step waits, for at most four seconds.
    async Task<bool> WaitForSpeech(CancellationToken ct){
        if(ear==null||!ear.Speaking&&!ear.Pending)return false;
        var clock=Stopwatch.StartNew();int quiet=0;
        while(quiet<2&&clock.ElapsedMilliseconds<4000){
            await Task.Delay(50,ct);
            quiet=ear!=null&&(ear.Speaking||ear.Pending)?0:quiet+1;
        }
        return true;
    }
}
}

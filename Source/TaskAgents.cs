using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
namespace LocalPilot {
internal static class NoteAgent {
    internal static Command Parse(string s){
        var m=Regex.Match(s,@"^(?:(?:open |start )?(?:a new )?note ?pad(?: and then| and| then|,)? (?:type|write|enter|take a note)(?: that| saying)?|(?:take|make|write|create) (?:a )?(?:new )?note(?: saying| that)?|नोटपैड में लिखो|નોટપેડમાં લખો)[: ]+(.+)$",RegexOptions.IgnoreCase);
        if(m.Success)return new Command("Note",m.Groups[1].Value,"New note");
        m=Regex.Match(s,@"^(?:write|type) (.+) (?:in|into) (?:a new )?note ?pad$",RegexOptions.IgnoreCase);
        return m.Success?new Command("Note",m.Groups[1].Value,"New note"):null;
    }
    internal static string Create(string root,string text,CancellationToken ct,uint? stamp=null){
        if(String.IsNullOrWhiteSpace(root)||!Directory.Exists(root)||String.IsNullOrWhiteSpace(text)||text.Length>500)throw new Exception("Check Documents and try a shorter note.");
        ct.ThrowIfCancellationRequested();
        Executor.Unchanged(stamp);
        string dir=Path.Combine(root,"LocalPilot Notes");
        if((Directory.CreateDirectory(dir).Attributes&FileAttributes.ReparsePoint)!=0)throw new Exception("Select a local Documents folder.");
        string file=Path.Combine(dir,DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")+" "+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
        ct.ThrowIfCancellationRequested();
        Executor.Unchanged(stamp);
        using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write))using(var sw=new StreamWriter(f,new UTF8Encoding(true)))sw.Write(text);
        if(File.ReadAllText(file)!=text)throw new IOException("Check the note in Documents.");
        return file;
    }
}
internal static class ControlAgent {
    internal static Command Parse(string text){
        string line=AdaptiveSteps.Ordered(Phrases.Translate(text,new List<Item>()).TrimEnd('.','!','?','।'));
        line=Regex.Replace(line,@"^(turn (?:on|off) )(?:(?:foks|folks|focas|focuss|focuse|fokus|focs|fokes|fox) (?:mode|mod)|focus (?:mod|mood))$","$1focus mode",RegexOptions.IgnoreCase);
        line=Regex.Replace(line,@"^(click|press) (?:on )?(?:the )?(.+?)(?: button)?$","$1 $2",RegexOptions.IgnoreCase);
        if(Regex.IsMatch(line,@"^(?:click|press|turn on|turn off|check|uncheck|enable|disable|select|choose|switch on|switch off|tick|untick) ",RegexOptions.IgnoreCase))
            return new Command("Control",line,"Use window");
        return null;
    }
    internal static bool Automatic(List<Step> steps){
        return steps.All(x=>Regex.IsMatch(x.Control.Name,@"^(?:increase|decrease|focus mode|quiet hours|grid view|list view|zoom in|zoom out|play|pause|mute|unmute|back|forward|home|help|settings|new tab|next tab|previous tab|view|next page|previous page|bold|italic|underline|wrap text|word wrap|dark mode|light mode|full screen|show sidebar|hide sidebar|search|all|images|videos|news|maps|tools|history|favorites|bookmarks|[0-9]|plus|minus|multiply by|divide by|equals|clear entry)$",RegexOptions.IgnoreCase));
    }
    internal static List<Step> Plan(Target t,string line,List<Item> rows){
        var steps=Flow.Plan(t,line,rows);
        if(steps.Count==0)throw new Exception("No matching controls.");
        return steps;
    }
    internal static async Task<string> Execute(Target t,List<Step> steps,uint stamp,CancellationToken ct){
        string response="";
        foreach(var step in steps){
            ct.ThrowIfCancellationRequested();Desk.Check(t);
            if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window changed. Say the command again in the intended app.");
            response=await Task.Run(()=>Executor.Dispatch(t,step.Control,step.Verb,"",stamp,ct));
            if(step.Verb!="click"&&!response.StartsWith("Verified"))throw new Exception(response);
            if(step!=steps.Last())await Task.Delay(260,ct);
        }
        return steps.Count+" step(s) in "+t.Name+" · "+response;
    }
}
internal sealed partial class Shell {
    bool dispatching,endingSession;
    IntPtr spokenWindow;
    string actionStatus="";
    internal void Report(string title,string detail){
        Status(title,detail);
        actionStatus=title+" · "+detail;
        if(caption!=null&&strip!=null)caption.Text=actionStatus;
    }
    Target ActiveTaskWindow(IntPtr expected,bool restore=false){
        var current=Desk.GetForegroundWindow();
        if(expected==IntPtr.Zero&&current!=hwnd)
            throw new Exception("Focus changed. Return to Direct and select the intended window.");
        if(expected!=IntPtr.Zero&&expected!=current)
            throw new Exception("The active window changed while recognizing speech. Repeat the task.");
        if(current==hwnd){
            // A minimized selection cannot pass a control scan. Restore still requires
            // the exact original window, title, process, and process start time.
            if(restore&&target!=null)return WindowAgent.Resolve(Desk.Windows(true),"",target);
            if(target!=null)Desk.Check(target);
            return target;
        }
        return Desk.Windows().FirstOrDefault(x=>x.H==current);
    }
    internal static bool NeedsReview(Command c){
        return c.Kind=="Web"||c.Kind=="Browser"||c.Kind=="Note"||c.Kind=="App"&&c.Label=="VS Code"||
            c.Suggested&&(c.Kind=="App"||c.Kind=="Folder");
    }
    static string ReviewDirect(Command c){
        if(c.Kind=="Note")return "Create a new text file in Documents → LocalPilot Notes and open it in Notepad? Documents may use cloud sync.\n\n"+c.Value;
        if(c.Kind=="App"||c.Kind=="Folder")return (c.Suggested?"Local suggestion for “"+c.Original+"”\n\n":"")+"Open "+c.Label+"?"+(c.Label=="VS Code"?" It may reopen workspaces and run extensions.":"")+"\n\n"+c.Value;
        var uri=new Uri(c.Value);
        if(uri.Scheme!="https")throw new Exception("Unsupported destination.");
        if(SearchWords(c)!=null)return "Search "+uri.Host+" in "+(c.Kind=="Browser"?c.Label:"your default browser")+"?\n\nOnly the words below go in the query. The site also receives normal browser data and applicable cookies. History may sync. No paid AI API is called.";
        return "Open "+uri.Host+" using "+(c.Kind=="Browser"?c.Label:"your default browser")+"?\n\n"+Uri.UnescapeDataString(c.Value)+
            "\n\nThis site receives the URL and normal browser data, including applicable cookies. History may sync. No paid API is called.";
    }
    static string SearchWords(Command c){
        if(c.Kind!="Web"&&c.Kind!="Browser")return null;
        foreach(string prefix in new[]{"https://www.google.com/search?q=","https://www.youtube.com/results?search_query="})
            if(c.Value.StartsWith(prefix,StringComparison.Ordinal))return Uri.UnescapeDataString(c.Value.Substring(prefix.Length));
        return null;
    }
    internal static string CorrectSearch(Command c,string words){
        if(SearchWords(c)==null||String.IsNullOrWhiteSpace(words)||words.Length>500||words.Any(Char.IsControl))
            throw new Exception("Use a nonempty search of up to 500 characters. Nothing sent.");
        return c.Value.Substring(0,c.Value.IndexOf('=')+1)+Uri.EscapeDataString(words.Trim());
    }
    bool ApproveDirect(Command c){
        string words=SearchWords(c);
        TextBox query=words==null?null:new TextBox{Text=words,AcceptsReturn=false,TextWrapping=TextWrapping.Wrap,
            MaxHeight=95,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8),FontSize=16,MaxLength=500};
        if(!Approve(ReviewDirect(c),"Review request",c.Kind=="Note"?"Save new note":query!=null?"Search once":"Open once",query))return false;
        if(query!=null)c.Value=CorrectSearch(c,query.Text);
        return true;
    }
    Target ScreenTarget(IntPtr origin){
        var selected=labTarget??target;
        if(selected==null&&origin!=IntPtr.Zero&&origin!=hwnd&&visualTarget==null&&registered){
            var candidate=Desk.Current(origin);
            if(candidate!=null){
                int before=rev;
                if(!Approve("Use accessible control names and states from this window?\n\n"+candidate.Name+"  /  "+candidate.Title+
                    "\n\nThe window stays selected until disconnected or stopped. Screen images stay off. Changes require separate review.",
                    "Choose current window","Use window")||rev!=before)
                    throw new OperationCanceledException("Window access declined.");
                Executor.Unchanged(acceptedInput);Desk.Check(candidate);
                selected=target=candidate;
                L("Pinned").Text=candidate.ToString();B("Pin").ToolTip=candidate.ToString();
                L("Target").Text=candidate.Title;B("Choose").ToolTip=candidate.ToString();Fill(new List<Item>());
            }
        }
        if(selected==null)throw new Exception("Choose a window first. Only its named controls will be read unless you allow screen text.");
        Desk.Check(selected);
        if(origin!=IntPtr.Zero&&origin!=hwnd&&origin!=selected.H)throw new Exception("The spoken command was in a different app. Choose that window first.");
        return selected;
    }
    async Task RunControl(Command command,Target t,int v,CancellationToken ct){
        if(t==null)throw new Exception("Choose a window first.");
        uint stamp=Executor.Stamp();
        Report("Reading "+t.Name,"Looking for "+command.Value);
        var observed=await Observe(t,v,ct);
        if(running!=null)running.Seen=observed.Controls;
        stamp=Settled(stamp).Value;
        if(command.Expected!=null){
            var fresh=Desk.Fresh(observed.Controls,command.Expected);
            if(!Same(t,command.Bound)||fresh.Name!=command.Expected.Name||fresh.Kind!=command.Expected.Kind)
                throw new Exception("The suggested control has changed. Ask again.");
        }
        List<Step> plan=null;string pointed=null;
        var parts=AdaptiveSteps.Split(command.Value);
        if(!command.Suggested&&labTarget==null&&AdaptiveSteps.CanReveal(t,parts,observed.Controls)){
            await RevealAndRun(t,parts,observed,v,ct,stamp);
            return;
        }
        try{plan=ControlAgent.Plan(t,command.Value,observed.Controls);}
        catch(Exception){
            if(command.Suggested||labTarget!=null||!Dialogue.SafeTopic(command.Value)||
              Regex.IsMatch(command.Value,@"\b(?:and|then|send|save|buy|confirm|allow|submit)\b",RegexOptions.IgnoreCase))throw;
            var request=Request.Parse(command.Value);
            if(observed.Controls.Any(a=>String.Equals(a.Name,request.Label,StringComparison.OrdinalIgnoreCase)))throw;
            if(request.Verb=="click"&&visualTarget!=null&&Thinker.Sees&&Dialogue.NearControl(command.Value,Dialogue.Choices(command.Value,t,observed))==null)
                pointed=request.Label;
            // A nonmatching spoken label can only offer a new, reviewed choice.
            else{
                Clarify(command.Value,new Command("Help","","Choose a control",false){Missing="intent"},
                    mic==null?IntPtr.Zero:spokenWindow,stamp,observed,request.Verb);
                return;
            }
        }
        if(pointed!=null){await PointAt(ActionAgent.Point("left",pointed),t,v,ct);return;}
        if(command.Expected!=null&&(plan.Count!=1||plan[0].Control.Key!=command.Expected.Key))
            throw new Exception("The suggestion did not identify one control.");
        bool allow=!command.Suggested&&Same(t,labTarget)&&Desk.GetForegroundWindow()==t.H;
        string result=await PerformPlan(t,plan,observed,v,ct,allow,stamp);
        if(v==rev&&!ct.IsCancellationRequested)Report("Window action",result);
    }
    // Only final speech is executable. Do not queue another mutation against a potentially changed window.
    async void DispatchSpeech(string phrase,int v,IntPtr origin,Command resolved=null){
        if(v!=rev||review||paused||mode!="Direct")return;
        if(dispatching||busy){Report("Still working","Please repeat after this task finishes.");return;}
        var c=resolved??Command.Parse(phrase);
        if(labTarget!=null&&!simulating){
            if(origin!=labTarget.H||Desk.GetForegroundWindow()!=labTarget.H){
                Report("Practice needs focus","Keep LocalPilot practice in front, then repeat the task.");return;
            }
            if(c.Kind!="Control"||!AdaptiveSteps.PracticeWords(c.Value)){
                Report("Practice did not match",mic.InputHint+" · Say “"+ExerciseWords(language)+"” and pause.");return;
            }
        }
        if(labTarget!=null&&!(simulating&&(c.Kind=="Guide"||c.Kind=="Follow"))&&(origin!=labTarget.H||Desk.GetForegroundWindow()!=labTarget.H||c.Kind!="Control"||
             !AdaptiveSteps.PracticeWords(c.Value))){
            Report("Practice only","Keep practice in front and say click increase. Say stop to end.");return;
        }
        dispatching=true;
        try{await Direct(phrase,v,origin,c,resolved==null);}
        finally{
            if(v==rev){
                dispatching=false;
                if(endingSession)EndHandsFree();
            }
        }
    }
    void EndHandsFree(){
        bool lab=labTarget!=null&&!simulating;
        string signal=mic==null?"":mic.InputHint;
        endingSession=false;var result=actionStatus;Reset();
        if(lab){Status("Voice test ended",signal+" · No verified 0 → 1. Microphone off. "+result);return;}
        if(result!="")Status("Session ended",result);
        else Status("Session ended","Microphone off. Press Hands-free to start another session.");
    }
}
}

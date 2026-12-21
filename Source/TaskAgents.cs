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
        string line=Phrases.Translate(text,new List<Item>()).TrimEnd('.','!','?','।');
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
    Target ActiveTaskWindow(IntPtr expected){
        var current=Desk.GetForegroundWindow();
        if(expected!=IntPtr.Zero&&expected!=current)
            throw new Exception("The active window changed while recognizing speech. Repeat the task.");
        if(current==hwnd){
            if(target!=null)Desk.Check(target);
            return target;
        }
        return Desk.Windows().FirstOrDefault(x=>x.H==current);
    }
    internal static bool NeedsReview(Command c){
        return c.Kind=="Web"||c.Kind=="Browser"||c.Kind=="Note"||c.Kind=="App"&&c.Label=="VS Code";
    }
    static string ReviewDirect(Command c){
        if(c.Kind=="Note")return "Create a new text file in Documents → LocalPilot Notes and open it in Notepad? Documents may use cloud sync.\n\n"+c.Value;
        if(c.Kind=="App")return "Launch VS Code? It may reopen workspaces and run extensions.\n\n"+c.Value;
        var uri=new Uri(c.Value);
        if(uri.Scheme!="https")throw new Exception("Unsupported destination.");
        return "Open "+uri.Host+" using "+(c.Kind=="Browser"?c.Label:"your default browser")+"?\n\n"+Uri.UnescapeDataString(c.Value)+
            "\n\nThis site receives the URL and normal browser data, including applicable cookies. History may sync. No paid API is called.";
    }
    Target ScreenTarget(IntPtr origin){
        var selected=labTarget??target;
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
        Executor.Unchanged(stamp);
        var plan=ControlAgent.Plan(t,command.Value,observed.Controls);
        bool allow=Same(t,labTarget)&&Desk.GetForegroundWindow()==t.H;
        string result=await PerformPlan(t,plan,observed,v,ct,allow,stamp);
        if(v==rev&&!ct.IsCancellationRequested)Report("Window action",result);
    }
    // Only final speech is executable. Do not queue another mutation against a potentially changed window.
    async void DispatchSpeech(string phrase,int v,IntPtr origin){
        if(v!=rev||review||paused||mode!="Direct")return;
        if(dispatching||busy){Report("Still working","Please repeat after this task finishes.");return;}
        var c=Command.Parse(phrase);
        if(labTarget!=null&&!(simulating&&(c.Kind=="Guide"||c.Kind=="Follow"))&&(origin!=labTarget.H||Desk.GetForegroundWindow()!=labTarget.H||c.Kind!="Control"||
             !Regex.IsMatch(c.Value,@"^(click (increase|decrease)|turn (on|off) (focus mode|quiet hours))$",RegexOptions.IgnoreCase))){
            Report("Practice only","Keep practice in front and say click increase. Say stop to end.");return;
        }
        if(!c.Explicit){
            ClearContext();
            Report("Waiting for a command",c.Kind=="Help"?c.Value:"Say “search for …” to send a query online. No action taken.");
            return;
        }
        dispatching=true;
        try{await Direct(phrase,v,origin);}
        finally{
            if(v==rev){
                dispatching=false;
                if(endingSession)EndHandsFree();
            }
        }
    }
    void EndHandsFree(){
        endingSession=false;var result=actionStatus;Reset();
        if(result!="")Status("Session ended",result);
        else Status("Session ended","Microphone off. Press Hands-free to start another session.");
    }
}
}

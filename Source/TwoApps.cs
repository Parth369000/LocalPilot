using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
// One request for one or two open windows named by the user: "in A turn on X, then in B select Y",
// "click X in A and select Y in B", or "copy the X field from A to the Y field in B".
// Reading the words uses text rules only. It never opens, chooses or changes a window.
internal sealed class AppTask {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal sealed class Part {
        internal string App,Words;   // App is empty for "here"
        internal Command Task;       // null when the local model must plan these words
        internal Target Where;internal Observation Seen;internal List<Step> Steps;internal Item Field;
        internal string Name {get{return ShortTitle(Where);}}
    }
    internal readonly List<Part> Parts=new List<Part>();
    internal string CopyField; // the field in Parts[0] whose text goes to the field in Parts[1]
    static string ShortTitle(Target t){return t.Title.Length>60?t.Title.Substring(0,59)+"…":t.Title;}

    static readonly Regex Between=new Regex(@",? (?:and then|and after that|after that|then|and|और फिर|उसके बाद|फिर|और|અને પછી|ત્યાર પછી|પછી|અને),? |[,;] ",Opt);
    static readonly Regex Within=new Regex(@"^(?:in|inside|over in|switch to|go to) (?:the )?",Opt);
    static readonly Regex Local=new Regex(@"^(?<app>.+?)(?:\s+(?:में|માં)|માં) (?:जाकर |જઈને )?(?<do>.+)$",Opt);
    static readonly Regex Copy=new Regex(@"^copy (?:the )?(?:text (?:of|in) )?(?:the )?(?<from>.+?)(?: field| text box)? (?:from|in) (?:the )?(?<a>.+?) (?:into|to) (?:the )?(?<to>.+?)(?: field| text box)? (?:in|of) (?:the )?(?<b>.+)$",Opt);
    static readonly Regex Here=new Regex(@"^(?:here|this|this (?:window|app)|the (?:current|front) (?:window|app)|यहाँ|यहां|અહીં)$",Opt);

    // "Do not click X" must never become a request to click, whatever the word order.
    static readonly Regex Negative=new Regex(@"\b(?:not|never|without|don'?t|don’t)\b|(?:^|\s)(?:मत|न|ना|नहीं|ન|ના|નહીં|નહિ)(?=\s|$)",Opt);
    static string App(string s){
        s=Regex.Replace(s.Trim().TrimEnd(','),@" (?:window|app|विंडो|ऐप|વિન્ડો|વિંડો|એપ)$","",Opt).Trim();
        if(s.Length<2||s.Length>80||Negative.IsMatch(s)||Regex.IsMatch(s,@"[,;]|\b(?:and|then|click|press|tap|turn|select|choose|type|write|enter|copy|check|uncheck|enable|disable)\b",Opt))return null;
        return Here.IsMatch(s)?"":s;
    }
    internal static Command Exact(string words){
        var c=DirectField.Parse(words);
        if(c!=null)return c.Kind=="Field"?c:null;
        string s=NaturalSpeech.Normalize(Regex.Replace(words,@"\s+"," "));
        c=Dialogue.WindowWords(s)??ControlAgent.Parse(s);
        return c!=null&&c.Kind=="Control"?c:null;
    }
    static Part Make(string app,string words,Func<string,bool> open){
        app=App(app);words=words.Trim().TrimEnd(',').Trim();
        if(app==null||words=="")return null;
        var task=Exact(words);
        if((task==null||task.Kind!="Field")&&Negative.IsMatch(words))return null;
        // Free wording needs a window that is really open, so an ordinary sentence with "in" is not mistaken for this.
        if(open!=null&&!open(app)||task==null&&(open==null||!GoalAgent.Suitable(words)))return null;
        return new Part{App=app,Words=words,Task=task};
    }
    static Part One(string s,Func<string,bool> open,bool after){
        s=s.Trim();Part found=null;
        var start=Within.Match(s);
        if(start.Success){
            string rest=s.Substring(start.Length);
            for(int at=rest.IndexOf(' ');at>0;at=rest.IndexOf(' ',at+1)){
                var p=Make(rest.Substring(0,at),Regex.Replace(rest.Substring(at+1),@"^(?:and then|and|then) ","",Opt),open);
                // Exact wording takes the shortest name. Free wording takes the longest name that is open.
                if(p!=null&&(p.Task!=null||found==null||found.Task==null))found=p;
                if(p!=null&&p.Task!=null)break;
            }
            return found;
        }
        var local=Local.Match(s);
        if(local.Success)return Make(local.Groups["app"].Value,local.Groups["do"].Value,open);
        if(!after)return null;
        var near=Regex.Match(s,@"^(.+) (here|यहाँ|यहां|અહીં)$",Opt);
        if(near.Success)return Make(near.Groups[2].Value,near.Groups[1].Value,open);
        int last=s.LastIndexOf(" in ",StringComparison.OrdinalIgnoreCase);
        return last<=0?null:Make(Regex.Replace(s.Substring(last+4),@"^the ","",Opt),s.Substring(0,last),open);
    }
    // Without "open", only exact wording counts. With it, each part may also be a goal for the local model.
    internal static AppTask Read(string text,Func<string,bool> open=null){
        if(String.IsNullOrWhiteSpace(text)||text.Length>500||text.Any(Char.IsControl))return null;
        string s=Regex.Replace(NaturalSpeech.WithoutCourtesy(text.Trim()),@"^(?:goal: |please )","",Opt).TrimEnd('.','!','?','।',' ');
        var copy=Copy.Match(s);
        if(copy.Success){
            string a=App(copy.Groups["a"].Value),b=App(copy.Groups["b"].Value),from=copy.Groups["from"].Value.Trim(),to=copy.Groups["to"].Value.Trim();
            if(a==null||b==null||from.Length>100||to.Length>100||Regex.IsMatch(from+" "+to,@"\b(?:files?|folders?)\b",Opt))return null;
            var task=new AppTask{CopyField=from};
            task.Parts.Add(new Part{App=a,Words=from});task.Parts.Add(new Part{App=b,Words=to});return task;
        }
        foreach(Match m in Between.Matches(s)){
            var first=One(s.Substring(0,m.Index),open,true);if(first==null)continue;
            var second=One(s.Substring(m.Index+m.Length),open,true);if(second==null)continue;
            var task=new AppTask();task.Parts.Add(first);task.Parts.Add(second);return task;
        }
        var only=One(s,open,false);if(only==null)return null;
        var single=new AppTask();single.Parts.Add(only);return single;
    }
    internal static Command Parse(string text){
        return Read(text)==null?null:new Command("Across",text,"Use named apps");
    }
    static string Letters(string s){return Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\p{M}\p{N}]","");}
    // Speech often splits or joins names, so spacing and punctuation are ignored when nothing matches exactly.
    internal static Target Find(List<Target> windows,string app,Target here){
        if(app==""){
            if(here==null||!windows.Any(x=>x.H==here.H&&x.Pid==here.Pid&&x.Birth==here.Birth&&x.Title==here.Title))throw new Exception("Choose the window you mean by “here” first.");
            return here;
        }
        try{return WindowAgent.Resolve(windows,app.ToLowerInvariant(),here);}
        catch(Exception e){
            string key=Letters(app);
            var hits=key.Length<4?new List<Target>():windows.Where(x=>Letters(x.Title)==key).ToList();
            if(hits.Count==0&&key.Length>=4)hits=windows.Where(x=>Letters(x.Title).Contains(key)).ToList();
            if(hits.Count==1)return hits[0];
            throw new Exception("“"+app+"”: "+e.Message);
        }
    }
}
internal sealed partial class Shell {
    static bool OpenNow(List<Target> windows,string app,Target here){
        try{return AppTask.Find(windows,app,here)!=null;}catch(Exception){return false;}
    }
    // Free wording that names open windows. Exact wording was already recognised by Command.Parse.
    Command NamedApps(string text,Command c){
        if(!Thinker.Available||!registered||labTarget!=null||c.Kind!="Goal"&&c.Kind!="Control"&&(c.Kind!="Help"||c.Missing!="intent"))return null;
        var windows=Desk.Windows();
        var task=AppTask.Read(text,app=>OpenNow(windows,app,target));
        return task==null||c.Kind=="Control"&&task.Parts.Count<2?null:new Command("Across",text,"Use named apps");
    }
    static string PartReview(AppTask.Part p){
        return p.Where.Name+"  /  "+p.Where.Title+"\n"+(p.Field!=null?"Insert one line into the empty field “"+p.Field.Name+"”:\n"+p.Task.Value:
            p.Steps.Count==0?"Already as you want it. Nothing to do.":PlanChecks.Review(p.Steps,p.Seen));
    }
    // Everything is worked out before the review, so the review lists exactly what can happen.
    async Task PreparePart(AppTask.Part p,int v,CancellationToken ct){
        if(p.Task!=null&&p.Task.Kind=="Field"){p.Field=DirectField.Select(p.Where,p.Seen,p.Task.FieldName);return;}
        if(p.Task!=null){
            // A single setting that is already right needs no step. The review says so, and the other window still goes ahead.
            var one=AdaptiveSteps.Split(p.Task.Value).Length==1?Request.Parse(p.Task.Value):null;
            var same=one==null?new List<Item>():p.Seen.Controls.Where(x=>x.Kind!="Text"&&String.Equals(x.Name,one.Label,StringComparison.OrdinalIgnoreCase)).ToList();
            bool right=same.Count==1&&(same[0].Kind=="CheckBox"&&(one.Verb=="turn on"&&same[0].State=="On"||one.Verb=="turn off"&&same[0].State=="Off")||one.Verb=="select"&&same[0].State=="Selected");
            p.Steps=right?new List<Step>():ControlAgent.Plan(p.Where,p.Task.Value,p.Seen.Controls);return;
        }
        Report(Thinker.Loaded?"Thinking about "+p.Name:"Loading the local model",ShortWords(p.Words,80));
        var none=new List<string>();var options=GoalAgent.Options(p.Words,p.Where,p.Seen,none);
        var planner=new GoalAgent.Planner(p.Words,ct);
        string pick=await Task.Run(()=>planner.Next(p.Seen,options,none),ct);
        if(v!=rev)throw new OperationCanceledException();
        p.Steps=new List<Step>();
        if(pick=="done")return;
        var first=options.FirstOrDefault(x=>GoalAgent.Name(x)==pick);
        if(first==null||first.Kind=="Scroll")throw new Exception("Say exactly what to change in "+p.Name+". Nothing sent.");
        var group=GoalAgent.Together(first,planner.Upcoming(),options,GoalAgent.Limit);
        if(planner.Upcoming().Count>=group.Count)throw new Exception("The part for "+p.Name+" needs more than one look. Ask for it on its own. Nothing sent.");
        if(first.Kind=="Field"){
            string words=await Task.Run(()=>GoalAgent.Draft(p.Words,first.FieldName,ct),ct);
            if(words==null)throw new Exception("Say the exact words to type into "+first.FieldName+". Nothing sent.");
            p.Task=new Command("Field",words,"Review draft"){FieldName=first.FieldName};
            p.Field=DirectField.Select(p.Where,p.Seen,first.FieldName);return;
        }
        foreach(var one in group){
            var step=ControlAgent.Plan(p.Where,one.Value,p.Seen.Controls);
            if(step.Count!=1||step[0].Control.Key!=one.Expected.Key)throw new Exception("The suggestion did not identify one control.");
            p.Steps.Add(step[0]);
        }
    }
    // Brings the next reviewed window forward. Any real input since the approval ends the task instead.
    async Task MoveTo(Target from,Target to,uint stamp,int v,CancellationToken ct){
        ct.ThrowIfCancellationRequested();if(v!=rev)throw new OperationCanceledException();
        Executor.Unchanged(stamp);Desk.Check(to);
        var front=Desk.GetForegroundWindow();
        if(front!=from.H&&front!=hwnd)throw new Exception("Focus changed. Nothing sent to "+to.Title+".");
        Desk.SetForegroundWindow(to.H);
        for(int i=0;i<20;i++){
            await Task.Delay(50,ct);Executor.Unchanged(stamp);
            if(Desk.GetForegroundWindow()==to.H){await Task.Delay(120,ct);Executor.Unchanged(stamp);Desk.Check(to);return;}
        }
        throw new Exception("Windows did not bring "+to.Title+" to the front. Nothing sent there.");
    }
    async Task RunNamedApps(string text,int v,CancellationToken ct){
        if(!registered||labTarget!=null)throw new Exception("Make sure global Stop is available, then try again.");
        if(visualTarget!=null)throw new Exception("Screen reading is allowed for one window only. Turn it off, then ask again.");
        uint stamp=Executor.Stamp();
        var windows=Desk.Windows();
        var plan=AppTask.Read(text)??AppTask.Read(text,app=>OpenNow(windows,app,target));
        if(plan==null)throw new Exception("Name each open window and what to do there.");
        foreach(var p in plan.Parts)p.Where=AppTask.Find(windows,p.App,target);
        if(plan.Parts.Count==2&&plan.Parts[0].Where.H==plan.Parts[1].Where.H)throw new Exception("Both parts name the same window. Say it as one task.");
        foreach(var p in plan.Parts){
            Report("Looking at "+p.Name,plan.Parts.Count==1?"Named window":"Window "+(plan.Parts.IndexOf(p)+1)+" of 2");
            p.Seen=await Observe(p.Where,v,ct);
        }
        Item source=null;string copied=null;
        if(plan.CopyField!=null){
            // The same rules as for typing decide which fields may be read: named, single and not sensitive.
            var from=plan.Parts[0];var to=plan.Parts[1];
            source=DirectField.Select(from.Where,from.Seen,from.Words);
            copied=await Task.Run(()=>Observation.FieldText(from.Where,source,ct),ct);
            to.Task=new Command("Field",copied,"Review draft"){FieldName=to.Words};
            to.Field=DirectField.Select(to.Where,to.Seen,to.Words);
        }else foreach(var p in plan.Parts)await PreparePart(p,v,ct);
        if(v!=rev)throw new OperationCanceledException();
        var work=plan.Parts.Where(p=>p.Field!=null||p.Steps!=null&&p.Steps.Count>0).ToList();
        if(work.Count==0){Report("Nothing to change",plan.Parts.Count==1?"The window already matches.":"Both windows already match.");return;}
        stamp=Settled(stamp).Value;
        string list=source!=null?"Copied from “"+source.Name+"” in "+plan.Parts[0].Where.Title+"\n\n"+PartReview(work[0]):
            String.Join("\n\n",plan.Parts.Select((p,i)=>(plan.Parts.Count==1?"":"Window "+(i+1)+":  ")+PartReview(p)));
        bool click=work.Any(p=>p.Steps!=null&&p.Steps.Any(s=>s.Verb=="click"));
        if(!Approve(list+(work.Any(p=>p.Field!=null)?"\n\nNo Enter key. The app may sync or react to typed text.":"")+
            (click?"\n\nCheck the final click yourself if its effect cannot be verified.":""),
            work.Count==1?"Review request":"Review both windows","Run once")||v!=rev)
            throw new OperationCanceledException("Review cancelled. Nothing sent.");
        // If any window closed or changed during the review, nothing is sent to either.
        foreach(var p in plan.Parts){
            string gone=null;try{Desk.Check(p.Where);}catch(Exception){gone=p.Name;}
            if(gone!=null)throw new Exception("“"+gone+"” closed or changed during the review. Nothing sent to any window.");
        }
        stamp=await ReturnToTarget(work[0].Where,ct);
        var age=Stopwatch.StartNew();var done=new List<string>();string result="";
        try{
            for(int i=0;i<work.Count;i++){
                var p=work[i];
                if(i>0){
                    await WaitForSpeech(ct);
                    if(result.Contains("unverified")){
                        // A button whose effect cannot be read back needs the user's eyes before the next app is used.
                        if(!Approve("Done in "+work[i-1].Where.Title+": "+result+"\n\nCheck it first. Then continue here?\n\n"+PartReview(p),"Check before the next window","Continue")||v!=rev){
                            if(v==rev)Report("Cancelled","Done: "+String.Join(" ",done)+" Nothing sent to "+p.Name+".");return;
                        }
                        stamp=await ReturnToTarget(p.Where,ct);age.Restart();
                    }else await MoveTo(work[i-1].Where,p.Where,stamp,v,ct);
                }
                if(p.Field!=null){
                    if(source!=null&&await Task.Run(()=>Observation.FieldText(plan.Parts[0].Where,source,ct),ct)!=copied)
                        throw new Exception("The text to copy changed after the review. Nothing sent.");
                    result=await InsertField(p.Task,p.Where,p.Field,p.Seen,v,stamp,age,ct);
                }else result=await PerformPlan(p.Where,p.Steps,p.Seen,v,ct,false,stamp,null,null,age);
                done.Add(p.Name+": "+result);
            }
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){throw new Exception(ex.Message+(done.Count==0?"":" Already done: "+String.Join(" ",done)));}
        Report(work.Count==2?"Done in both windows":"Done in "+work[0].Name,String.Join(" ",done));
    }
}
}

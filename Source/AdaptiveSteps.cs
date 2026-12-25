using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class AdaptiveSteps {
    static readonly Regex split=new Regex(@"\s+(?:and\s+)?then\s+|\s+and\s+(?=(?:press|click|select|turn on|turn off|enable|disable|check|uncheck)\s+)",RegexOptions.IgnoreCase);
    internal static string[] Split(string s){return split.Split(s);}
    // Only normalize lists of explicit control verbs. Literal text never enters this path.
    internal static string Ordered(string text){
        const RegexOptions opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        const string verb=@"(?:click|press|check|uncheck|turn on|turn off|enable|disable|select|choose|switch on|switch off)";
        if(!Regex.IsMatch(text,@"^(?:first,? )?"+verb+" ",opt))return text;
        var parts=Regex.Split(text,@",? (?:and then|then|after that|and finally|finally),? ",opt);
        if(parts.Length<2||parts.Length>6)return text;
        parts[0]=Regex.Replace(parts[0],@"^first,? ","",opt);
        for(int i=0;i<parts.Length;i++){
            string part=Regex.Replace(parts[i],@"^please ","",opt);
            if(!Regex.IsMatch(part,"^"+verb+@" .+",opt)||Regex.IsMatch(part,@"\b(?:or|not|never|don't|instead|unless|if|except)\b",opt))return text;
            parts[i]=part;
        }
        return String.Join(" then ",parts);
    }
    internal static async Task<Observation> WaitForControl(string name,Observation initial,
        Func<int,CancellationToken,Task<Observation>> observe,CancellationToken ct){
        bool existed=initial.Controls.Any(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
        var previous=initial;
        foreach(int delay in new[]{0,180,420}){
            ct.ThrowIfCancellationRequested();
            var frame=await observe(delay,ct);
            ct.ThrowIfCancellationRequested();
            if(frame==null||frame==previous||frame==initial||frame.Visual!=initial.Visual)
                throw new Exception("A fresh observation with unchanged permissions is required.");
            var hits=frame.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToList();
            if(hits.Count>1)throw new Exception("The next control is ambiguous.");
            if(hits.Count==1)return frame;
            if(existed)throw new Exception("The original control disappeared.");
            previous=frame;
        }
        throw new Exception("The next control did not appear. No step was repeated.");
    }
    internal static bool PracticeWords(string words){
        var parts=Split(words);
        if(parts.Length==0||parts.Length>6)return false;
        return parts.All(x=>Regex.IsMatch(x,@"^(?:(?:click|press) (?:increase|decrease)|turn (?:on|off) (?:focus mode|quiet hours)|select (?:grid view|list view))$",RegexOptions.IgnoreCase));
    }
    // An incomplete initial plan is only eligible if a later control is absent.
    // Never weaken the handling of a visible-but-blocked or duplicate item.
    internal static bool CanReveal(Target t,string[] parts,List<Item> rows){
        if(parts.Length<2||parts.Length>6)return false;
        bool missing=false;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<parts.Length;i++){
            var request=Request.Parse(parts[i]);
            if(request.Verb=="show"||request.Label.Length==0||!names.Add(request.Label)||
                request.Verb=="click"&&i!=parts.Length-1||Regex.IsMatch(request.Label,@"\b(and|then|or|not|never|don't)\b",RegexOptions.IgnoreCase))return false;
            var hits=rows.Where(r=>String.Equals(r.Name,request.Label,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(hits.Length>1)return false;
            if(hits.Length==0){
                if(i==0)return false;
                var expected=new Item{Name=request.Label,Kind=request.Verb=="select"?"TabItem":request.Verb=="click"?"Button":"CheckBox",
                    State=request.Verb=="select"?"Available":request.Verb=="turn on"?"Off":"On"};
                if(Desk.Block(t,expected,request.Verb)!="")return false;
                missing=true;
            }else if(Desk.Block(t,hits[0],request.Verb)!="")return false;
        }
        return missing;
    }
}
internal sealed partial class Shell {
    async Task RevealAndRun(Target t,string[] parts,Observation initial,int v,CancellationToken ct,uint stamp){
        int completed=0;
        var age=Stopwatch.StartNew();
        try{
            for(int i=0;i<parts.Length;i++){
                ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
                if(v!=rev||!Same(target,t)||age.Elapsed.TotalSeconds>=75)throw new Exception("Plan or window selection expired.");
                var current=initial;
                if(i>0){
                    string name=Request.Parse(parts[i]).Label;
                    current=await AdaptiveSteps.WaitForControl(name,initial,async (delay,token)=>{
                        CheckPlan(t,v,stamp,initial.Visual,age,token);
                        if(delay!=0)await Task.Delay(delay,token);
                        CheckPlan(t,v,stamp,initial.Visual,age,token);
                        var frame=await Observe(t,v,token);
                        CheckPlan(t,v,stamp,initial.Visual,age,token);
                        return frame;
                    },ct);
                }
                var resolved=Flow.Plan(t,parts[i],current.Controls);
                if(resolved.Count!=1)throw new Exception("Expected one visible control.");
                if(i>0){
                    var original=initial.Controls.FirstOrDefault(x=>String.Equals(x.Name,resolved[0].Control.Name,StringComparison.OrdinalIgnoreCase));
                    if(original!=null)Desk.Fresh(current.Controls,original);
                }
                string title="Step "+(i+1)+" of "+parts.Length+" · "+String.Join(" → ",parts)+
                    "\nThis workflow can reveal new controls. Each step needs review. Completed steps will remain in effect.";
                var result=await PerformPlan(t,resolved,current,v,ct,false,stamp,title);
                stamp=acceptedInput;
                completed++;
                if(i==parts.Length-1){Report("Workflow",completed+" step(s) · "+result);return;}
                if(!result.StartsWith("1 step(s) · Verified",StringComparison.Ordinal))throw new Exception("Previous change could not be verified.");
            }
        }catch(Exception e){
            if(v==rev&&!ct.IsCancellationRequested)Report("Workflow stopped",completed+" completed. "+e.Message+" Check the target before retrying.");
        }
    }
}
}

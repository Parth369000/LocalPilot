using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
namespace LocalPilot {
internal sealed partial class Shell {
    Target shownWindow;
    Item shownControl;
    int shownRevision;
    readonly Stopwatch shownAge=new Stopwatch();
    internal static Command ParseContext(string s){
        string line=Phrases.Translate(s,new List<Item>()).Trim().TrimEnd('.','!','?','।');
        line=Regex.Replace(line,@"^(?:please |can you |could you )","",RegexOptions.IgnoreCase);
        var match=Regex.Match(line,@"^(?:where is|where's|show me where(?: is)?|show me|show|highlight) (?:the )?(.+)$",RegexOptions.IgnoreCase);
        if(match.Success){
            var label=Regex.Replace(match.Groups[1].Value,@" is$","",RegexOptions.IgnoreCase).Trim();
            if(label=="डार्क मोड"||label=="ડાર્ક મોડ")label="Dark mode";
            return new Command("Guide",label,"Show control");
        }
        line=Regex.Replace(line,@"\b(?:इसे|इसको|उसको|उसे|इस|उस|તેને|તે|એને|આને|એ|આ)$","it");
        match=Regex.Match(line,@"^(?:(turn|switch) it (on|off)|(click|press|select|choose|turn on|turn off|enable|disable) (?:on )?it)$",RegexOptions.IgnoreCase);
        if(!match.Success)return null;
        string verb=match.Groups[3].Success?match.Groups[3].Value.ToLowerInvariant():"turn "+match.Groups[2].Value.ToLowerInvariant();
        return new Command("Follow",Request.Parse(verb+" item").Verb,"Use control");
    }
    internal void ClearContext(){
        shownWindow=null;shownControl=null;shownAge.Reset();
    }
    internal static Command FollowControl(string line,Target t,Item current){
        return new Command("Control",line,"Use window"){Bound=t,Expected=current};
    }
    internal async Task GuideSpeech(Command c,Target t,int v,CancellationToken ct){
        if(v!=rev)return;
        var prior=shownWindow;var item=shownControl;var age=shownAge.Elapsed;bool sameSession=shownRevision==v;
        ClearContext();
        if(t==null||(Desk.GetForegroundWindow()!=t.H&&Desk.GetForegroundWindow()!=hwnd))throw new Exception("Keep the intended window in front and ask again.");
        bool follow=c.Kind=="Follow";
        if(follow&&(!sameSession||item==null||!Same(prior,t)||age.TotalSeconds>=40))
            throw new Exception("Ask where the control is again in this window.");
        uint stamp=Executor.Stamp();var timer=Stopwatch.StartNew();
        var snapshot=await Observe(t,v,ct);
        var rows=snapshot.Controls;
        if(v!=rev)return;
        ct.ThrowIfCancellationRequested();Desk.Check(t);Executor.Unchanged(stamp);
        if(Desk.GetForegroundWindow()!=t.H&&Desk.GetForegroundWindow()!=hwnd)throw new Exception("Focus changed. Ask again.");
        string name=follow?item.Name:c.Value;
        if(c.Expected!=null){
            // A reviewed suggestion stays bound to the control that was offered.
            var offered=Desk.Fresh(rows,c.Expected);
            if(!Same(t,c.Bound)||offered.Name!=c.Expected.Name||offered.Kind!=c.Expected.Kind)
                throw new Exception("The suggested control has changed. Ask again.");
        }else if(!follow&&labTarget==null){
            var near=Dialogue.NearGuide(name,t,snapshot);
            if(near!=null){
                Clarify("show "+name,new Command("Help","","Choose a control",false){Missing="intent"},
                    mic==null?IntPtr.Zero:spokenWindow,stamp,snapshot,null,near);
                return;
            }
        }
        var matches=rows.Where(x=>x.Kind!="Text"&&x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).ToList();
        var located=Grounding.Locate(name,rows,snapshot.Visual?snapshot.Text:null);
        if(follow){
            if(matches.Count!=1||located.Kind=="Text")throw new Exception("Say the complete control name.");
            var current=Desk.Fresh(matches,item);
            string line=c.Value+" "+current.Name;
            if((age+timer.Elapsed).TotalSeconds>=40||Regex.IsMatch(current.Name,@"\b(?:then|and)\b",RegexOptions.IgnoreCase)||Request.Parse(line).Label!=current.Name)
                throw new Exception("Say the complete command again.");
            await RunControl(FollowControl(line,t,current),t,v,ct);
            return;
        }
        bool exact=located.Kind!="Text"&&located.Name.Equals(name,StringComparison.OrdinalIgnoreCase);
        if(Desk.GetForegroundWindow()!=t.H){
            await Mark(t,located,v,!exact);
            if(v!=rev||Desk.GetForegroundWindow()!=t.H||ct.IsCancellationRequested)return;
        }else{
            if(ring!=null)ring.Close();
            ring=new Ring(located.Area);ring.Show();
        }
        if(exact){
            shownWindow=t;shownControl=located;shownRevision=v;shownAge.Restart();
        }
        Report("Highlighted",located.Name+" in "+t.Name+(loop&&exact?" · Follow up within 40 seconds.":!exact?" · Guidance only.":""));
    }
}
}

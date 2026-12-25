using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LocalPilot {
// These answers describe one snapshot. They never return a Command or bind
// a target for a later "click it" request.
internal static class ScreenAnswers {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string Kinds=@"(?<kind>buttons|check ?boxes|tabs|fields|radio buttons|links|controls)";
    static readonly Regex Inventory=new Regex(@"^(?:(?<count>how many)|what|which|list|show me) (?:the )?(?:visible )?"+Kinds+
        @"(?: (?:are there|are visible|are available|can i use|do you see))?(?: (?:here|in this window|on (?:the |my )?screen))?$",Opt);
    static readonly Regex State=new Regex(@"^(?:which|what|how many)(?: "+Kinds+@"| options| settings)? (?:is |are )?(?<state>selected|checked|unchecked|on|off)(?: here| in this window)?$",Opt);
    static readonly Regex Named=new Regex(@"^is (?:the )?(?<name>.+?) (?:currently )?(?:on or off|checked|unchecked|on|off|selected)$",Opt);
    static readonly Regex Spatial=new Regex(@"^(?:what is|what's|which (?:button|field|tab|checkbox) is) (?:the )?(?<relation>(?:(?:button|field|tab|checkbox|text) )?(?:above|below|(?:to the )?(?:left|right) of) .+)$",Opt);
    internal static bool Handles(string text){
        string s=Dialogue.Clean(text);
        return Inventory.IsMatch(s)||State.IsMatch(s)||Named.IsMatch(s)||Spatial.IsMatch(s);
    }
    static string Kind(Match m){
        switch(m.Groups["kind"].Value.ToLowerInvariant().Replace(" ","")){
            case "buttons":return "Button";
            case "checkboxes":return "CheckBox";
            case "fields":return "Edit";
            case "tabs":return "TabItem";
            case "radiobuttons":return "RadioButton";
            case "links":return "Hyperlink";
            default:return "";
        }
    }
    static string List(IEnumerable<Item> rows,bool count){
        var items=rows.ToList();
        if(count)return items.Count+" in this scan.";
        if(items.Count==0)return "No matching controls confirmed in this scan.";
        return String.Join(", ",items.Take(10).Select(x=>x.Name))+
            (items.Count>10?" and "+(items.Count-10)+" more.":".");
    }
    internal static string Answer(string text,Observation f){
        string q=Dialogue.Clean(text);
        var visual=f.Visual?f.Text:null;
        var spatial=Spatial.Match(q);
        if(spatial.Success){
            string relation=spatial.Groups["relation"].Value;
            if(q.StartsWith("which ",StringComparison.OrdinalIgnoreCase))relation=q.Split(' ')[1]+" "+relation;
            try{
                var row=Grounding.Locate(relation,f.Controls,visual);
                return row.Name+" ("+(row.Kind=="Text"?"visible text only":row.Kind)+").";
            }catch(InvalidOperationException ex){return ex.Message;}
        }
        var named=Named.Match(q);
        if(named.Success){
            string name=named.Groups["name"].Value;
            var matches=f.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToList();
            if(matches.Count!=1)return "I could not identify a unique control with that name in this scan.";
            var row=matches[0];
            if(Grounding.Check(row,visual)=="conflict")return "The visible and accessible labels disagree. Check this control manually.";
            return row.Name+" — "+(String.IsNullOrEmpty(row.State)?"state unavailable":row.State)+".";
        }
        var state=State.Match(q);
        var inventory=Inventory.Match(q);
        bool summary=Regex.IsMatch(q,@"^(?:describe (?:the |this |my )?(?:window|screen)(?: briefly)?|what (?:is visible|can you see|do you see)(?: here| on (?:my |the )?screen)?)$",Opt);
        if(!state.Success&&!inventory.Success&&!summary)return null;
        string kind=Kind(state.Success?state:inventory);
        var rows=f.Controls.Where(x=>kind==""||x.Kind==kind).OrderBy(x=>x.Area.Top).ThenBy(x=>x.Area.Left).ToList();
        var clear=rows.Where(x=>Grounding.Check(x,visual)!="conflict").ToList();
        string caveat=rows.Count==clear.Count?"":" Conflicting visual labels were excluded.";
        bool count=q.StartsWith("how many ",StringComparison.OrdinalIgnoreCase);
        if(state.Success){
            string wanted=state.Groups["state"].Value.ToLowerInvariant();
            var hits=clear.Where(x=>wanted=="selected"?x.State=="Selected":
                wanted=="checked"?x.State=="On":wanted=="on"?x.State=="On"||x.State=="Selected":x.State=="Off");
            return "Confirmed "+wanted+" in this scan — "+List(hits,count)+caveat;
        }
        if(inventory.Success)return List(clear,count)+caveat;
        var sections=clear.GroupBy(x=>x.Kind).Select(g=>g.Key+" ("+g.Count()+") — "+List(g,false)).ToList();
        var active=clear.Where(x=>x.State=="On"||x.State=="Selected").ToList();
        if(active.Count>0)sections.Insert(0,"On or selected — "+List(active,false));
        if(f.Visual){
            var lines=Grounding.Describe(f.Controls,visual).Where(x=>x.Kind=="Text").Take(6).ToList();
            if(lines.Any())sections.Add("Visible text sample — "+String.Join(" · ",lines.Select(x=>x.Name)));
        }
        return (sections.Count==0?"No clear controls or text found.":String.Join("\n",sections))+caveat;
    }
}
}

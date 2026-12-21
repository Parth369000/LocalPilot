using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Threading;
namespace LocalPilot {
internal sealed class Step {
    public string Verb; public Item Control;
    public string Title {get{return Verb+"  ·  "+Control.Name;}}
}
internal static class Flow {
    public static List<Step> Plan(Target t,string text,List<Item> items){
        var clean=Regex.Replace(text.Trim(),@"^(?:could you |would you |can you |i want to |i need to )","",RegexOptions.IgnoreCase);
        clean=Regex.Replace(clean,@"\s+and\s+(?=(?:press|click|select|turn on|turn off|switch to|enable|disable|check|uncheck)\s+)"," then ",RegexOptions.IgnoreCase);
        var parts=Regex.Split(clean,@"\s+(?:and\s+)?then\s+|[\r\n]+",RegexOptions.IgnoreCase);
        if(parts.Length>6)throw new Exception("Split this workflow into six or fewer steps.");
        var expanded=new List<string>();
        foreach(string part in parts){
            var r=Request.Parse(part);
            var pair=Regex.Split(r.Label,@"\s+and\s+",RegexOptions.IgnoreCase);
            if(pair.Length>1&&(r.Verb=="turn on"||r.Verb=="turn off")&&!items.Any(x=>x.Name.Equals(r.Label,StringComparison.OrdinalIgnoreCase))
               &&pair.All(label=>items.Count(x=>x.Kind=="CheckBox"&&x.Name.Equals(label,StringComparison.OrdinalIgnoreCase))==1))
                expanded.AddRange(pair.Select(label=>r.Verb+" "+label));
            else expanded.Add(part);
        }
        if(expanded.Count>6)throw new Exception("Split this workflow into six or fewer steps.");
        var steps=new List<Step>();
        foreach(var s in expanded){
            var r=Request.Parse(s);if(r.Verb=="show")throw new Exception("Use click, select, turn on or turn off. Use Find to show a control.");
            var hits=items.Where(x=>x.Name.Equals(r.Label,StringComparison.OrdinalIgnoreCase)&&x.Kind!="Text").ToArray();
            // Synonyms, model suggestions and OCR matches may guide, never authorize a change.
            if(hits.Length!=1)throw new Exception("Choose one exact control name for “"+r.Label+"”.");
            Item a=hits[0];string block=Desk.Block(t,a,r.Verb);
            if(block!="")throw new Exception(a.Name+" · "+block);
            if(steps.Any(p=>p.Control.Key==a.Key))throw new Exception("Each control can appear only once.");
            if(steps.Any(p=>p.Verb=="click"))throw new Exception("A button must be last. Its effect needs a human check.");
            steps.Add(new Step{Control=a,Verb=r.Verb});
        }
        return steps;
    }
    public static string Write(Target t,Item field,string text,CancellationToken ct,uint? stamp=null){
        if(field.Kind!="Edit"||string.IsNullOrWhiteSpace(text)||text.Length>500||text.Any(Char.IsControl))
            throw new Exception("Choose an empty edit field and enter a single line of up to 500 characters.");
        var a=Desk.Fresh(Desk.Scan(t,ct),field);
        if(Desk.Block(t,a,"write")!="")throw new Exception("This field is restricted.");
        object obj;
        if(a.Element.Current.IsPassword||!a.Element.TryGetCurrentPattern(ValuePattern.Pattern,out obj))throw new Exception("Only plain editable fields are supported.");
        var v=(ValuePattern)obj;
        if(v.Current.IsReadOnly||!string.IsNullOrEmpty(v.Current.Value))throw new Exception("This field is read-only or already contains text. Nothing replaced.");
        Desk.Check(t);if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus.");
        Executor.Unchanged(stamp);ct.ThrowIfCancellationRequested();v.SetValue(text);Thread.Sleep(100);
        if(v.Current.Value!=text)throw new Exception("Text unverified. Check the field manually.");
        return "Text verified in "+field.Name+". No Enter key sent.";
    }
}
}


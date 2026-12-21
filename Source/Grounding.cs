using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

namespace LocalPilot {
// One caller-supplied, co-timed pair of scans in desktop pixel coordinates.
// This layer never captures a window, retains a frame, or invokes a control.
internal static class Grounding {
    static string Label(string name){
        return Regex.Replace((name??"").Trim(),@"\s+"," ");
    }
    static bool Equal(string a,string b){
        return String.Equals(Label(a),Label(b),StringComparison.OrdinalIgnoreCase);
    }
    static bool Valid(Item row){
        return row!=null&&!String.IsNullOrWhiteSpace(row.Name)&&row.Area.Width>0&&row.Area.Height>0;
    }
    static bool Visual(Item row){return Valid(row)&&row.Kind=="Text";}
    static bool Control(Item row){return Valid(row)&&!String.IsNullOrEmpty(row.Kind)&&row.Kind!="Text";}

    // OCR lines are often smaller than the control. Measure coverage of the
    // line itself. A nearby caption, a parent panel, or a line running across
    // two buttons is insufficient evidence of the control's identity.
    static bool Covers(Item control,Item line){
        Rectangle a=control.Area,b=line.Area;
        if(a.Height>8.0*b.Height||a.Width>32.0*b.Width)return false;
        Rectangle overlap=Rectangle.Intersect(a,b);
        return overlap.Width>=.90*b.Width&&overlap.Height>=.80*b.Height;
    }
    internal static string Check(Item control,List<Item> text){
        if(!Control(control)||text==null)return "unknown";
        // Edit and combo box text can be a value unrelated to the label.
        if(control.Kind=="Edit"||control.Kind=="ComboBox")return "unknown";
        int matches=0,different=0;
        foreach(var line in text){
            if(!Visual(line)||!Covers(control,line))continue;
            if(Equal(control.Name,line.Name))matches++;
            else different++;
        }
        if(different>0)return "conflict";
        return matches==1?"confirmed":"unknown";
    }

    // Preserve duplicates. Collapse a UIA/OCR pair only when they corroborate
    // each other one-to-one. No geometric tie-breaker can authorize a click.
    static List<Item> Merge(List<Item> controls,List<Item> text){
        var rows=(controls??new List<Item>()).Where(Control).ToList();
        var lines=(text??new List<Item>()).Where(Visual).ToList();
        var paired=new HashSet<Item>();
        foreach(var line in lines){
            var hits=rows.Where(x=>Covers(x,line)&&Equal(x.Name,line.Name)).Take(2).ToArray();
            if(hits.Length==1&&Check(hits[0],lines)=="confirmed")paired.Add(line);
        }
        rows.AddRange(lines.Where(x=>!paired.Contains(x)));
        return rows;
    }
    internal static List<Item> Describe(List<Item> controls,List<Item> text){
        // Detached data only. No native element handles or actionable keys
        // enter the language-model context. Keep OCR supplied words in Name.
        var result=new List<Item>();
        foreach(var row in Merge(controls,text).OrderBy(x=>x.Area.Top).ThenBy(x=>x.Area.Left)){
            string state;
            if(row.Kind=="Text")state="visual only";
            else{
                state=String.IsNullOrWhiteSpace(row.State)?"":row.State+", ";
                state+=text==null?"UIA only":"OCR "+Check(row,text);
            }
            result.Add(new Item{Name=row.Name,Kind=row.Kind,State=state,Area=row.Area});
        }
        return result;
    }
    static Item Unique(IEnumerable<Item> rows){
        var hits=rows.Take(2).ToArray();
        if(hits.Length==0)throw new InvalidOperationException("No clear match. Try an exact visible label in the selected window.");
        if(hits.Length>1)throw new InvalidOperationException("Several locations match. Name a unique control or a more specific label.");
        return hits[0];
    }
    static bool Requested(Item row,string name){
        switch(name.ToLowerInvariant()){
            case "":return true;
            case "button":return row.Kind=="Button";
            case "check box":case "checkbox":return row.Kind=="CheckBox";
            case "tab":return row.Kind=="TabItem";
            case "field":case "edit field":return row.Kind=="Edit";
            case "text":return row.Kind=="Text";
            default:return Equal(row.Name,name);
        }
    }
    static bool Aligned(Rectangle a,Rectangle b,string side){
        // Require alignment on one axis and separation on the other. Keep the
        // search local to the anchor and refuse ties, even when one is closer.
        if(side=="below"||side=="above"){
            int offset=side=="below"?b.Top-a.Bottom:a.Top-b.Bottom;
            int width=Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left);
            return offset>=0&&offset<=Math.Max(64,Math.Min(180,5*a.Height))&&
                   width>=.5*Math.Min(a.Width,b.Width);
        }
        int distance=side=="right of"?b.Left-a.Right:a.Left-b.Right;
        int height=Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top);
        return distance>=0&&distance<=Math.Max(96,Math.Min(240,7*a.Height))&&
               height>=.5*Math.Min(a.Height,b.Height);
    }
    // Guidance only. Even an accessible row returned by a relative query is
    // a highlight suggestion. A later command must resolve its own target.
    internal static Item Locate(string query,List<Item> controls,List<Item> text){
        string name=Label(query);
        if(name.Length==0||name.Length>500)throw new InvalidOperationException("Say the visible label to highlight.");
        var rows=Merge(controls,text);
        var exact=rows.Where(x=>Equal(x.Name,name)).ToList();
        Item found;
        if(exact.Count>0)found=Unique(exact);
        else{
            var match=Regex.Match(name,@"^(?:(?:the )?(.+?) )??(above|below|(?:to the )?(?:left|right) of) (?:the )?(.+)$",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(!match.Success)throw new InvalidOperationException("No exact match. Try the full label or say “button below” followed by a visible label.");
            string target=match.Groups[1].Value;
            string side=match.Groups[2].Value.ToLowerInvariant().Replace("to the ","");
            Item anchor=Unique(rows.Where(x=>Equal(x.Name,match.Groups[3].Value)));
            if(Control(anchor)&&Check(anchor,text)=="conflict")throw new InvalidOperationException("The anchor label conflicts with the visible text. Read the window again.");
            found=Unique(rows.Where(x=>x!=anchor&&Requested(x,target)&&Aligned(anchor.Area,x.Area,side)));
        }
        if(Control(found)&&Check(found,text)=="conflict")
            throw new InvalidOperationException("The visible text conflicts with the control label. Check the window and try again.");
        return found;
    }
}
}

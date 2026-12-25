using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class DirectField {
    // Keep the literal payload separate. The area and role are discovered from UIA at review.
    internal static Command Parse(string text){
        // "into" names the field more clearly than "in", which is often part of the words to type.
        var m=Regex.Match(text,@"^(?:type|enter|write) (.+) into (?:the )?(.+?) (?:field|text box)\s*[.!?]?$",RegexOptions.IgnoreCase);
        if(!m.Success)m=Regex.Match(text,@"^(?:type|enter|write) (.+?) (?:into|in) (?:the )?(.+?) (?:field|text box)\s*[.!?]?$",RegexOptions.IgnoreCase);
        if(!m.Success)m=Regex.Match(text,@"^(?:fill|fill in) (?:the )?(.+?) (?:field|text box) with (.+)$",RegexOptions.IgnoreCase);
        if(!m.Success)return null;
        bool reverse=text.StartsWith("fill",StringComparison.OrdinalIgnoreCase);
        string field=m.Groups[reverse?1:2].Value.Trim(),words=m.Groups[reverse?2:1].Value.Trim();
        if(field.Length>100||words.Length==0||Regex.IsMatch(field,@"\b(?:and|then|submit|send|run|press)\b",RegexOptions.IgnoreCase))
            return new Command("Help","Choose one empty, named field in Dictate.","Check field",false);
        return new Command("Field",words,"Review draft"){FieldName=field};
    }
    internal static Item Select(Target t,Observation frame,string name){
        var hits=frame.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(hits.Length!=1||hits[0].Kind!="Edit"||Desk.Block(t,hits[0],"write")!="")
            throw new Exception("Choose a unique, empty, non-sensitive Edit field. No typing requested.");
        return hits[0];
    }
}
internal sealed partial class Shell {
    async Task WriteField(Command c,Target t,int v,CancellationToken ct){
        if(!registered||labTarget!=null||!Same(t,target))throw new Exception("Select a window and make sure Stop is available.");
        uint stamp=Executor.Stamp();
        var initial=await Observe(t,v,ct);
        ct.ThrowIfCancellationRequested();stamp=Settled(stamp).Value;
        var field=DirectField.Select(t,initial,c.FieldName);
        if(!Approve(t.Name+"  /  "+t.Title+"\n\nInsert one line into the empty field “"+field.Name+"”?\n\n"+c.Value+
            "\n\nNo Enter key. The target app may sync or react to typed text.","Review field","Insert once")||v!=rev){
            if(v==rev)Report("Cancelled","Nothing typed.");return;
        }
        stamp=await ReturnToTarget(t,ct);
        var age=Stopwatch.StartNew();
        string status=await InsertField(c,t,field,initial,v,stamp,age,ct);
        CheckPlan(t,v,stamp,initial.Visual,age,ct);
        Report("Draft",status);
    }
    // Only for a field and words that were just approved. Looks again before it types.
    async Task<string> InsertField(Command c,Target t,Item field,Observation initial,int v,uint stamp,Stopwatch age,CancellationToken ct){
        await WaitForSpeech(ct);
        CheckPlan(t,v,stamp,initial.Visual,age,ct);
        var before=await Observe(t,v,ct);
        var liveField=DirectField.Select(t,before,c.FieldName);
        if(liveField!=Desk.Fresh(before.Controls,field))throw new Exception("The reviewed field changed.");
        CheckPlan(t,v,stamp,initial.Visual,age,ct);
        long left=TimeSpan.FromSeconds(5).Ticks;
        if(initial.Visual)left=Math.Min(left,TimeSpan.FromSeconds(60).Ticks-screenAge.Elapsed.Ticks);
        long deadline=DateTime.UtcNow.Ticks+left;
        var log=running;string did="type into "+field.Name;
        if(log!=null)log.Sent=did;
        string status=await Task.Run(()=>Executor.Dispatch(t,liveField,"write",c.Value,stamp,ct,deadline),ct);
        if(log!=null){log.Done.Add(did);log.Sent=null;}
        return status;
    }
}
}

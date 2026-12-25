using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace LocalPilot {
// WhatsApp messages. The user asked for these to be sent without an approval when the request itself names the app,
// the person and the words. A three second notice comes first. Every other Send button in every app stays blocked.
internal sealed partial class Shell {
    ChatTask openQuestion;string[] openNames;readonly Stopwatch questionAge=new Stopwatch();
    // Names the user confirmed with "yes", so the same mishearing is not asked twice. Kept in memory until LocalPilot quits, never saved.
    readonly Dictionary<string,string> confirmed=new Dictionary<string,string>();
    Func<Target> chatWindow=WhatsAppWindow;
    Action openChatApp=()=>{
        var c=InstalledApps.Open("WhatsApp");
        if(c==null||c.Kind!="App")throw new Exception("WhatsApp is not in the Start menu on this PC.");
        InstalledApps.Launch(c.Value);
    };
    internal int NoticeMs=3000;
    // Only the installed Store app, by its signed package folder. A window that merely says WhatsApp does not count.
    static Target WhatsAppWindow(){
        foreach(var t in Desk.Windows(true).Where(x=>x.Name.StartsWith("WhatsApp",StringComparison.OrdinalIgnoreCase))){
            try{using(var p=Process.GetProcessById(t.Pid))if(TrustedChat(p.MainModule.FileName))return t;}catch(Exception){}
        }
        return null;
    }
    internal static bool TrustedChat(string exe){
        string root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+@"\";
        return Regex.IsMatch(exe??"","^"+Regex.Escape(root)+@"5319275A\.(?:WhatsAppDesktop|51895FA4EA97F)_[0-9.]+_(?:x64|x86|arm64|neutral)__cv1g1gvanyjgm\\WhatsApp(?:\.Root)?\.exe$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    // The next line may be the answer to "who is it for?" or "what should it say?".
    ChatTask Answered(string text){
        var q=openQuestion;var names=openNames;openQuestion=null;openNames=null;
        if(q==null||questionAge.Elapsed.TotalSeconds>90)return null;
        if(names!=null){
            string one=ChatTask.Pick(text,names);
            return one==null?null:new ChatTask{Who=one,Words=q.Words,OpenOnly=q.OpenOnly,Picked=true,Heard=names.Length==1?q.Who:null};
        }
        var c=Command.Parse(text);
        if(c.Explicit&&c.Kind!="Ask"&&c.Kind!="Chat")return null; // a different task
        return q.Fill(text);
    }
    async Task RunChat(ChatTask task,int v,CancellationToken ct){
        if(!registered||labTarget!=null)throw new Exception("Make sure the Stop key is available, then try again.");
        if(task==null)throw new Exception("Say who it is for and what it should say.");
        if(task.Who==null||task.Words==null&&!task.OpenOnly){
            openQuestion=task;openNames=null;questionAge.Restart();Report("Need a detail",task.Question());return;
        }
        if(task.Words!=null&&task.Words.Length>500)throw new Exception("Keep the message under 500 characters.");
        string known;
        if(!task.Picked&&confirmed.TryGetValue(ChatTask.Letters(task.Who),out known))task=new ChatTask{Who=known,Words=task.Words,OpenOnly=task.OpenOnly,Ask=task.Ask,Picked=true,Heard=task.Who};
        string brief="“"+ShortWords(task.Words??"",90)+"”";
        if(task.Ask&&!task.OpenOnly){
            if(!Approve("Send this in WhatsApp?\n\nTo:  "+task.Who+"\nMessage:  "+task.Words,"Check the message","Send")||v!=rev){if(v==rev)Report("Cancelled","Nothing sent.");return;}
        }
        var t=await ChatReady(v,ct);
        Report(task.OpenOnly?"Looking for "+task.Who:"Writing to "+task.Who,task.OpenOnly?"In WhatsApp":brief+" · Esc twice stops");
        var found=await Task.Run(()=>ChatPage.Run(t,"prepare",task.Who,task.OpenOnly?null:task.Words,task.Picked,ct),ct);
        if(v!=rev)return;
        if(found.Person==null){Offer(task,found.Names??new string[0]);return;}
        if(task.OpenOnly){Report("Opened "+found.Person,"The chat is open in WhatsApp. Nothing was typed.");return;}
        // Stopping the notice may mean it was the wrong person, so that name is asked about again.
        if(task.Heard!=null)confirmed.Remove(ChatTask.Letters(task.Heard));
        if(!await Notice(t,found.Person,brief,v,ct))return;
        var log=running;if(log!=null)log.Sent="send to "+found.Person;
        // From here the message may already be on its way, so a stop is reported as unknown, never as "not sent".
        await Task.Run(()=>ChatPage.Run(t,"send",found.Person,task.Words,true,ct),ct);
        if(log!=null){log.Done.Add("send to "+found.Person);log.Sent=null;}
        if(task.Heard!=null)confirmed[ChatTask.Letters(task.Heard)]=found.Person;
        if(v==rev)Report("Sent to "+found.Person,brief);
    }
    async Task<Target> ChatReady(int v,CancellationToken ct){
        var t=chatWindow();
        if(t==null||Desk.GetForegroundWindow()!=t.H){
            Report(t==null?"Opening WhatsApp":"Going to WhatsApp","Esc twice stops");openChatApp();
        }
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<25){
            await Task.Delay(120,ct);if(v!=rev)throw new OperationCanceledException();
            t=chatWindow();if(t!=null&&Desk.GetForegroundWindow()==t.H){await Task.Delay(150,ct);return t;}
        }
        throw new Exception(t==null?"WhatsApp did not open. Nothing was sent.":"WhatsApp did not come to the front. Nothing was sent.");
    }
    // A short, visible chance to stop. Esc once, any click, any key, or another window in front means no.
    async Task<bool> Notice(Target t,string person,string brief,int v,CancellationToken ct){
        var hands=new Hands();var clock=Stopwatch.StartNew();int shown=-1;string why=null;
        while(why==null&&clock.ElapsedMilliseconds<NoticeMs){
            int left=(int)Math.Ceiling((NoticeMs-clock.ElapsedMilliseconds)/1000.0);
            if(left!=shown){shown=left;Report("Sending to "+person+" in "+left,brief+" · Esc stops it");}
            await Task.Delay(30,ct);if(v!=rev)return false;
            if(Hands.Escape())why="You pressed Esc.";
            else if(Desk.GetForegroundWindow()!=t.H)why="Another window came to the front.";
            else if(hands.Taken())why="You used the mouse or keyboard.";
        }
        if(why==null&&await WaitForSpeech(ct)&&v!=rev)return false;
        if(why==null)return true;
        Report("Not sent",why+" "+brief+" is still in the message box for "+person+".");return false;
    }
    // No exact match: the user picks, nothing is guessed.
    void Offer(ChatTask task,string[] names){
        if(names.Length==0){Report("I cannot find "+task.Who,"No WhatsApp chat has that name. Say the name as it is saved. Nothing was sent.");return;}
        openQuestion=task;openNames=names;questionAge.Restart();
        Report(names.Length==1?"Did you mean "+names[0]+"?":"Which chat?","I did not find exactly “"+task.Who+"”. "+(names.Length==1?"Say yes, or choose it.":"Say the name, or choose one.")+" Nothing was sent.");
        var cards=C<StackPanel>("Cards");cards.Children.Clear();L("QuickTitle").Text="Which chat?";
        foreach(string name in names){
            string pick=name;
            Card(pick,task.OpenOnly?"Open this chat":"Send “"+ShortWords(task.Words,60)+"”",()=>SendPicked(new ChatTask{Who=pick,Words=task.Words,OpenOnly=task.OpenOnly,Picked=true,Heard=names.Length==1?task.Who:null}));
        }
        BarState();
    }
    async void SendPicked(ChatTask task){
        if(busy||dispatching||review)return;
        int v=Reset();var ct=cancel.Token;busy=true;
        openQuestion=null;openNames=null;
        try{await RunChat(task,v,ct);}
        catch(OperationCanceledException){}
        catch(Exception e){if(v==rev)Report("Could not finish",e.Message);}
        finally{if(v==rev){busy=false;Footer();}}
    }
}
}

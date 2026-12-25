using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LocalPilot {
internal sealed partial class Shell {
    sealed class Turn {
        public string Text,Slot;
        public int Version,Line;
        public IntPtr Origin;
        public uint Stamp;
        public Command Suggested;
        public readonly Stopwatch Age=Stopwatch.StartNew();
        public CancellationTokenSource Work;
    }
    Turn pending;
    Button editVoice,acceptSuggestion;
    TextBlock heard;
    void ClearTurn(){
        var old=pending;pending=null;
        if(old!=null){
            old.Work.Cancel();old.Work.Dispose();
            if(mode=="Direct"&&!closing)Examples();
        }
        if(acceptSuggestion!=null)acceptSuggestion.Visibility=Visibility.Collapsed;
    }
    void EditVoice(){
        if(mode!="Direct"||labTarget!=null||review||busy||dispatching)return;
        int pos=input.Text.Length;
        Reset();Summon();input.Select(pos,0);
        Status("Edit what I heard","Microphone off. Correct the words and press Enter.");
    }
    bool Current(Turn t){
        return pending==t&&t.Version==rev&&t.Line==lastLine&&mode=="Direct"&&!review&&!paused&&
            t.Age.Elapsed.TotalSeconds<35&&labTarget==null&&!closing;
    }
    Command ResumeTurn(string next,IntPtr origin,uint? stamp){
        var turn=pending;
        if(turn==null)return null;
        bool valid=Current(turn)&&turn.Origin==origin&&turn.Stamp==stamp&&CanApplySpeech(stamp,origin);
        var result=valid?Dialogue.Continue(turn.Slot,turn.Text,next,turn.Suggested):null;
        ClearTurn();
        return result;
    }
    async void ChooseTurn(Turn t,Command choice){
        if(!Current(t)||choice==null||busy||dispatching){
            if(t==pending){ClearTurn();Report("Choice expired","Please repeat the task.");}
            return;
        }
        // A deliberate UI selection ends the recording and establishes fresh input evidence.
        string text=t.Text;
        int v=Reset();
        await Direct(text,v,IntPtr.Zero,choice);
    }
    string ShortWords(string text,int limit){
        if(text.Length<=limit)return text;
        return text.Substring(0,Char.IsHighSurrogate(text[limit-1])?limit-1:limit)+"…";
    }
    void Options(Turn t,string info){
        var cards=C<StackPanel>("Cards");cards.Children.Clear();
        L("QuickTitle").Text="Next step";
        cards.Children.Add(new TextBlock{Text=info,Margin=new Thickness(6,6,6,10),TextWrapping=TextWrapping.Wrap,Foreground=Paint("#175452")});
        if(t.Suggested!=null){
            Card("Review suggestion",Dialogue.Describe(t.Suggested),()=>ChooseTurn(t,t.Suggested));
            if(acceptSuggestion!=null)acceptSuggestion.Visibility=Visibility.Visible;
        }
        if(t.Slot=="intent"){
            Card("Ask offline","Use these words as a local question",()=>ChooseTurn(t,Dialogue.Query("ask",t.Text)));
            if(!Command.LocalOnly){
                Card("Search Google","Review the query before opening",()=>ChooseTurn(t,Dialogue.Query("google",t.Text)));
                Card("Search YouTube","Review the query before opening",()=>ChooseTurn(t,Dialogue.Query("youtube",t.Text)));
            }
        }
        Card("Edit request","Stop listening and correct the words",()=>{if(t==pending)EditVoice();});
    }
    async void Clarify(string text,Command c,IntPtr origin,uint stamp,Observation existing=null,string verb=null,Command near=null){
        ClearTurn();
        if(c.Missing==null||String.IsNullOrWhiteSpace(text)||labTarget!=null){
            Report("Check request",c.Value);return;
        }
        var t=pending=new Turn{Text=text,Slot=c.Missing,Version=rev,Line=lastLine,Origin=origin,Stamp=stamp,
            Work=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,CancellationToken.None)};
        var token=t.Work.Token;
        bool speaking=loop&&mic!=null;
        string help=language=="hi"?"“इसे खोजो” या “जवाब दो” कहें।":language=="gu"?"“એ શોધો” કે “જવાબ આપો” કહો.":"Say “search that” or “ask offline”, or edit the words.";
        string message=t.Slot=="intent"?(Command.LocalOnly?"Choose Ask offline or edit your request.":speaking?help:"Choose a local answer, review a search, or edit your request."):c.Value;
        if(existing!=null)message="No exact label. Say the visible control name or edit your words.";
        Report("Need a detail",message);
        Options(t,message);
        bool goal=near==null&&existing==null&&t.Slot=="intent"&&Thinker.Available&&registered&&target!=null&&GoalAgent.Suitable(text);
        if(near==null&&(t.Slot!="intent"||(!Intelligence.HasReader&&!Intelligence.HasModel)||!Dialogue.SafeTopic(text)||Dialogue.Fragment(text)||text.Length<4))return;
        try{
            var selected=target;
            if(selected!=null&&origin!=IntPtr.Zero&&origin!=hwnd&&origin!=selected.H)return;
            Observation frame=existing;
            if(frame==null&&selected!=null&&(origin==IntPtr.Zero||origin==hwnd||origin==selected.H)){
                Desk.Check(selected);
                frame=await Observe(selected,t.Version,token);
            }
            if(!Current(t)||token.IsCancellationRequested)return;
            var choices=near!=null?new List<Command>{near}:Dialogue.Choices(text,selected,frame);
            if(verb!=null)choices.RemoveAll(x=>x.Expected==null||!x.Value.StartsWith(verb+" ",StringComparison.OrdinalIgnoreCase));
            if(choices.Count==0&&!goal)return;
            var guess=near??Dialogue.NearControl(text,choices);
            // A local match may be synchronous inside RunControl. Let the
            // submitting turn release its busy flag before checking currency.
            if(guess!=null)await Task.Yield();
            else if(choices.Count>0)guess=await Task.Run(()=>Intelligence.Suggest(text,choices,token),token);
            // Several steps, or no single match: offer the reviewed goal loop on the selected window.
            if(guess==null&&goal)guess=new Command("Goal",text,"Work on goal"){Suggested=true,Original=text,Bound=selected};
            if(!Current(t)||token.IsCancellationRequested||guess==null||busy||dispatching||Executor.Stamp()!=stamp||
                (origin!=IntPtr.Zero&&Desk.GetForegroundWindow()!=origin))return;
            t.Suggested=guess;
            string label=ShortWords(Dialogue.Describe(guess),48);
            string hint=speaking?"Say “use suggestion” to review.":"Review the suggestion or choose a different task.";
            Options(t,hint);
            Report("Maybe "+label+"?",hint);
        }catch(OperationCanceledException){}
        catch(Exception){
            if(Current(t)&&!token.IsCancellationRequested)Options(t,"No reliable local suggestion. "+message);
        }
    }
}
}

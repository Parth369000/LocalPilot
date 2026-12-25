using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LocalPilot {
// "Show me how": the user does the steps, LocalPilot only draws them. Nothing here can click, type or press a key.
internal sealed class LessonStep {
    internal string Verb,Name,Words="",Kind="";
    // LocalPilot itself never uses this control. Showing where it is stays allowed, as with "where is".
    internal bool Sensitive;
    internal string Key {get{return Verb+" "+Name;}}
    internal string Title {get{
        return Verb=="click"?"Click “"+Name+"”":Verb=="select"?(Kind=="TabItem"?"Open the “"+Name+"” tab":"Select “"+Name+"”"):
            Verb=="write"?(Words==""?"Type here":"Type “"+(Words.Length>70?Words.Substring(0,69)+"…":Words)+"” here"):Char.ToUpperInvariant(Verb[0])+Verb.Substring(1)+" “"+Name+"”";
    }}
    internal string Sub {get{
        return Sensitive?"Check it first. LocalPilot never clicks this one.":Verb=="write"?"In “"+Name+"”. Then choose Next step.":
            Verb.StartsWith("turn ",StringComparison.Ordinal)?"Click the checkbox":Kind=="RadioButton"?"Click the option":"";
    }}
}
internal static class Lesson {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex[] Asks={
        new Regex(@"^(?:show me how (?:to|i can|can i|do i|i could|you)|teach me (?:how )?to|(?:guide|walk|take) me through(?: how to)?|show me (?:the )?steps (?:to|for)|i want to (?:learn|see) how to) (?<do>.+)$",Opt),
        new Regex(@"^how (?:do|can|could|would|should) (?:i|we|you) (?<do>.+?),? (?:here|in this (?:window|app)|on this (?:screen|page|window))$",Opt),
        new Regex(@"^(?:how to|show how to) (?<do>.+?),? (?:here|in this (?:window|app)|on this (?:screen|page|window))$",Opt)};
    static readonly Regex[] Local={
        new Regex(@"^(?:मुझे )?(?:दिखाओ|दिखाइए|सिखाओ|सिखाइए|बताओ) (?:कि )?(?<do>.+?) कैसे (?:करें|करूँ|करूं|करते हैं|करना है)$",Opt),
        new Regex(@"^(?<do>.+?) कैसे (?:करें|करूँ|करूं|करते हैं|करना है),? (?:मुझे |ये |यह )?(?:दिखाओ|दिखाइए|सिखाओ|सिखाइए)$",Opt),
        new Regex(@"^(?:મને )?(?:બતાવો|શીખવો|શીખવાડો) (?:કે )?(?<do>.+?) કેવી રીતે (?:કરવું|કરવો|કરવી|કરું|કરાય)$",Opt),
        new Regex(@"^(?<do>.+?) કેવી રીતે (?:કરવું|કરવો|કરવી|કરું|કરાય),? (?:મને |તે |એ )?(?:બતાવો|શીખવો|શીખવાડો)$",Opt)};
    static readonly Regex Asked=new Regex(@"^how (?:do|can|could|would|should) (?:i|we|you) (?<do>.+)$",Opt);
    static string Clean(string s){return Regex.Replace(NaturalSpeech.WithoutCourtesy(s.Trim()),@"\s+"," ").TrimEnd('.','!','?','।',' ');}
    internal static Command Parse(string text){
        if(String.IsNullOrWhiteSpace(text)||text.Length>400)return null;
        string s=Clean(text);
        foreach(var r in Asks){
            var m=r.Match(s);if(!m.Success)continue;
            // "Show me how to X here" and "show me how to X in this window" both mean the window in front.
            return new Command("Teach",Regex.Replace(m.Groups["do"].Value.Trim(),@",? (?:here|in this (?:window|app)|on this (?:screen|page|window))$","",Opt),"Show me how");
        }
        foreach(var r in Local){
            var m=r.Match(s);if(m.Success)return new Command("Teach",m.Groups["do"].Value.Trim()+(Regex.IsMatch(s,"[\u0a80-\u0aff]")?" કરો":" करो"),"Show me how");
        }
        return null;
    }
    // "How do I turn on X?" without "here" is still a question. It becomes a lesson only if this window has that control.
    internal static string Maybe(string text){
        var m=Asked.Match(Clean(text));
        return m.Success&&AppTask.Exact(m.Groups["do"].Value)!=null?m.Groups["do"].Value:null;
    }
    static string VerbFor(Item a,string asked){
        if(a.Kind=="CheckBox")return asked=="turn on"||asked=="turn off"?asked:a.State=="On"?"turn off":"turn on";
        return a.Kind=="TabItem"||a.Kind=="RadioButton"?"select":a.Kind=="Edit"?"write":"click";
    }
    internal static bool Sensitive(Target t,Item a){
        string why=Desk.Block(t,a,"click");return why.StartsWith("Sensitive",StringComparison.Ordinal)||why.StartsWith("Review this sensitive",StringComparison.Ordinal);
    }
    internal static LessonStep For(Target t,Item a,string asked,string words=""){
        return new LessonStep{Verb=VerbFor(a,asked),Name=a.Name,Kind=a.Kind,Words=words,Sensitive=Sensitive(t,a)};
    }
    static Item Named(string label,List<Item> controls){
        var hits=controls.Where(x=>x.Kind!="Text"&&String.Equals(x.Name,label,StringComparison.OrdinalIgnoreCase)).ToList();
        if(hits.Count==1)return hits[0];
        if(hits.Count>1)return null;
        // The looser match may only point at something, which is all a lesson does.
        int at=Desk.Match(controls,label);return at>=0&&controls[at].Kind!="Text"?controls[at]:null;
    }
    // Steps in the user's own words. Later ones may not be visible yet. Null when the first is not in this window.
    internal static List<LessonStep> Exact(string goal,Target t,List<Item> controls){
        var c=AppTask.Exact(goal);if(c==null)return null;
        if(c.Kind=="Field"){
            var field=controls.Where(x=>x.Kind=="Edit"&&String.Equals(x.Name,c.FieldName,StringComparison.OrdinalIgnoreCase)).ToList();
            return field.Count==1?new List<LessonStep>{For(t,field[0],"write",c.Value)}:null;
        }
        var steps=new List<LessonStep>();
        foreach(string part in AdaptiveSteps.Split(c.Value)){
            Request r;try{r=Request.Parse(part);}catch(Exception){return null;}
            if(r.Verb=="show"||steps.Count>=8)return null;
            var several=Regex.Split(r.Label,@"\s+and\s+",Opt);
            var names=several.Length>1&&Named(r.Label,controls)==null&&several.All(x=>Named(x,controls)!=null)?several:new[]{r.Label};
            foreach(string name in names){
                var a=Named(name,controls);
                if(a==null&&steps.Count==0)return null;
                steps.Add(a!=null?For(t,a,r.Verb):new LessonStep{Verb=r.Verb,Name=name});
            }
        }
        return steps;
    }
    // For requests the planner must not touch, such as "send this": a button whose whole name is in the request can still be pointed at.
    internal static LessonStep Mentioned(string goal,Target t,List<Item> controls){
        var hits=controls.Where(x=>(x.Kind=="Button"||x.Kind=="Hyperlink"||x.Kind=="MenuItem")&&x.Name.Length>=3&&
            Regex.IsMatch(goal,@"(?<!\w)"+Regex.Escape(x.Name)+@"(?!\w)",Opt)).OrderByDescending(x=>x.Name.Length).ToList();
        return hits.Count==0||hits.Count>1&&hits[1].Name.Length==hits[0].Name.Length?null:For(t,hits[0],"click");
    }
    internal static Item Find(LessonStep s,List<Item> controls){
        var hits=controls.Where(x=>x.Kind!="Text"&&String.Equals(x.Name,s.Name,StringComparison.OrdinalIgnoreCase)&&(s.Kind==""||x.Kind==s.Kind)).ToList();
        return hits.Count==1?hits[0]:null;
    }
    // Only states that Windows reports. A click or typed text is never assumed from these.
    internal static bool Already(LessonStep s,List<Item> controls){
        var a=Find(s,controls);if(a==null)return false;
        return s.Verb=="turn on"&&a.State=="On"||s.Verb=="turn off"&&a.State=="Off"||s.Verb=="select"&&a.State=="Selected";
    }
    // A button was used if the window's controls or the practice count changed. States of other controls do not count.
    internal static bool Moved(Observation before,Observation now){
        return before.Counter!=now.Counter||!new HashSet<string>(before.Controls.Select(x=>x.Key)).SetEquals(now.Controls.Select(x=>x.Key));
    }
}
internal sealed partial class Shell {
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    Sketch sketch;bool teaching,yourTurn;string lessonWord="";List<LessonStep> lessonLeft;string lessonGoal="";
    void EndSketch(){
        teaching=yourTurn=false;lessonWord="";
        if(sketch!=null){var old=sketch;sketch=null;old.Close();old.Dispose();}
    }
    // Words that steer a lesson. Returns false for everything else, which then goes the usual way.
    bool LessonWord(string said){
        if(!teaching)return false;
        string s=Regex.Replace(said.ToLowerInvariant(),@"[.,!?।]"," ").Trim();s=Regex.Replace(s,@"\s+"," ");
        if(Regex.IsMatch(s,@"^(?:(?:ok|okay|yes|and) )?(?:next|next step|done|i did it|i did that|did it|go on|continue|what next|what's next|now what|आगे|अगला|हो गया|कर दिया|આગળ|થઈ ગયું|કરી દીધું)$")){lessonWord="next";return true;}
        if(Regex.IsMatch(s,@"^(?:(?:ok|okay|no|just|please|can you|now) )*(?:do it(?: for me| yourself)?|you do it|do this for me|do that for me|तुम करो|आप करो|मेरे लिए करो|તમે કરો|તમે કરી દો)(?: please)?$")){HandOver();return true;}
        return false;
    }
    // From showing to doing. It starts the ordinary task, with its ordinary review.
    void HandOver(){
        if(!teaching||running==null||lessonLeft==null||lessonLeft.Count==0)return;
        if(lessonLeft.Any(x=>x.Sensitive||x.Verb=="write"&&x.Words=="")||target==null){Report("Do this one yourself","LocalPilot does not use “"+lessonLeft.First(x=>x.Sensitive||x.Verb=="write"&&x.Words=="").Name+"”.");return;}
        string next=lessonGoal!=""?"goal: "+lessonGoal:lessonLeft.Count==1&&lessonLeft[0].Verb=="write"?"type "+lessonLeft[0].Words+" into the "+lessonLeft[0].Name+" field":
            String.Join(" then ",lessonLeft.Select(x=>x.Key));
        Change(next,running,null);
    }
    void LessonCards(LessonStep step){
        L("QuickTitle").Text="Lesson";
        var cards=C<StackPanel>("Cards");cards.Children.Clear();
        var row=new WrapPanel();
        Action<string,string,bool,Action> add=(text,tip,main,go)=>{
            var b=new Button{Content=text,ToolTip=tip,Margin=new Thickness(0,0,8,0),Background=Paint(main?"#0E7A6B":"#EDF1F2"),Foreground=main?System.Windows.Media.Brushes.White:Paint("#1A2328")};
            if(bar)b.Style=(Style)barView.FindResource("solid");else b.Padding=new Thickness(12,7,12,7);
            if(!main){b.Background=Paint("#EDF1F2");b.Foreground=Paint("#1A2328");}
            b.Click+=(s,e)=>go();row.Children.Add(b);
        };
        add("Next step","You did this step, or want to skip it",true,()=>lessonWord="next");
        if(!step.Sensitive&&(step.Verb!="write"||step.Words!="")&&target!=null)add("Do it for me","LocalPilot does the rest, after you review it",false,HandOver);
        add("End lesson","Remove the notes",false,()=>lessonWord="end");
        cards.Children.Add(row);BarState();
    }
    Target Renewed(Target t){return Desk.Windows().FirstOrDefault(x=>x.H==t.H&&x.Pid==t.Pid&&x.Birth==t.Birth);}
    // A step that was named before it could be seen gets its real name, kind and warning once it is there.
    static bool Fill(Target t,List<LessonStep> left,Observation seen){
        bool first=false;
        for(int i=0;i<left.Count;i++){
            if(left[i].Kind!="")continue;
            var a=Lesson.Find(left[i],seen.Controls);if(a==null)continue;
            left[i]=Lesson.For(t,a,left[i].Verb,left[i].Words);first|=i==0;
        }
        return first;
    }
    void DrawStep(Target t,List<LessonStep> left,int number,Observation seen){
        var a=Lesson.Find(left[0],seen.Controls);
        if(a==null){if(sketch!=null)sketch.Hide();return;}
        var area=a.Area;
        StepAside(new[]{new System.Drawing.Point(area.Left,area.Top),new System.Drawing.Point(area.Right,area.Bottom),new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2)});
        w.UpdateLayout();
        var scene=new Scene{Now=area,Number=number,Title=left[0].Title,Sub=left[0].Sub,Screen=System.Windows.Forms.Screen.FromHandle(t.H).WorkingArea,Scale=Math.Max(1f,GetDpiForWindow(t.H)/96f)};
        Desk.Bounds b;if(w.IsVisible&&Desk.GetWindowRect(hwnd,out b))scene.Bar=Rectangle.FromLTRB(b.L,b.T,b.R,b.B);
        scene.Controls.AddRange(seen.Controls.Where(x=>x.Key!=a.Key).Select(x=>x.Area));
        var used=new HashSet<string>{a.Key};
        for(int i=1;i<left.Count;i++){
            var x=Lesson.Find(left[i],seen.Controls);if(x==null||!used.Add(x.Key))continue;
            scene.Later.Add(x.Area);scene.LaterNumbers.Add(number+i);
        }
        if(sketch==null)sketch=new Sketch();
        sketch.Draw(scene);if(!sketch.Visible)sketch.Show();
    }
    // Shows one step until the user has done it. Returns done, end, or idle. It only looks after the user did something.
    async Task<string> WatchStep(LessonRun r,List<LessonStep> left,int number,int total,int v,CancellationToken ct){
        Fill(r.T,left,r.Seen);var step=left[0];lessonLeft=left;lessonWord="";r.Fresh=false;
        var start=r.Seen;uint mark=Executor.Stamp();var clock=Stopwatch.StartNew();long look=-1,moved=-1,slow=5000,used=-1;bool visible=false,released=false,drawn=false,placed=true;
        int button=System.Windows.Forms.SystemInformation.MouseButtonsSwapped?2:1;GetAsyncKeyState(button);
        Desk.Bounds place;Desk.GetWindowRect(r.T.H,out place);
        Action say=()=>{bool there=Lesson.Find(step,r.Seen.Controls)!=null;
            Report("Step "+number+" of "+total,there?step.Title+(step.Sub==""?".":". "+step.Sub+(step.Sub.EndsWith(".")?"":".")):"Look for “"+step.Name+"”. It is not visible yet. Open the place where it is.");};
        yourTurn=true;LessonCards(step);say();
        while(true){
            await Task.Delay(30,ct);if(v!=rev)throw new OperationCanceledException();
            long now=clock.ElapsedMilliseconds;
            if(lessonWord=="next")return "done";
            if(lessonWord=="end")return "end";
            if(now>240000)return "idle";
            Desk.Bounds at;if(!Desk.GetWindowRect(r.T.H,out at))throw new Exception("The window was closed. The lesson ended.");
            var front=Desk.GetForegroundWindow();
            if(!at.Equals(place)){place=at;moved=now;if(sketch!=null)sketch.Hide();drawn=visible=placed=false;continue;}
            if(moved>=0&&now-moved>250){moved=-1;look=now;}
            // Notes belong to that window only. Another app in front hides them.
            bool here=front==r.T.H||front==hwnd;
            if(placed&&here!=visible){
                if(!here){if(sketch!=null)sketch.Hide();visible=false;drawn=false;}
                else{visible=true;if(!drawn){DrawStep(r.T,left,number,r.Seen);drawn=true;}}
            }
            var a=Lesson.Find(step,r.Seen.Controls);
            int keys=GetAsyncKeyState(button);bool down=(keys&0x8000)!=0;
            if(!down&&(keys&1)==0)released=true;
            else if(released&&a!=null&&used<0){
                var p=System.Windows.Forms.Cursor.Position;
                if(a.Area.Contains(p)&&GetAncestor(WindowFromPoint(p),2)==r.T.H){used=now;look=now+350;}
            }
            uint stamp=Executor.Stamp();
            if(stamp!=mark){mark=stamp;if(look<0)look=now+400;}
            if(look<0&&now>slow)look=now;
            if(look<0||now<look||down)continue;
            look=-1;slow=now+5000;
            Observation seen=null;
            try{var t=Renewed(r.T);if(t!=null){if(t.Title!=r.T.Title){r.T=t;TakeAgain();}seen=await Task.Run(()=>Observation.Take(t,false,ct),ct);}}
            catch(OperationCanceledException){throw;}
            catch(Exception){}
            if(v!=rev)throw new OperationCanceledException();
            // A button that opens a dialog can block its window. That still means it was used.
            if(seen==null){if(used>=0&&step.Verb=="click")return "done";look=clock.ElapsedMilliseconds+900;continue;}
            bool changed=!Observation.Stable(r.Seen.Controls,seen.Controls);r.Seen=seen;
            // Drawn again only from what was read after the window stopped moving.
            if(moved<0)placed=true;
            if(Fill(r.T,left,seen)){step=left[0];start=seen;a=Lesson.Find(step,seen.Controls);used=-1;LessonCards(step);say();drawn=visible=false;continue;}
            if(step.Verb=="click"?used>=0||a!=null&&Lesson.Moved(start,seen):step.Verb!="write"&&Lesson.Already(step,seen.Controls)){r.Fresh=true;return "done";}
            if(used>=0)used=-1;
            if(changed){if(a==null){start=seen;say();}drawn=false;visible=false;}
            else if(!drawn)visible=false;
        }
    }
    sealed class LessonRun {internal Target T;internal Observation Seen;internal bool Fresh;}
    // Returns false when this window has no way to show it, so the caller can answer in words instead.
    async Task<bool> Teach(string goal,bool sure,Target t,int v,CancellationToken ct){
        var windows=Desk.Windows();
        var named=Regex.Match(goal,@"^(.+) (?:in|on) (?:the )?(.+?)(?: window| app)?$",RegexOptions.IgnoreCase);
        if(named.Success&&OpenNow(windows,named.Groups[2].Value,null)){t=AppTask.Find(windows,named.Groups[2].Value,null);goal=named.Groups[1].Value;if(bar)Adopt(t);}
        if(t==null){if(!sure)return false;throw new Exception("Open the app you want to learn, then ask again.");}
        var r=new LessonRun{T=t};
        Report("Looking at "+t.Name,"Finding the steps");
        r.Seen=await Task.Run(()=>Observation.Take(t,false,ct),ct);
        if(v!=rev)throw new OperationCanceledException();
        var steps=Lesson.Exact(goal,t,r.Seen.Controls);
        if(steps==null&&!sure)return false;
        GoalAgent.Planner planner=null;var history=new List<string>();var settled=new HashSet<string>();
        if(steps==null){
            if(Thinker.Available&&GoalAgent.Suitable(goal))planner=new GoalAgent.Planner(goal,ct);
            else{var one=Lesson.Mentioned(goal,t,r.Seen.Controls);if(one==null)return false;steps=new List<LessonStep>{one};}
        }
        lessonGoal=planner==null?"":goal;
        Desk.SetForegroundWindow(t.H);await Task.Delay(145,ct);
        int done=0;string end="";bool shown=false;
        try{
            teaching=true;
            if(steps!=null&&steps.Count==1&&Lesson.Already(steps[0],r.Seen.Controls)){
                var s=steps[0];string state=s.Verb=="select"?"already selected":"already "+s.Verb.Substring(5);
                Examples();Report("Nothing to do","“"+s.Name+"” is "+state+". It is marked on the screen.");
                var a=Lesson.Find(s,r.Seen.Controls);ring=new Ring(a.Area);ring.Show();return true;
            }
            while(end==""){
                List<LessonStep> left;
                if(planner==null){
                    while(steps.Count>0&&Lesson.Already(steps[0],r.Seen.Controls))steps.RemoveAt(0);
                    left=steps;if(left.Count==0)break;
                }else{
                    // Steps the user already did out of order are not shown, and need no new planning.
                    while(true){
                        var ahead=planner.Upcoming().FirstOrDefault();var x=ahead==null?null:FromPlan(ahead,r);
                        if(x==null||!Lesson.Already(x,r.Seen.Controls))break;
                        planner.Skip(1);history.Add(ahead+" -> done");
                    }
                    Report(Thinker.Loaded?"Working out the steps":"Loading the local model",ShortWords(goal,80));
                    var options=GoalAgent.Options(goal,r.T,r.Seen,settled).Where(c=>c.Kind!="Scroll").ToList();var seen=r.Seen;
                    string pick=await Task.Run(()=>planner.Next(seen,options,history),ct);
                    if(v!=rev)throw new OperationCanceledException();
                    if(pick=="done")break;
                    left=pick=="ask"?null:new[]{pick}.Concat(planner.Upcoming()).Select(x=>FromPlan(x,r)).TakeWhile(x=>x!=null).ToList();
                    if(left!=null&&left.Count>0&&left[0].Verb=="write"&&left[0].Words==""){
                        string field=left[0].Name;left[0].Words=await Task.Run(()=>GoalAgent.Draft(goal,field,ct),ct)??"";
                    }
                    if(left==null||left.Count==0){
                        if(shown){end="lost";break;}
                        var one=Lesson.Mentioned(goal,r.T,r.Seen.Controls);if(one==null)return false;
                        planner=null;lessonGoal="";steps=left=new List<LessonStep>{one};
                    }
                }
                shown=true;
                var step=left[0];string how=await WatchStep(r,left,done+1,done+left.Count,v,ct);step=left[0];yourTurn=false;
                if(how!="done"){end=how;break;}
                done++;
                if(running!=null)running.Done.Add(step.Key);
                history.Add(step.Key+" -> done");
                var last=Lesson.Find(step,r.Seen.Controls);if(last!=null&&step.Verb!="click")settled.Add(last.Key);
                if(planner==null)steps.RemoveAt(0);
                if(done>=12){end="lost";break;}
                // A dialog of the same app that just opened is where the lesson goes on.
                try{
                    var now=Desk.Current(Desk.GetForegroundWindow());
                    if(now!=null&&now.Pid==r.T.Pid&&now.H!=r.T.H&&Usable(now)&&(planner!=null||steps.Count>0)){r.T=now;if(bar)Adopt(now);r.Fresh=false;}
                    var again=r.Fresh?null:Renewed(r.T);if(again!=null){r.T=again;r.Seen=await Task.Run(()=>Observation.Take(again,false,ct),ct);}
                }catch(OperationCanceledException){throw;}catch(Exception){}
                if(v!=rev)throw new OperationCanceledException();
            }
            string count=done==1?"1 step":done+" steps";
            Examples();
            if(end=="lost")Report("I cannot see the rest","After "+count+", this window no longer shows a next step I am sure of.");
            else if(end=="end"||end=="idle")Report("Lesson ended",end=="idle"?"Nothing happened for four minutes. The notes are gone.":"The notes are gone.");
            else if(!shown)Report("Nothing to do","It already looks the way you want.");
            else Report("That was the last step",count+" shown. You did it yourself, LocalPilot clicked nothing.");
            return true;
        }finally{if(v==rev)EndSketch();}
    }
    static LessonStep FromPlan(string line,LessonRun r){
        string name=line.StartsWith("type into ",StringComparison.Ordinal)?line.Substring(10):Request.Parse(line).Label;
        var hits=r.Seen.Controls.Where(x=>x.Kind!="Text"&&String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToList();
        return hits.Count!=1?null:Lesson.For(r.T,hits[0],line.StartsWith("type into ",StringComparison.Ordinal)?"write":Request.Parse(line).Verb);
    }
}
}

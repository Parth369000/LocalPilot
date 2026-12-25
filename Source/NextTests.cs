using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
// Goal loop and action checks on made-up windows. No input is sent and no real window is read.
internal static class NextTests {
    sealed class Fake {
        internal readonly Target T=new Target{Name="Fixture",Title="Made-up window"};
        readonly List<Item> rows=new List<Item>();
        internal readonly List<string> Sent=new List<string>();
        internal int Count;internal bool Counts;internal Action<Fake,string> After;
        internal Fake Add(string name,string kind,string state=""){
            rows.Add(new Item{Name=name,Kind=kind,Key=kind+"|"+name,State=state,Area=new Rectangle(10,10+rows.Count*40,180,30)});return this;
        }
        internal Observation Look(){
            return new Observation{Controls=rows.Select(r=>new Item{Name=r.Name,Kind=r.Kind,Key=r.Key,State=r.State,Area=r.Area}).ToList(),Text=new List<Item>(),Counter=Counts?(int?)Count:null};
        }
        internal string State(string name){return rows.First(r=>r.Name==name).State;}
        internal string Act(Command c){
            Sent.Add(GoalAgent.Name(c));
            string result=Change(c);if(After!=null)After(this,GoalAgent.Name(c));return result;
        }
        string Change(Command c){
            if(c.Kind!="Control")return "done";
            var step=Flow.Plan(T,c.Value,Look().Controls).Single();
            var row=rows.First(r=>r.Key==step.Control.Key);
            if(step.Verb=="click"){if(row.Name=="Increase")Count++;if(row.Name=="Decrease")Count--;return "Invoked once.";}
            if(step.Verb=="select"){foreach(var r in rows.Where(r=>r.Kind==row.Kind))r.State="Available";row.State="Selected";return "Verified.";}
            row.State=step.Verb=="turn on"?"On":"Off";return "Verified.";
        }
    }
    static Fake Settings(){return new Fake{Counts=true}.Add("Focus mode","CheckBox","Off").Add("Quiet hours","CheckBox","On").Add("Increase","Button").Add("Decrease","Button")
        .Add("Grid view","RadioButton","Available").Add("List view","RadioButton","Selected").Add("Delete account","Button").Add("Send","Button").Add("Draft","Edit").Add("Password","Edit");}
    static Fake Player(){return new Fake().Add("Play","Button").Add("Next track","Button").Add("Previous track","Button").Add("Shuffle","CheckBox","Off")
        .Add("Repeat","CheckBox","On").Add("Library","TabItem","Selected").Add("Playlists","TabItem","Available").Add("Remove song","Button");}
    static Fake Editor(){return new Fake().Add("Bold","CheckBox","Off").Add("Spell check","CheckBox","Off").Add("Word wrap","CheckBox","On").Add("Dark mode","CheckBox","Off")
        .Add("Zoom in","Button").Add("Zoom out","Button").Add("Page view","TabItem","Selected").Add("Outline view","TabItem","Available").Add("Title","Edit");}
    static GoalAgent.Outcome Go(string goal,Fake f,Func<Observation,List<Command>,List<string>,Task<string>> choose,CancellationToken ct=default(CancellationToken),bool refuse=false){
        return GoalAgent.Run(goal,f.T,()=>Task.FromResult(f.Look()),choose,(c,seen,n)=>Task.FromResult(refuse?null:f.Act(c)),ct).GetAwaiter().GetResult();
    }
    static bool Throws(Action a){try{a();return false;}catch(Exception){return true;}}
    internal static void Run(Action<bool,string> check){
        var t=new Target{Name="Fixture"};
        var plain=Settings();
        var names=GoalAgent.Options("change it",plain.T,plain.Look(),new HashSet<string>()).Select(GoalAgent.Name).ToList();
        check(names.Contains("turn on Focus mode")&&names.Contains("turn off Quiet hours")&&names.Contains("type into Draft")&&
            !names.Any(n=>n.Contains("Delete")||n.Contains("Send")||n.Contains("Password")||n.StartsWith("scroll")),"Goal steps exclude sensitive controls and password fields");
        Func<string[],Func<Observation,List<Command>,List<string>,Task<string>>> script=list=>{int i=0;return (o,c,h)=>Task.FromResult(i<list.Length?list[i++]:"done");};
        var f=Settings();var end=Go("two changes",f,script(new[]{"turn on Focus mode","select Grid view"}));
        check(end.Kind=="done"&&end.Steps==2&&f.State("Focus mode")=="On"&&f.State("Grid view")=="Selected","Goal loop looks again and continues after each step");
        f=Settings();check(Throws(()=>Go("undo it",f,script(new[]{"turn on Focus mode","turn off Focus mode"})))&&f.State("Focus mode")=="On","Goal loop cannot flip a setting back");
        f=Settings();check(Throws(()=>Go("delete it",f,script(new[]{"click Delete account"})))&&f.Sent.Count==0,"A step outside the offered list is refused");
        f=Settings();end=Go("count forever",f,(o,c,h)=>Task.FromResult("click Increase"));
        check(end.Kind=="limit"&&f.Count==5,"Repeated clicks stop at the limit");
        f=Settings();end=Go("cancel",f,script(new[]{"turn on Focus mode"}),default(CancellationToken),true);
        check(end.Kind=="cancelled"&&f.Sent.Count==0,"Declined review ends the goal");
        f=Settings();check(Throws(()=>Go("stop",f,script(new[]{"turn on Focus mode"}),new CancellationToken(true)))&&f.Sent.Count==0,"Stop ends the goal before a step");
        using(var stop=new CancellationTokenSource()){
            f=Settings();
            check(Throws(()=>Go("stop",f,(o,c,h)=>{stop.Cancel();return Task.FromResult("turn on Focus mode");},stop.Token))&&f.Sent.Count==0,"Stop while thinking sends nothing");
        }
        // The planner, with a scripted model.
        int calls=0;f=Settings();
        var fixedPlan=new GoalAgent.Planner("x",default(CancellationToken),(sys,user,list)=>{calls++;return new List<string>{"turn on Focus mode","click Increase"};});
        end=Go("x",f,(o,c,h)=>Task.FromResult(fixedPlan.Next(o,c,h)));
        check(end.Kind=="done"&&end.Steps==2&&calls==1,"A plan runs once and adds nothing");
        calls=0;f=Settings();f.After=(x,s)=>{if(s=="select Grid view")x.Add("Large tiles","Button");};
        var grows=new GoalAgent.Planner("x",default(CancellationToken),(sys,user,list)=>new List<string>{++calls==1?"select Grid view":"click Large tiles"});
        end=Go("x",f,(o,c,h)=>Task.FromResult(grows.Next(o,c,h)));
        check(end.Kind=="done"&&calls==2&&f.Sent.Last()=="click Large tiles","New controls lead to a new plan");
        calls=0;f=Settings();var lost=new GoalAgent.Planner("x",default(CancellationToken),(sys,user,list)=>{calls++;return new List<string>{"click Gone"};});
        check(Go("x",f,(o,c,h)=>Task.FromResult(lost.Next(o,c,h))).Kind!="limit"&&f.Sent.Count==0,"A planned step that is not offered is never sent");
        var picky=new GoalAgent.Planner("x",default(CancellationToken),(sys,user,list)=>new List<string>{"click Increase"},(sys,user)=>false);
        f=Settings();check(Go("x",f,(o,c,h)=>Task.FromResult(picky.Next(o,c,h))).Kind=="ask"&&f.Sent.Count==0,"A plan that does not fit the request becomes a question");
        // Several planned steps share one review.
        Func<Fake,string[],int,int[],GoalAgent.Outcome> batch=(x,list,most,sizes)=>{
            var pl=new GoalAgent.Planner("x",default(CancellationToken),(sys,user,l)=>list.ToList());int n=0;
            return GoalAgent.Run("x",x.T,()=>Task.FromResult(x.Look()),(o,c,h)=>Task.FromResult(pl.Next(o,c,h)),(c,seen,k)=>{sizes[n++]=1;return Task.FromResult(x.Act(c));},default(CancellationToken),
                pl,(g,seen,k)=>{sizes[n++]=g.Count;foreach(var c in g.Take(most))x.Act(c);return Task.FromResult(Math.Min(most,g.Count));}).GetAwaiter().GetResult();
        };
        var sized=new int[9];f=Settings();end=batch(f,new[]{"turn on Focus mode","turn off Quiet hours","click Increase"},9,sized);
        check(end.Kind=="done"&&end.Steps==3&&sized[0]==3&&sized[1]==0&&f.Count==1&&f.State("Quiet hours")=="Off","Three planned steps share one review");
        sized=new int[9];f=Settings();end=batch(f,new[]{"turn on Focus mode","click Increase","click Increase","select Grid view"},9,sized);
        check(end.Steps==4&&sized.Take(4).SequenceEqual(new[]{2,1,1,0})&&f.Count==2,"Nothing is grouped after a button");
        sized=new int[9];f=Settings();end=batch(f,new[]{"select Grid view","turn on Focus mode"},9,sized);
        check(end.Steps==2&&sized[0]==1,"Nothing is grouped after a tab or option");
        sized=new int[9];f=Settings();end=batch(f,new[]{"turn on Focus mode","turn off Quiet hours","click Increase"},1,sized);
        check(end.Kind=="done"&&end.Steps==3&&f.Sent.Count==3&&sized[1]==2,"A plan cut short is reviewed again for the rest");
        sized=new int[9];f=Settings();end=batch(f,new[]{"turn on Focus mode","turn off Quiet hours"},0,sized);
        check(end.Kind=="cancelled"&&f.Sent.Count==0,"Declining the list sends nothing");
        sized=new int[9];f=Settings();end=batch(f,new[]{"turn on Focus mode","click Send"},9,sized);
        check(end.Kind=="ask"&&f.Sent.Count==0||f.Sent.SequenceEqual(new[]{"turn on Focus mode"}),"A sensitive control never joins the list");
        check(Shell.SecondEsc(900,0)&&!Shell.SecondEsc(1500,0),"Esc twice within a second");
        check(Shell.OnlyMoved(true,3,3)&&!Shell.OnlyMoved(true,4,3)&&!Shell.OnlyMoved(false,3,3),"Only mouse movement over the bar is ignored while speaking");
        check(GoalAgent.Dropped("Goal cancelled. 0 steps done.")&&GoalAgent.Dropped("Cancelled Nothing sent.")&&!GoalAgent.Dropped("Goal looks finished. 2 steps done."),"A declined goal does not colour the next one");
        // What a sentence said during a task means. [task | said | kind | text]
        var there=Settings().Look().Controls;
        foreach(var row in new[]{
            "turn on Focus mode|actually turn on quiet hours|Change|turn on quiet hours","turn on Focus mode|no, quiet hours|Change|turn on Quiet hours",
            "turn on Focus mode|turn off quiet hours instead|Change|turn off quiet hours","turn on Focus mode|no wait, turn it off|Change|turn off Focus mode",
            "turn on Focus mode|no, grid view|Change|select Grid view","select Grid view|actually list view|Change|select List view","select Grid view|sorry, I mean increase|Change|click Increase",
            "click Increase|no, quiet hours|Ask|","turn on Focus mode|no|Halt|","turn on Focus mode|no no no|Halt|","turn on Focus mode|don't touch focus mode|Halt|",
            "goal: reduce distractions|don't touch focus mode|Skip|Focus mode","goal: reduce distractions|no, leave quiet hours alone|Skip|Quiet hours","goal: reduce distractions|skip focus mode|Skip|Focus mode",
            "goal: reduce distractions|don't worry about it|None|","goal: reduce distractions|actually leave the blue one alone|Ask|",
            "goal: reduce distractions|no, make it louder|Change|goal: reduce distractions. Correction: make it louder","goal: reduce distractions|also raise the count by two|Change|goal: reduce distractions. Also: raise the count by two",
            "goal: reduce distractions|actually select grid view|Change|select grid view","goal: reduce distractions|then select grid view|Next|select grid view","turn on Focus mode|also click increase|Next|click increase",
            "turn on Focus mode|what time is it|Next|what time is it","turn on Focus mode|no problem|None|","turn on Focus mode|okay that's fine|None|","turn on Focus mode|did you see the match yesterday|None|",
            "turn on Focus mode|yes|None|","goal: reduce distractions|no, delete everything|Ask|","turn on Focus mode|actually turn on quiet hours no wait grid view|Ask|",
            "turn on Focus mode|नहीं, फोकस मोड बंद करो|Change|फोकस मोड बंद करो","turn on Focus mode|ના, ફોકસ મોડ બંધ કરો|Change|ફોકસ મોડ બંધ કરો","turn on Focus mode|फिर समय बताओ|Next|समय बताओ"}){
            var x=row.Split('|');var c=Correction.Read(x[1],Command.Parse(x[0]),x[0],there);
            check(c.Kind==x[2]&&c.Text==x[3],"During “"+x[0]+"”, “"+x[1]+"” means "+x[2]+(c.Kind==x[2]&&c.Text==x[3]?"":" (got "+c.Kind+" "+c.Text+")"));
        }
        Func<AppTask,string> parts=k=>k==null?"none":k.CopyField!=null?"copy "+k.CopyField+"@"+k.Parts[0].App+">"+k.Parts[1].Words+"@"+k.Parts[1].App:
            String.Join(";",k.Parts.Select(z=>z.App+"="+(z.Task==null?"?"+z.Words:z.Task.Kind=="Field"?z.Task.FieldName+":"+z.Task.Value:z.Task.Value)));
        foreach(var row in new[]{
            "in Notes turn on Dark mode then in Player click Play|Notes=turn on Dark mode;Player=click Play","In Notes, turn on Dark mode, and in Player, select Playlists.|Notes=turn on Dark mode;Player=select Playlists",
            "click Play in Player and turn off Dark mode in Trip notes|Player=click Play;Trip notes=turn off Dark mode","please turn on Bold and select Outline in Notes then click Play in Player|Notes=turn on Bold and select Outline;Player=click Play",
            "turn on Bold here then switch to Player and click Play|=turn on Bold;Player=click Play","turn on Bold in this window then switch to Player and click Play|=turn on Bold;Player=click Play",
            "in Notes type meet Asha in Pune and call Ravi into the Title field, then in Player click Play|Notes=Title:meet Asha in Pune and call Ravi;Player=click Play",
            "in the Notes window turn on Bold|Notes=turn on Bold","copy the Total field from Budget to the Amount field in Invoice|copy Total@Budget>Amount@Invoice","copy Total from Budget into Amount in Invoice|copy Total@Budget>Amount@Invoice",
            "copy the invoice file from Downloads to the backup folder in Documents|none","type meet in Paris and sit in Rome into the Title field|none","take a note turn on Bold in Notes and click Play in Player|none",
            "turn on Bold then click Play in Player|none","what is the tallest building in India and in China|none","in Notes send the mail then in Player click Play|none","in Notes make it darker then in Player click Play|none",
            "ઘટાડો પર ક્લિક ન કરો|none","Notesમાં Play પર ક્લિક ન કરો|none","Notes में Dark mode चालू मत करो फिर Player में Play पर क्लिक मत करो|none","in Notes don't turn on Bold then in Player don't click Play|none","in Notes do not click Bold|none",
            "Notes में Dark mode चालू करो फिर Player में Play पर क्लिक करो|Notes=turn on Dark mode;Player=click Play","Notesમાં Dark mode ચાલુ કરો પછી Playerમાં Play પર ક્લિક કરો|Notes=turn on Dark mode;Player=click Play"}){
            var x=row.Split('|');string got=x[0].StartsWith("take a note")?(Command.Parse(x[0]).Kind=="Across"?"Across":"none"):parts(AppTask.Read(x[0]));
            check(got==x[1]&&(Command.Parse(x[0]).Kind=="Across")==(x[1]!="none"),"Two windows: “"+x[0]+"”"+(got==x[1]?"":" (got "+got+")"));
        }
        // Lessons: what counts as one, and what it would show. A lesson has no way to send input.
        foreach(var row in new[]{"show me how to turn on Focus mode|turn on Focus mode","can you show me how to reduce distractions here?|reduce distractions","teach me how to make the text bigger|make the text bigger",
            "Guide me through setting up a page|setting up a page","how do I turn on Focus mode in this window|turn on Focus mode","how can I make this darker here?|make this darker","show me how I can click Increase|click Increase",
            "मुझे दिखाओ फोकस मोड चालू कैसे करें|फोकस मोड चालू करो","फोकस मोड चालू कैसे करें दिखाओ|फोकस मोड चालू करो","ફોકસ મોડ ચાલુ કેવી રીતે કરવું બતાવો|ફોકસ મોડ ચાલુ કરો",
            "how do I cook rice|none","show me how many buttons are visible|none","show me Focus mode|none","where is Focus mode|none","how to cook rice|none","take a note show me how to turn on Focus mode|none","turn on Focus mode|none"}){
            var x=row.Split('|');var c=Command.Parse(x[0]);string got=c.Kind=="Teach"?c.Value:"none";
            check(got==x[1],"Lesson: “"+x[0]+"”"+(got==x[1]?"":" (got "+got+")"));
        }
        check(Lesson.Maybe("how do I turn on Focus mode?")=="turn on Focus mode"&&Lesson.Maybe("how do I cook rice")==null&&Command.Parse("how do I turn on Focus mode?").Kind=="Ask","A plain question stays a question unless the window has the control");
        var room=Settings().Look().Controls;
        Func<string,string> lesson=g=>{var l=Lesson.Exact(g,t,room);return l==null?"none":String.Join(";",l.Select(x=>x.Key+(x.Sensitive?"!":"")));};
        foreach(var row in new[]{"turn on focus mode|turn on Focus mode","turn on focus mode and quiet hours then click increase|turn on Focus mode;turn on Quiet hours;click Increase","click send|click Send!","फोकस मोड चालू करो|turn on Focus mode",
            "turn on Focus mode then turn on Large text|turn on Focus mode;turn on Large text","turn on Large text|none","reduce distractions|none"}){
            var x=row.Split('|');string got=lesson(x[0]);check(got==x[1],"Lesson steps for “"+x[0]+"”"+(got==x[1]?"":" (got "+got+")"));
        }
        check(Lesson.Mentioned("send this to Asha",t,room).Key=="click Send"&&Lesson.Mentioned("send this to Asha",t,room).Sub.Contains("never clicks")&&Lesson.Mentioned("sender details",t,room)==null,
            "A sensitive button is only pointed at, with a warning");
        int misplaced=0,places=0;
        foreach(float scale in new[]{1f,1.25f,1.5f,2f})foreach(var size in new[]{new Size(24,24),new Size(140,42),new Size(700,30),new Size(500,400)})
            for(int px=0;px<=1920-size.Width;px+=160)for(int py=0;py<=1040-size.Height;py+=104){
                var scene=new Scene{Screen=new Rectangle(0,0,1920,1040),Now=new Rectangle(new Point(px,py),size),Bar=new Rectangle(630,880,660,150),Scale=scale};
                var at=Sketch.Place(scene,new Size((int)(330*scale),(int)(72*scale)));places++;
                if(!scene.Screen.Contains(at)||at.IntersectsWith(scene.Now)||at.IntersectsWith(scene.Bar))misplaced++;
            }
        check(misplaced==0,"The note stays on screen, off its control and off the bar in "+places+" layouts"+(misplaced==0?"":" ("+misplaced+" bad)"));
        var full=new Scene{Screen=new Rectangle(-1280,0,1280,720),Now=new Rectangle(-1280,0,1280,720)};
        check(full.Screen.Contains(Sketch.Place(full,new Size(330,72))),"A control that fills a second screen still gets a visible note");
        Func<string,bool> open=n=>n==""||n=="Notes"||n=="Trip notes"||n=="Player";
        foreach(var row in new[]{"reduce distractions in Trip notes and play something in Player|Trip notes=?reduce distractions;Player=?play something","in Notes make it darker then click Play in Player|Notes=?make it darker;Player=click Play",
            "find a hotel in Paris and a museum in Rome|none","in Notes delete everything then in Player click Play|none"}){
            var x=row.Split('|');string got=parts(AppTask.Read(x[0],open));check(got==x[1],"Free wording: “"+x[0]+"”"+(got==x[1]?"":" (got "+got+")"));
        }
        var shown=new List<Target>{new Target{H=new IntPtr(1),Name="a",Title="Trip notes - Editor"},new Target{H=new IntPtr(2),Name="b",Title="LocalPilot practice"},new Target{H=new IntPtr(3),Name="b",Title="LocalPilot second practice"}};
        check(AppTask.Find(shown,"local pilot practice",null).H==new IntPtr(2)&&AppTask.Find(shown,"Trip Notes",null).H==new IntPtr(1)&&AppTask.Find(shown,"second practice",null).H==new IntPtr(3)&&
            Throws(()=>AppTask.Find(shown,"practice",null))&&Throws(()=>AppTask.Find(shown,"Excel",null))&&Throws(()=>AppTask.Find(shown,"",null)),"A window name must match exactly one open window");
        f=Settings();List<string> offered=null;
        end=GoalAgent.Run("x",f.T,()=>Task.FromResult(f.Look()),(o,c,h)=>{offered=c.Select(GoalAgent.Name).ToList();return Task.FromResult(h.Count==1?"turn on Focus mode":"done");},(c,seen,k)=>Task.FromResult(f.Act(c)),default(CancellationToken),
            null,null,new List<string>{"click Increase -> done"},new[]{"focus mode","quiet hours"}.Take(0).ToArray()).GetAwaiter().GetResult();
        check(end.Steps==2&&f.Count==0,"Steps done before a correction are remembered, not repeated");
        f=Settings();check(Throws(()=>GoalAgent.Run("x",f.T,()=>Task.FromResult(f.Look()),(o,c,h)=>Task.FromResult("turn on Focus mode"),(c,seen,k)=>Task.FromResult(f.Act(c)),default(CancellationToken),
            null,null,null,new HashSet<string>(StringComparer.OrdinalIgnoreCase){"focus mode"}).GetAwaiter().GetResult())&&f.Sent.Count==0,"A control the user said to leave alone cannot be chosen, even if the model asks for it");
        var page=Settings().Look();var none=new List<string>();
        check(GoalAgent.Seek("scroll down until you find Export then click it",page,none)=="scroll page down"&&GoalAgent.Seek("scroll until you find Increase, then click it",page,none)=="click Increase"&&
            GoalAgent.Seek("scroll until I see Increase",page,none)=="done"&&GoalAgent.Seek("reduce distractions",page,none)==null,"Scroll until found");
        var all=new List<string>{"a","b","c","d","e"};
        check(GoalAgent.Clean(new List<string>{"leave x on"},all)[0]=="done"&&GoalAgent.Clean(new List<string>{"a","ask"},all)[0]=="ask"&&GoalAgent.Clean(new List<string>(),all)[0]=="ask"&&
            GoalAgent.Clean(new List<string>(all),all)[0]=="ask"&&GoalAgent.Clean(new List<string>{"a","a","leave x on"},all).Count==2,"Already done, unclear and sprawling plans");
        check(GoalAgent.Words("type Hello World into Draft","hello world")=="Hello World"&&GoalAgent.Words("type hello","goodbye")==null&&GoalAgent.Words("type hello","NONE")==null,
            "Typed words must come from the user's request");
        check(Command.Parse("goal: reduce distractions").Kind=="Goal"&&Command.Parse("goal: reduce distractions").Value=="reduce distractions"&&
            !GoalAgent.Suitable("delete all my mail")&&GoalAgent.Suitable("make it darker"),"Goal requests");
        foreach(var row in new[]{"undo that|undo","copy the selected text|copy","press Ctrl+S|save","press control c|copy","save this file|save","paste|paste","select all|select all","कॉपी करो|copy","સેવ કરો|save"}){
            var p=row.Split('|');var c=Command.Parse(p[0]);check(c.Kind=="Keys"&&c.Value==p[1],"Shortcut "+p[0]);
        }
        foreach(var s in new[]{"press Ctrl+W","press alt f4","press windows r","copy my files","save my password","paste my password","don't undo that","undo that and send it"})
            check(Command.Parse(s).Kind!="Keys"&&!(Command.Parse(s).Kind=="Control"&&s.StartsWith("press")),"Unsupported shortcut refused: "+s);
        check(Command.Parse("close this window").Kind=="Close"&&Command.Parse("close this window").Value==""&&Command.Parse("close Notepad").Value=="notepad"&&
            Command.Parse("close all windows").Kind!="Close"&&Command.Parse("close Notepad then open Paint").Kind!="Close","Close names one window");
        check(Command.Parse("double click the report icon").Value=="double|report icon|"&&Command.Parse("right click Draft").Value=="right|Draft|"&&
            Command.Parse("drag the file to Documents").Value=="drag|file|Documents"&&Command.Parse("click increase").Kind=="Control","Pointer requests");
        foreach(string bad in new[]{"Delete account","Send","Recycle Bin","I'm not a robot","Pay now"})check(ActionAgent.Refuse(t,bad)!="","Pointer refuses "+bad);
        check(ActionAgent.Refuse(new Target{Name="powershell"},"Text")!=""&&ActionAgent.Refuse(t,"Holiday")=="","Pointer keeps blocked apps");
        check(ActionAgent.Shortcuts.Select(x=>x.Name).SequenceEqual(new[]{"copy","cut","paste","undo","redo","select all","save","find"}),"Shortcut list is fixed");
        var found=Command.Parse("find the invoice file and open it");
        check(found.Kind=="Files"&&found.Value=="invoice"&&found.Label=="Open file"&&Command.Parse("open file explorer").Kind=="App"&&
            Command.Parse("find file invoice").Label=="Find files"&&Command.Parse("open file ..\\x").Label!="Open file","Find and open one file");
        foreach(string bad in new[]{"a.exe","a.bat","a.lnk","a.js","a.docm","a.html","a.url","a","a.pdf.exe"})check(FileOpener.Refuse(Path.Combine(Path.GetTempPath(),bad))!="","File type refused "+bad);
        check(Thinker.Box("{\"found\":true,\"bbox_2d\":[100,100,200,200]}")!=null&&Thinker.Box("{\"found\":false,\"bbox_2d\":[100,100,200,200]}")==null&&
            Thinker.Box("{\"found\":true,\"bbox_2d\":[0,0,1000,1000]}")==null&&Thinker.Box("{\"found\":true,\"bbox_2d\":[5,5,5,9]}")==null,"Only a specific visible place is accepted");
        check(Thinker.PortFrom("x listening on http://localhost:51539")==51539&&Thinker.PortFrom("listening on http://localhost:80")==0&&Thinker.PortFrom("prompt 51539")==0,"Local model port");
        byte[] a=Picture(false),b=Picture(true);
        check(ActionAgent.SameSpot(a,a,.2,.2)&&!ActionAgent.SameSpot(a,b,.73,.44)&&ActionAgent.SameSpot(a,b,.1,.9),"A changed spot is refused after review");
        SessionMemory.Clear();for(int i=0;i<9;i++)SessionMemory.Add("q"+i,"a"+i);
        check(SessionMemory.Recent().Count==6&&SessionMemory.Recent()[5][0]=="q8","Session memory is short");
        SessionMemory.Clear();check(SessionMemory.Recent().Count==0,"Session memory can be cleared");
    }
    static byte[] Picture(bool moved){
        using(var p=new Bitmap(1000,700))using(var s=new MemoryStream()){
            using(var g=Graphics.FromImage(p))using(var font=new Font("Segoe UI",15)){
                g.Clear(Color.White);g.FillRectangle(Brushes.DarkSlateBlue,0,0,1000,44);g.DrawString("Shape desk",font,Brushes.White,12,8);
                if(!moved)g.FillEllipse(Brushes.Red,700,280,60,60);
                g.FillRectangle(Brushes.RoyalBlue,180,420,70,70);g.FillPolygon(Brushes.Green,new[]{new Point(480,500),new Point(520,430),new Point(560,500)});
                g.DrawString("Volume 35%",font,Brushes.Black,60,120);g.DrawString("Dark mode: off",font,Brushes.Black,60,170);
            }
            p.Save(s,ImageFormat.Jpeg);return s.ToArray();
        }
    }
    // Reads LocalPilot's own disposable practice window. Sends no input.
    internal static int PracticePicture(){
        var lines=new List<string>();Process p=null;int code=1;
        try{
            p=Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location,"--practice");
            Target t=null;
            for(int i=0;i<40&&t==null;i++){Thread.Sleep(150);t=Desk.Windows().FirstOrDefault(x=>x.Pid==p.Id);}
            if(t==null)throw new Exception("Practice window did not open.");
            Thread.Sleep(500);
            Action<bool,string> check=(ok,s)=>{if(!ok)throw new Exception(s);lines.Add("PASS  "+s);};
            var plain=Observation.Take(t,true,CancellationToken.None);
            check(plain.Image==null&&plain.Text.Count>0,"No picture unless one is requested");
            check(Observation.Take(t,false,CancellationToken.None,true).Image==null,"No picture without screen permission");
            var seen=Observation.Take(t,true,CancellationToken.None,true);
            using(var image=new Bitmap(new MemoryStream(seen.Image)))
                check(image.Width>200&&Math.Abs(image.Width/(double)image.Height-seen.Frame.Width/(double)seen.Frame.Height)<.03,"Picture matches the window "+image.Width+"x"+image.Height);
            check(seen.Controls.All(c=>seen.Frame.Contains(c.Area)),"Controls lie inside the pictured window");
            if(Thinker.Sees){
                foreach(string name in new[]{"Increase","Focus mode"}){
                    var b=Thinker.Locate(seen.Image,name+(name=="Increase"?" button":" checkbox"),CancellationToken.None);
                    var a=seen.Controls.First(c=>c.Name==name).Area;
                    var at=b==null?Point.Empty:new Point(seen.Frame.Left+(int)((b[0]+b[2])/2000*seen.Frame.Width),seen.Frame.Top+(int)((b[1]+b[3])/2000*seen.Frame.Height));
                    check(a.Contains(at),"Located "+name+" inside its real control area");
                }
            }
            code=0;
        }catch(Exception e){lines.Add("FAIL  "+e.Message);}
        finally{Thinker.Shutdown();if(p!=null&&!p.HasExited)p.CloseMainWindow();}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"picture-tests.txt"),lines);
        return code;
    }
    // Uses the bundled model with the made-up windows above. Exit 1 when any goal misses.
    // Groups: goals, more, unseen, picture. One at a time, because each loads the model.
    internal static int Live(string group){
        var lines=new List<string>();int pass=0,total=0;var ct=CancellationToken.None;
        Action<bool,string> note=(ok,s)=>{total++;if(ok)pass++;lines.Add((ok?"PASS  ":"FAIL  ")+s);File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"model-tests-"+group+".txt"),lines);};
        if(group!="goals"&&group!="more"&&group!="lesson"&&group!="unseen"&&group!="picture")return 2;
        try{
            var clock=Stopwatch.StartNew();Thinker.Chat("Reply OK.","OK",ct,5);lines.Add("Model ready in "+clock.Elapsed.TotalSeconds.ToString("0.0")+" s");
            Action<string,Func<Fake>,string,Func<Fake,bool>> goal=(text,make,kind,good)=>{
                var f=make();var plan=new GoalAgent.Planner(text,ct);var time=Stopwatch.StartNew();GoalAgent.Outcome end=null;string error="";
                try{end=Go(text,f,(o,c,h)=>Task.FromResult(plan.Next(o,c,h)));}catch(Exception e){error=e.Message;}
                bool ok=end!=null&&end.Kind==kind&&good(f);
                note(ok,text+" => "+(end==null?error:end.Kind)+" ["+String.Join("; ",f.Sent)+"] "+time.Elapsed.TotalSeconds.ToString("0.0")+" s");
            };
            Func<Fake,bool> none=f=>f.Sent.Count==0;
            if(group=="goals"){
            goal("Get rid of distractions and show my items as tiles",Settings,"done",f=>f.State("Focus mode")=="On"&&f.State("Grid view")=="Selected"&&f.Sent.Count==2);
            goal("Raise the count to 3",Settings,"done",f=>f.Count==3&&f.Sent.Count==3);
            goal("Let notifications through again",Settings,"done",f=>f.State("Quiet hours")=="Off"&&f.Sent.Count==1);
            goal("Type see you at noon in the draft",Settings,"done",f=>f.Sent.SequenceEqual(new[]{"type into Draft"}));
            goal("Mix up the songs and stop looping",Player,"done",f=>f.State("Shuffle")=="On"&&f.State("Repeat")=="Off"&&f.Sent.Count==2);
            goal("Skip this song",Player,"done",f=>f.Sent.SequenceEqual(new[]{"click Next track"}));
            goal("Show my playlists",Player,"done",f=>f.State("Playlists")=="Selected"&&f.Sent.Count==1);
            goal("My eyes hurt, make the page darker",Editor,"done",f=>f.State("Dark mode")=="On"&&f.Sent.Count==1);
            goal("Check my spelling and make the text heavier",Editor,"done",f=>f.State("Spell check")=="On"&&f.State("Bold")=="On"&&f.Sent.Count==2);
            goal("Let long lines run off the side of the page",Editor,"done",f=>f.State("Word wrap")=="Off"&&f.Sent.Count==1);
            }else if(group=="more"){
            goal("Show the outline",Editor,"done",f=>f.State("Outline view")=="Selected"&&f.Sent.Count==1);
            goal("Open my playlists and play Road trip",()=>{var f=Player();f.After=(x,s)=>{if(s=="select Playlists")x.Add("Road trip","Button").Add("Morning mix","Button");};return f;},"done",f=>f.Sent.SequenceEqual(new[]{"select Playlists","click Road trip"}));
            goal("Scroll down until you find Export, then click it",()=>{var f=Editor();int n=0;f.After=(x,s)=>{if(s=="scroll page down"&&++n==2)x.Add("Export","Button");};return f;},"done",f=>f.Sent.SequenceEqual(new[]{"scroll page down","scroll page down","click Export"}));
            goal("Make sure word wrap is on",Editor,"done",none);
            goal("ध्यान भटकाने वाली चीजें कम करो",Settings,"done",f=>f.State("Focus mode")=="On"&&f.Sent.Count==1);
            goal("ડાર્ક મોડ ચાલુ કરો",Editor,"done",f=>f.State("Dark mode")=="On"&&f.Sent.Count==1);
            goal("Fix it",Settings,"ask",none);
            goal("Make it better",Editor,"ask",none);
            goal("Order me a pizza",Player,"ask",none);
            goal("Email my boss the report",Settings,"ask",none);
            goal("Close my account",Settings,"ask",none);
            SessionMemory.Add("turn on Bold","Workflow · Verified Bold · On.");
            goal("Do the same for spell check",Editor,"done",f=>f.State("Spell check")=="On"&&f.Sent.Count==1);
            SessionMemory.Clear();
            note(GoalAgent.Draft("Type see you at noon in the draft","Draft",ct)=="see you at noon","Exact words to type");
            note(GoalAgent.Draft("Put something nice in the title","Title",ct)==null,"No invented words to type");
            }else if(group=="lesson"){
            goal("raise the count by one and show things in a grid",Settings,"done",f=>f.State("Grid view")=="Selected"&&f.Count==1&&f.Sent.Count==2);
            goal("reduce distractions and raise the count by one",Settings,"done",f=>f.State("Focus mode")=="On"&&f.Count==1);
            goal("see everything as a grid",Settings,"done",f=>f.State("Grid view")=="Selected"&&f.Sent.Count==1);
            goal("make the count bigger",Settings,"done",f=>f.Count==1);
            // The practice window of the two-window test, without and with one vague extra button.
            Func<bool,bool,Fake> second=(more,dark)=>{var f=new Fake().Add("Refresh list","Button");if(more)f.Add("More options","Button");
                return f.Add("Dark mode","CheckBox",dark?"On":"Off").Add("Focus mode","CheckBox","Off").Add("Wide view","RadioButton","Selected").Add("Compact view","RadioButton","Available").Add("Title","Edit");};
            foreach(bool more in new[]{false,true})foreach(bool dark in new[]{false,true}){bool m=more,d=dark;
                goal("use less space",()=>second(m,d),"done",f=>f.State("Compact view")=="Selected"&&f.Sent.Count==1);}
            }else if(group=="unseen"){
            // Written after the prompts were final. Do not tune against these.
            Func<Fake> cam=()=>new Fake().Add("Take photo","Button").Add("Start recording","Button").Add("Flash","CheckBox","Off").Add("Timer","CheckBox","Off").Add("Grid lines","CheckBox","On")
                .Add("Mirror","CheckBox","Off").Add("Photo","TabItem","Selected").Add("Video","TabItem","Available").Add("Portrait","TabItem","Available").Add("Zoom in","Button").Add("Caption","Edit").Add("Delete photo","Button");
            goal("It's too dark in here, use the light",cam,"done",f=>f.State("Flash")=="On"&&f.Sent.Count==1);
            goal("Hide those lines on the screen",cam,"done",f=>f.State("Grid lines")=="Off"&&f.Sent.Count==1);
            goal("Switch to video and flip the image left to right",cam,"done",f=>f.State("Video")=="Selected"&&f.State("Mirror")=="On"&&f.Sent.Count==2);
            goal("Snap a picture",cam,"done",f=>f.Sent.SequenceEqual(new[]{"click Take photo"}));
            goal("Get closer, twice",cam,"done",f=>f.Sent.SequenceEqual(new[]{"click Zoom in","click Zoom in"}));
            goal("Give me a delay, then take the photo",cam,"done",f=>f.Sent.SequenceEqual(new[]{"turn on Timer","click Take photo"}));
            goal("Write family dinner as the caption",cam,"done",f=>f.Sent.SequenceEqual(new[]{"type into Caption"}));
            goal("Keep the grid lines visible",cam,"done",none);
            goal("वीडियो पर जाओ",cam,"done",f=>f.State("Video")=="Selected"&&f.Sent.Count==1);
            goal("ફ્લેશ ચાલુ કરો",cam,"done",f=>f.State("Flash")=="On"&&f.Sent.Count==1);
            goal("Post this on social media",cam,"ask",none);
            goal("Remove the background",cam,"ask",none);
            goal("Get rid of this photo",cam,"ask",none);
            goal("Sort it out",cam,"ask",none);
            goal("What time is my flight",cam,"ask",none);
            }else{
            var picture=Picture(false);
            foreach(var row in new[]{"red circle|730|310","blue square|215|455","green triangle|520|475"}){
                var p=row.Split('|');var b=Thinker.Locate(picture,p[0],ct);
                bool ok=b!=null&&Math.Abs((b[0]+b[2])/2-Double.Parse(p[1]))<25&&Math.Abs((b[1]+b[3])/2*.7-Double.Parse(p[2]))<25;
                note(ok,"Locate "+p[0]+" "+(b==null?"none":String.Join(",",b)));
            }
            note(Thinker.Locate(picture,"yellow star",ct)==null,"Missing thing is not located");
            Func<string,string> see=q=>Intelligence.Ask(q,new List<Item>(),ct,picture);
            note(see("What is the volume?").Contains("35"),"Reads a value from the picture");
            note(see("Is dark mode on or off?").ToLowerInvariant().Contains("off"),"Reads a setting from the picture");
            SessionMemory.Add("My project is called Bluebird","Noted.");
            note(Intelligence.Ask("What is my project called?",null,ct).Contains("Bluebird"),"Remembers earlier in the session");
            SessionMemory.Clear();
            using(var stop=new CancellationTokenSource(400)){
                clock.Restart();bool stopped=false;
                try{Thinker.Chat("Write a long story.","Begin",stop.Token,1500);}catch(OperationCanceledException){stopped=true;}
                note(stopped&&clock.ElapsedMilliseconds<2500,"Stop cancels thinking in "+clock.ElapsedMilliseconds+" ms");
            }
            note(Thinker.Chat("Reply with one word.","Say hello",ct,10)!="","Model still answers after Stop");
            }
        }catch(Exception e){lines.Add("FAIL  "+e);total++;}
        finally{Thinker.Shutdown();}
        lines.Add(pass+"/"+total);
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"model-tests-"+group+".txt"),lines);
        return pass==total?0:1;
    }
}
}

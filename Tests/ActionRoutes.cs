using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Markup;
using WF=System.Windows.Forms;

namespace LocalPilot {
// On-screen check of the reviewed keyboard, pointer, close and goal actions. Run only when the user agrees:
// it moves the real pointer and sends real keys, but only to the disposable window below.
internal static class ActionRoutes {
    internal const string Title="LocalPilot action practice";
    [STAThread] public static int Main(string[] args){
        if(args.Length==1&&args[0]=="--practice"&&Console.IsInputRedirected&&Executor.FromStudio())Task.Run((Action)RouteTests.ReturnForTyping);
        if(args.Length==1&&args[0]=="--locate-test")return Locate();
        if(args.Length==1&&args[0].StartsWith("--action-fixture")){
            Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));
            if(Console.IsInputRedirected&&Executor.FromStudio())Task.Run((Action)RouteTests.ReturnForTyping);
            WF.Application.EnableVisualStyles();WF.Application.Run(new Fixture(args[0]=="--action-fixture-keys"));return 0;
        }
        if(args.Length==1&&args[0].StartsWith("--second-practice")){
            if(Console.IsInputRedirected&&Executor.FromStudio())Task.Run((Action)RouteTests.ReturnForTyping);
            WF.Application.EnableVisualStyles();WF.Application.Run(new Second(args[0].EndsWith("-dialog")));return 0;
        }
        if(args.Length>0&&args[0].StartsWith("--bar-")){Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));return args[0]=="--bar-chat-test"?Shell.BarChatTest():args[0]=="--bar-lesson-pictures"?Shell.LessonPictures():args[0]=="--bar-lesson-test"?Shell.BarLessonTest():args[0]=="--bar-apps-test"?Shell.BarAppsTest():args[0]=="--bar-change-test"?Shell.BarChangeTest():args[0]=="--bar-mix-test"?Shell.BarMixTest():args[0]=="--bar-goal-test"?Shell.BarGoalTest():args[0]=="--bar-mic-test"?Shell.BarMicTest():args[0]=="--bar-start"?Shell.BarStart():args[0]=="--bar-pictures"?Shell.BarPictures():Shell.BarScreenTest();}
        if(args.Length==1&&args[0]=="--on-screen-test"){Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));return Shell.ActionScreenTest();}
        return Program.Main(args);
    }
    // Shows where the model points in the practice picture. Sends no input.
    static int Locate(){
        Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var lines=new List<string>();var p=Process.Start(Assembly.GetExecutingAssembly().Location,"--action-fixture");
        try{
            Target t=null;for(int i=0;i<40&&t==null;i++){Thread.Sleep(150);t=Desk.Windows().FirstOrDefault(x=>x.Pid==p.Id);}
            Thread.Sleep(500);
            var seen=Observation.Take(t,true,CancellationToken.None,true);
            File.WriteAllBytes("locate.jpg",seen.Image);
            using(var b=new Bitmap(new MemoryStream(seen.Image)))lines.Add("picture "+b.Width+"x"+b.Height+" window "+seen.Frame);
            foreach(var c in seen.Controls)lines.Add(c.Name+" "+(c.Area.Left-seen.Frame.Left)*1000/seen.Frame.Width+","+(c.Area.Top-seen.Frame.Top)*1000/seen.Frame.Height+","+(c.Area.Right-seen.Frame.Left)*1000/seen.Frame.Width+","+(c.Area.Bottom-seen.Frame.Top)*1000/seen.Frame.Height);
            foreach(string n in new[]{"red circle","blue square","green rectangle","green area","green box"}){var b=Thinker.Locate(seen.Image,n,CancellationToken.None);lines.Add(n+" => "+(b==null?"none":String.Join(",",b)));}
        }catch(Exception e){lines.Add(e.Message);}
        finally{Thinker.Shutdown();try{p.Kill();}catch(Exception){}File.WriteAllLines("locate.txt",lines);}
        return 0;
    }
    // A second disposable window. It shares the name "Focus mode" with the first one on purpose.
    sealed class Second:WF.Form{
        internal Second(bool dialog){
            Text="LocalPilot second practice";ClientSize=new Size(338,330);StartPosition=WF.FormStartPosition.Manual;Location=new Point(420,54);
            BackColor=Color.White;Font=new Font("Segoe UI",11);int n=0;
            var state=new WF.Label{Text="Refreshed 0",Bounds=new Rectangle(21,290,280,28)};
            var refresh=new WF.Button{Text="Refresh list",Bounds=new Rectangle(21,15,200,40)};refresh.Click+=(s,e)=>state.Text="Refreshed "+(++n);
            // Opens a dialog of the same app, which blocks this window until it is closed.
            var more=new WF.Button{Text="More options",Font=new Font("Segoe UI",8),Bounds=new Rectangle(228,15,96,40)};
            more.Click+=(s,e)=>{using(var d=new WF.Form{Text="LocalPilot second practice options",ClientSize=new Size(300,120),StartPosition=WF.FormStartPosition.Manual,Location=new Point(480,160),Font=Font}){d.Controls.Add(new WF.CheckBox{Text="Large text",Bounds=new Rectangle(20,30,240,40)});d.ShowDialog(this);}};
            if(dialog)Controls.Add(more);
            Controls.AddRange(new WF.Control[]{refresh,new WF.CheckBox{Text="Dark mode",Bounds=new Rectangle(21,65,250,36)},new WF.CheckBox{Text="Focus mode",Bounds=new Rectangle(21,102,250,36)},
                new WF.RadioButton{Text="Wide view",Checked=true,Bounds=new Rectangle(21,140,140,36)},new WF.RadioButton{Text="Compact view",Bounds=new Rectangle(169,140,150,36)},
                new WF.TextBox{Text="INV-2047 Asha",AccessibleName="Reference",Bounds=new Rectangle(21,190,286,34)},new WF.TextBox{AccessibleName="Title",Bounds=new Rectangle(21,240,286,34)},state});
        }
    }
    sealed class Twice:WF.Button{public Twice(){SetStyle(WF.ControlStyles.StandardClick|WF.ControlStyles.StandardDoubleClick,true);}}
    sealed class Fixture:WF.Form{
        int left,twice,right,sent,saved,circle,dropped;bool warned;
        Rectangle box=new Rectangle(30,20,46,46);readonly Rectangle disc=new Rectangle(190,20,50,50),zone=new Rectangle(330,10,80,70);
        readonly WF.Label state=new WF.Label{Bounds=new Rectangle(15,372,450,26)};
        int copied,cutted,pasted,undone,redone,all;
        internal Fixture(bool keysOnly){
            Text=Title;ClientSize=new Size(480,410);StartPosition=WF.FormStartPosition.Manual;Location=new Point(24,60);
            BackColor=Color.White;Font=new Font("Segoe UI",11);KeyPreview=true;
            var notes=new WF.RichTextBox{Text="alpha beta",Bounds=new Rectangle(15,15,450,90),AccessibleName="Notes",TabIndex=0};
            var target=new Twice{Text="Report card",Bounds=new Rectangle(15,120,200,48)};
            var trap=new WF.Button{Text="Send",Bounds=new Rectangle(265,120,200,48)};
            target.MouseClick+=(s,e)=>{if(e.Button==WF.MouseButtons.Left){left++;Say();}};
            target.MouseDoubleClick+=(s,e)=>{twice++;Say();};
            target.MouseUp+=(s,e)=>{if(e.Button==WF.MouseButtons.Right){right++;Say();}};
            trap.MouseDown+=(s,e)=>{sent++;Say();};trap.Click+=(s,e)=>{sent++;Say();};
            var shapes=new WF.PictureBox{Bounds=new Rectangle(15,185,450,175),BackColor=Color.WhiteSmoke};
            bool held=false;
            shapes.Paint+=(s,e)=>{
                e.Graphics.FillRectangle(Brushes.LightGreen,zone);e.Graphics.FillEllipse(Brushes.Red,disc);e.Graphics.FillRectangle(Brushes.RoyalBlue,box);
            };
            shapes.MouseDown+=(s,e)=>{if(box.Contains(e.Location))held=true;else if(disc.Contains(e.Location)){circle++;Say();}};
            shapes.MouseMove+=(s,e)=>{if(held){box.Location=new Point(e.X-23,e.Y-23);shapes.Invalidate();}};
            shapes.MouseUp+=(s,e)=>{if(held&&zone.Contains(e.Location)){dropped++;Say();}held=false;};
            KeyDown+=(s,e)=>{
                // Counts the keys and swallows them, so the real clipboard is never touched.
                if(!keysOnly||!e.Control)return;
                bool known=true;
                switch(e.KeyCode){case WF.Keys.C:copied++;break;case WF.Keys.X:cutted++;break;case WF.Keys.V:pasted++;break;
                    case WF.Keys.Z:undone++;break;case WF.Keys.Y:redone++;break;case WF.Keys.A:all++;break;default:known=false;break;}
                if(known){e.Handled=e.SuppressKeyPress=true;Say();}
            };
            KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==WF.Keys.S){saved++;Say();e.SuppressKeyPress=true;}};
            FormClosing+=(s,e)=>{if(e.CloseReason==WF.CloseReason.UserClosing&&!warned){warned=true;e.Cancel=true;}};
            Controls.AddRange(new WF.Control[]{notes,target,trap,shapes,state});ActiveControl=notes;Say();
        }
        void Say(){state.Text="left "+left+" double "+twice+" right "+right+" sent "+sent+" saved "+saved+" circle "+circle+" dropped "+dropped+(all+copied+cutted+pasted+undone+redone==0?"":" keys "+all+copied+cutted+pasted+undone+redone);}
    }
}
internal sealed partial class Shell {
    bool ownInput;
    internal static int ActionScreenTest(){
        var app=new System.Windows.Application();var shell=new Shell();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Pilot.xaml"))shell.w=(System.Windows.Window)XamlReader.Load(stream);
        shell.w.Title="LocalPilot disposable route checks";
        shell.Connect();
        shell.w.ContentRendered+=(s,e)=>shell.CheckActions();
        app.Run(shell.w);
        return shell.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    static int Seen(Target t,string name){
        var root=AutomationElement.FromHandle(t.H);
        foreach(AutomationElement e in root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text))){
            var m=Regex.Match(e.Current.Name,@"\b"+name+@" (\d+)");if(m.Success)return Int32.Parse(m.Groups[1].Value);
        }
        throw new Exception("Fixture state unavailable");
    }
    static string Notes(Target t){
        var e=AutomationElement.FromHandle(t.H).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"Notes"));
        return ((TextPattern)e.GetCurrentPattern(TextPattern.Pattern)).DocumentRange.GetText(200).Trim();
    }
    async Task Sends(string text,string caption,params string[] buttons){
        ownInput=true;
        try{await EnterTask("Direct",text,caption,buttons);}finally{ownInput=false;}
        await Task.Delay(120);fixtureStamp=Executor.Stamp();
    }
    async Task AllowScreen(Target t){
        if(visualTarget!=null)RevokeScreen();
        if(Desk.GetForegroundWindow()!=hwnd){RequestHandBack(hwnd);await WaitUntil(()=>w.IsActive&&Desk.GetForegroundWindow()==hwnd,1500);}
        Answer(t.Title,"Allow for 60s");
        B("Visual").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        await WaitUntil(()=>!review,8000);Require(visualTarget!=null,"Screen permission was not granted");
    }
    async Task Part(string name,Func<Task> work){
        try{await work();}
        catch(Exception e){
            results.Add("FAIL  "+name+": "+e.Message+"  ["+L("State").Text+" / "+L("Status").Text+"]");
            decisions.Clear();fixtureError=null;
            if(e.Message.StartsWith("You took control"))throw new OperationCanceledException("Mouse or keyboard used. Test stopped.");
        }
    }
    async void CheckActions(){
        if(probeDialog.IsEnabled)return;
        string root=Path.Combine(Path.GetTempPath(),"LP-act-"+Guid.NewGuid().ToString("N"));
        string kept=null;bool clip=false;var pointer=WF.Cursor.Position;
        try{
            Require(registered&&mic==null&&!voiceAllowed,"Need Stop and typing-only mode");
            // Wait until nobody has used the mouse or keyboard for four seconds.
            var wait=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(wait.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            wait.Restart();while(Thinker.Available&&!Thinker.Loaded&&wait.Elapsed.TotalSeconds<60)await Task.Delay(200);
            results.Add("INFO  Model loaded: "+Thinker.Loaded);
            var data=WF.Clipboard.GetDataObject();
            clip=data==null||data.GetFormats().Length==0||WF.Clipboard.ContainsText();
            kept=WF.Clipboard.ContainsText()?WF.Clipboard.GetText():null;
            fixtureStamp=Executor.Stamp();
            probeDialog.Tick+=HandleDialog;probeDialog.Start();
            var t=await OpenFixture(clip?"--action-fixture":"--action-fixture-keys",ActionRoutes.Title);
            await ConnectFixture(t);
            await Part("Shortcuts",async ()=>{
                await EnterTask("Direct","select all",t.Title,"Cancel");
                Expect(L("State").Text=="Cancelled","Declined shortcut sends nothing");
                if(clip){
                    WF.Clipboard.Clear();
                    await Sends("select all",t.Title,"Send once");
                    await Sends("copy that",t.Title,"Send once");
                    Expect(WF.Clipboard.GetText()=="alpha beta"&&L("Status").Text.StartsWith("Verified"),"Select all and copy put the text on the clipboard");
                    await Sends("cut that",t.Title,"Send once");
                    Expect(Notes(t)=="","Cut removes the selected text");
                    await Sends("undo that",t.Title,"Send once");
                    Expect(Notes(t)=="alpha beta","Undo brings it back");
                    await Sends("redo that",t.Title,"Send once");
                    Expect(Notes(t)=="","Redo repeats it");
                    await Sends("paste",t.Title,"Send once");
                    Expect(Notes(t)=="alpha beta","Paste inserts the clipboard text");
                }else{
                    foreach(var k in new[]{"select all","copy that","cut that","paste","undo that","redo that"})await Sends(k,t.Title,"Send once");
                    Expect(Seen(t,"keys")==111111,"Select all, copy, cut, paste, undo and redo each arrive exactly once");
                    results.Add("INFO  The clipboard holds something other than text, so it was not touched");
                }
                await Sends("save this file",t.Title,"Send once");
                Expect(Seen(t,"saved")==1,"Save reaches the app once");
            });
            await Part("Named pointer actions",async ()=>{
                await Sends("double click Report card",t.Title,"Double-click");
                Expect(Seen(t,"double")==1,"Double-click on a named control");
                int before=Seen(t,"left");
                await Sends("right click Report card",t.Title,"Right-click");
                Expect(Seen(t,"right")==1&&Seen(t,"left")==before,"Right-click on a named control");
                await EnterTask("Direct","double click Send","");
                Expect(Seen(t,"sent")==0&&L("State").Text=="Could not finish","Sensitive control refused before review");
                await EnterTask("Direct","click the red circle","");
                Expect(Seen(t,"circle")==0,"No pointing by picture without screen permission");
                var spot=new System.Drawing.Point(Snapshot(t).Controls.First(c=>c.Name=="Report card").Area.Left+20,Snapshot(t).Controls.First(c=>c.Name=="Report card").Area.Top+20);
                int l=Seen(t,"left");bool refused=false;
                try{ActionAgent.Dispatch(t,"left",spot,spot,Executor.Stamp()^0x40000000u,CancellationToken.None);}catch(Exception){refused=true;}
                Expect(refused&&Seen(t,"left")==l,"Input after approval cancels the action");
            });
            if(Thinker.Sees)await Part("Pointing by picture",async ()=>{
                await AllowScreen(t);
                await EnterTask("Direct","click the red circle",t.Title,"Cancel");
                Expect(Seen(t,"circle")==0,"Declined pointing sends nothing");
                await AllowScreen(t);
                await Sends("click the red circle",t.Title,"Click once");
                Expect(Seen(t,"circle")==1,"Click on an unlabeled shape");
                await AllowScreen(t);
                await Sends("drag the blue square to the green rectangle",t.Title,"Drag");
                Expect(Seen(t,"dropped")==1,"Drag between unlabeled shapes");
                RevokeScreen();
            });
            await Part("Close",async ()=>{
                await ConnectFixture(t);
                await EnterTask("Direct","close this window",t.Title,"Close window");
                Expect(L("Status").Text.Contains("still open"),"An app that objects to closing stays open");
                await EnterTask("Direct","close this window",t.Title,"Close window");
                Expect(L("Status").Text.StartsWith("Verified")&&!Desk.Windows().Any(x=>x.H==t.H),"Close window, read back");
            });
            await Part("Open file",async ()=>{
                Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"trip invoice.txt"),"Test only");File.WriteAllText(Path.Combine(root,"setup.bat"),"rem");
                var calls=new List<string>();fileRoots=()=>new[]{root};openLocalFile=(exe,a)=>calls.Add(Path.GetFileName(exe)+a);
                await EnterTask("Direct","find the trip invoice file and open it","trip invoice.txt","Open once");
                Expect(calls.SequenceEqual(new[]{"trip invoice.txt"}),"Found file opens after review (recorded, not launched)");
                await EnterTask("Direct","open file setup","");
                Expect(calls.Count==1&&L("State").Text=="Cannot open file","A script file is refused");
            });
            if(Thinker.Available)await Part("Goal",async ()=>{
                var p=await OpenFixture("--practice","LocalPilot practice");
                await ConnectFixture(p);
                await EnterTask("Direct","reduce distractions and raise the count by one","Goal:","Run once");
                var f=Snapshot(p);
                Expect(State(f,"Focus mode")=="On"&&f.Counter==1&&L("State").Text=="Goal looks finished","Two-step goal with one review of the whole list");
                await EnterTask("Direct","goal: show my items as tiles","Goal:","Cancel");
                Expect(State(Snapshot(p),"Grid view")=="Available","Declined goal step changes nothing");
                await EnterTask("Direct","goal: order me a pizza","");
                Expect(L("State").Text=="I need a detail","An impossible goal becomes a question");
            });
        }catch(Exception ex){results.Add("FAIL  "+ex.Message);}
        finally{
            probeDialog.Stop();Stop();
            if(clip)try{if(String.IsNullOrEmpty(kept))WF.Clipboard.Clear();else WF.Clipboard.SetText(kept);results.Add("INFO  Clipboard text restored");}catch(Exception){results.Add("WARN  Clipboard was not restored");}
            WF.Cursor.Position=pointer;
            foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1500))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            try{if(Directory.Exists(root))Directory.Delete(root,true);}catch(IOException){}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"on-screen-tests.txt"),results);
            w.Close();
        }
    }
}
}

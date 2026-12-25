using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LocalPilot {
// Checks for the small bar. Pictures render off-screen. The screen test acts only on windows it opens itself.
internal sealed partial class Shell {
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    static Shell TestBar(){
        var shell=new Shell();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Pilot.xaml"))shell.w=(Window)XamlReader.Load(stream);
        shell.Connect();return shell;
    }
    void Picture(string name){
        BarState();w.UpdateLayout();
        int width=(int)Math.Ceiling(barView.ActualWidth*1.5),height=(int)Math.Ceiling(barView.ActualHeight*1.5);
        var bmp=new RenderTargetBitmap(width,height,144,144,PixelFormats.Pbgra32);bmp.Render(barView);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bar-"+name+".png")))enc.Save(f);
    }
    internal static int BarPictures(){
        var app=new Application();var s=TestBar();
        s.w.WindowStartupLocation=WindowStartupLocation.Manual;s.w.ShowActivated=false;
        s.EnterBar();s.w.Left=-9000;s.w.Top=0;
        s.w.ContentRendered+=async (o,e)=>{
            try{
                s.barPlaced=false;s.w.Left=-9000;s.follow.Stop();
                s.P<TextBlock>("AppName").Text="Trip notes - Notepad";
                s.Picture("1-empty");
                s.input.Text="reduce distractions and raise the count by one";s.busy=true;s.Status("Thinking about the next step","Goal · reduce distractions and raise the count by one");s.Picture("2-working");s.busy=false;
                s.input.Text="undo that";s.Status("Could not finish","The app is asking about unsaved work. Answer it there, then try again.");s.Picture("3-problem");
                s.QuietNote();s.Examples();s.L("QuickTitle").Text="Things to try";s.Picture("4-examples");
                s.BarAnswerCard("Focus mode is on. Quiet hours is off. List view is selected.");s.Picture("5-answer");
                s.Examples();s.phase=s.P<TextBlock>("Phase");s.caption=s.P<TextBlock>("Caption");s.phase.Text="Hearing you";s.caption.Text="open notepad and maximize it";
                s.Show("Hear",true);int i=0;foreach(Border b in s.P<StackPanel>("Levels").Children)b.Height=new[]{9,15,22,13,8}[i++];
                s.w.UpdateLayout();var keep=s.barView;int width=(int)(keep.ActualWidth*1.5),height=(int)(keep.ActualHeight*1.5);
                var bmp=new RenderTargetBitmap(width,height,144,144,PixelFormats.Pbgra32);bmp.Render(keep);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bar-6-listening.png")))enc.Save(f);
                var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
                t.Tick+=(a,b)=>{t.Stop();s.Picture("7-review");s.barAnswer(false);};t.Start();
                s.review=true;s.BarReview("notepad  /  Trip notes - Notepad\n\nSend “Undo” once?\n\nIt applies to whatever is selected or focused in that window.","Review shortcut","Send once",null,null);s.review=false;
                await Task.Delay(10);
            }catch(Exception x){File.WriteAllText("bar-error.txt",x.ToString());}
            s.w.Close();
        };
        app.Run(s.w);return File.Exists("bar-error.txt")?1:0;
    }
    // Real keys, sent only while the bar itself has focus.
    void Press(params byte[] keys){
        Require(Desk.GetForegroundWindow()==hwnd,"The bar does not have focus");
        foreach(var k in keys)keybd_event(k,0,0,UIntPtr.Zero);
        foreach(var k in keys.Reverse())keybd_event(k,0,2,UIntPtr.Zero);
    }
    async Task Until(Func<bool> ready,string what,int ms=8000){
        var clock=Stopwatch.StartNew();
        while(!ready()){Require(clock.ElapsedMilliseconds<ms,"Timed out: "+what+" ["+L("State").Text+" / "+L("Status").Text+"]");await Task.Delay(25);}
    }
    // The real global shortcut, pressed only while the bar or a practice window is in front.
    void ShortcutKeys(){
        var front=Desk.GetForegroundWindow();
        Require(directKey!="","No free shortcut");
        Target own=page==null?null:PageWindow(); // the pretend chat page this test opened itself
        Require(front==hwnd||own!=null&&own.H==front||children.Any(p=>!p.HasExited&&Desk.Windows().Any(x=>x.H==front&&x.Pid==p.Id)),"Another app is in front. Stopped.");
        byte key=(byte)directKey[directKey.Length-1];
        foreach(byte k in new byte[]{0x11,0x12,key})keybd_event(k,0,0,UIntPtr.Zero);
        foreach(byte k in new byte[]{key,0x12,0x11})keybd_event(k,0,2,UIntPtr.Zero);
    }
    async Task Hotkey(){
        if(Desk.GetForegroundWindow()==hwnd&&w.IsVisible)return;
        ShortcutKeys();await Until(()=>w.IsVisible&&Desk.GetForegroundWindow()==hwnd,"shortcut brings the bar",3000);await Task.Delay(150);
    }
    async Task Ask(string text,string expect,bool? approve){
        if(Desk.GetForegroundWindow()!=hwnd)await Hotkey();
        await Until(()=>w.IsVisible&&Desk.GetForegroundWindow()==hwnd,"bar focus",3000);
        input.Text=text;input.Focus();Press(0x0D);
        if(approve.HasValue){
            await Until(()=>barAnswer!=null,"review for "+text);await Task.Delay(120);
            var words=String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
            Require(words.Contains(expect)&&words.Contains(target.Title)&&children.Any(p=>p.Id==target.Pid),"Wrong review: "+words);
            if(Desk.GetForegroundWindow()!=hwnd)w.Activate();
            if(approve.Value)Press(0x11,0x0D);else Press(0x1B);
        }
        await Task.Delay(150);await Until(()=>!busy&&!review,"finish "+text,20000);await Task.Delay(120);
    }
    // The same startup steps as the app, without saved settings or a microphone.
    internal static int BarStart(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio bar start";
        s.TakeFront(Desk.GetForegroundWindow());s.EnterBar();s.w.ContentRendered+=s.FirstShown;
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1500)};
        t.Tick+=(a,b)=>{t.Stop();s.P<TextBlock>("AppName").Text="(name hidden)";s.P<Image>("AppIcon").Visibility=Visibility.Collapsed;
            s.Dispatcher2(()=>{
                Desk.Bounds r;Desk.GetWindowRect(s.hwnd,out r);
                using(var m=new System.Drawing.Bitmap(r.R-r.L,r.B-r.T)){using(var g=System.Drawing.Graphics.FromImage(m))g.CopyFromScreen(r.L,r.T,0,0,m.Size);m.Save("bar-real.png");}
                File.WriteAllText("bar-start.txt","tray "+(s.tray!=null&&s.tray.Visible)+", target chosen "+(s.target!=null)+", focus "+s.input.IsKeyboardFocused+", keys "+s.directKey+" / "+s.voiceHot+" / "+s.shortcut);
                s.LeaveBar();s.EnterBar();s.LeaveBar();File.AppendAllText("bar-start.txt",", full window "+(s.w.IsVisible&&!s.bar&&s.w.ActualWidth>900));s.w.Close();
            });};t.Start();
        return app.Run(s.w);
    }
    void Dispatcher2(Action a){w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,a);}
    internal static int BarScreenTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio bar test";
        s.EnterBar();
        s.w.ContentRendered+=(o,e)=>s.CheckBar();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    async void CheckBar(){
        if(children.Count>0)return;
        try{
            // Other open copies may hold the usual keys. The test then registers its own.
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered&&mic==null&&!voiceAllowed,"Need Stop and typing-only mode");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();HideBar();Expect(!w.IsVisible,"The bar hides and stays ready");
            fixtureStamp=Executor.Stamp();
            var a=await OpenFixture("--action-fixture-keys",ActionRoutes.Title);
            await Until(()=>Desk.GetForegroundWindow()==a.H,"practice window in front",4000);
            var speed=Stopwatch.StartNew();ShortcutKeys();
            await Until(()=>w.IsVisible&&Desk.GetForegroundWindow()==hwnd&&input.IsKeyboardFocused,"bar opens",3000);
            results.Add("INFO  Opened and ready to type in "+speed.ElapsedMilliseconds+" ms");
            Expect(Same(target,a),"The app in front is chosen automatically");
            await Ask("undo that","Undo",false);
            Expect(L("State").Text=="Cancelled","Esc declines inside the bar and nothing is sent");
            await Ask("undo that","Undo",true);
            Expect(Seen(a,"keys")==10,"Typed with Enter, approved with Ctrl+Enter, sent once");
            // Put the bar on top of the button that will be clicked.
            await Hotkey();
            await Until(()=>w.IsVisible&&Desk.GetForegroundWindow()==hwnd,"bar again",3000);
            var spot=Snapshot(a).Controls.First(c=>c.Name=="Report card").Area;
            var to=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(new Point(spot.Left,spot.Top));
            w.Left=barLeft=to.X-60;w.Top=to.Y-30;barBottom=w.Top+w.ActualHeight;
            await Ask("right click Report card","Right-click",true);
            Expect(Seen(a,"right")==1,"The bar steps aside when it covers the place to click");
            var b=await OpenFixture2("--practice","LocalPilot practice");
            await Until(()=>Same(target,b),"follows the window in front",4000);
            Expect(true,"Changing apps changes the target with no picking");
            await Ask("what is selected?","",null);
            Expect(P<UIElement>("Results").IsVisible&&Elements<TextBox>(C<StackPanel>("Cards")).Any(x=>x.Text.Contains("List view")),"Answers appear inside the bar");
            await Ask("click Increase","Increase",true);
            Expect(Snapshot(b).Counter==1&&L("Status").Text.Contains("Verified counter"),"A control is used and read back");
            // Synthetic speech. No microphone is opened.
            await Hotkey();
            simulating=true;voiceAllowed=true;input.Clear();BeginVoice(false);
            Require(mic!=null,"Speech did not start: "+L("Status").Text);
            var session=mic;await Until(()=>session.Loaded,"speech model",25000);
            Expect(P<UIElement>("Hear").IsVisible&&strip==null,"Listening shows in the bar with no extra window");
            await Task.Run(()=>VoiceActionTest.Feed(session,"turn on focus mode"));
            await Until(()=>barAnswer!=null,"review after speech",15000);await Task.Delay(150);
            Expect(mic==null&&Elements<TextBlock>(P<Border>("Review")).Any(x=>x.Text.Contains("Focus mode")),"A spoken task goes straight to review with no Enter");
            w.Activate();Press(0x11,0x0D);await Until(()=>!busy&&!review,"spoken task",15000);
            Expect(State(Snapshot(b),"Focus mode")=="On","The approved spoken task runs once and is read back");
            simulating=false;voiceAllowed=false;
            if(BarActive)Stop();HideBar();Require(!w.IsVisible,"Could not hide");
            using(var p=Process.Start(Assembly.GetExecutingAssembly().Location,"--summon")){
                await Until(()=>w.IsVisible,"second launch",5000);p.WaitForExit(3000);
                Expect(p.HasExited,"Opening it again shows the same bar, not a second copy");
            }
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            simulating=false;Stop();
            foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bar-tests.txt"),results);w.Close();
        }
    }
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,uint data,UIntPtr extra);
    [StructLayout(LayoutKind.Sequential)] struct Dot2{public int X,Y;}
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Dot2 p);
    // Clicks the text box of this test's own bar, only if nothing else is on top of it.
    void ClickOwnBar(){
        var at=input.PointToScreen(new Point(input.ActualWidth/2,input.ActualHeight/2));
        var d=new Dot2{X=(int)at.X,Y=(int)at.Y};
        var top=WindowFromPoint(d);
        using(var p=Process.GetProcessById(Desk.Windows(true).Where(x=>x.H==Desk.GetForegroundWindow()).Select(x=>x.Pid).DefaultIfEmpty(Process.GetCurrentProcess().Id).First()))results.Add("INFO  In front: "+p.ProcessName);
        Require(top==hwnd,"Something covers the test bar");
        var old=System.Windows.Forms.Cursor.Position;System.Windows.Forms.Cursor.Position=new System.Drawing.Point(d.X,d.Y);
        mouse_event(2,0,0,0,UIntPtr.Zero);mouse_event(4,0,0,0,UIntPtr.Zero);System.Windows.Forms.Cursor.Position=old;
    }
    static string Peek(object o){
        return String.Join(", ",o.GetType().GetFields(BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).Where(f=>f.FieldType.IsPrimitive||f.FieldType==typeof(string)).Select(f=>f.Name.Trim('<','>')+"="+f.GetValue(o)));
    }
    readonly Dictionary<string,byte[]> spokenAudio=new Dictionary<string,byte[]>();
    void TapMic(){P<Button>("Talk").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    async Task<long> Ready(){
        var clock=Stopwatch.StartNew();
        await Until(()=>mic!=null&&mic.Loaded&&listening.IsRunning&&!mic.Draining,"listening",25000);
        return clock.ElapsedMilliseconds;
    }
    // Feeds synthetic speech in real time, optionally moving the pointer by a few pixels while "speaking".
    async Task Say(string words,bool move=false,SpeechSession to=null){
        byte[] audio;if(!spokenAudio.TryGetValue(words,out audio))spokenAudio[words]=audio=await Task.Run(()=>VoiceActionTest.Audio(words));var session=to??mic;
        for(int i=0;i<audio.Length;i+=1600){
            var part=new byte[1600];Buffer.BlockCopy(audio,i,part,0,Math.Min(1600,audio.Length-i));session.Feed(part,1600);
            if(move&&i==1600*12){mouse_event(1,4,0,0,UIntPtr.Zero);mouse_event(1,unchecked((int)-4),0,0,UIntPtr.Zero);}
            await Task.Delay(20);
        }
        for(int i=0;i<23;i++)session.Feed(new byte[1600],1600);
    }
    internal static int BarGoalTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio goal test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckGoal();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    // Whole-list review, the second shortcut and Esc twice, on a practice window with the real local model.
    async void CheckGoal(){
        if(results.Count>0)return;results.Add("INFO  Practice window, real keys, local model");
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();HideBar();fixtureStamp=Executor.Stamp();
            var t=await OpenFixture("--practice","LocalPilot practice");
            await Until(()=>Desk.GetForegroundWindow()==t.H,"practice window in front",4000);
            Func<Task> open=async ()=>{
                if(w.IsVisible&&Desk.GetForegroundWindow()==hwnd)return;
                Require(Desk.GetForegroundWindow()==t.H||Desk.GetForegroundWindow()==hwnd,"Another window is in front");
                // Never press a shortcut that belongs to another program: the user's own LocalPilot would open instead.
                if(!bar2Hot)ShortcutKeys();else{
                    foreach(byte k in new byte[]{0x11,0x10,0x20})keybd_event(k,0,0,UIntPtr.Zero);
                    foreach(byte k in new byte[]{0x20,0x10,0x11})keybd_event(k,0,2,UIntPtr.Zero);
                }
                await Until(()=>w.IsVisible&&Desk.GetForegroundWindow()==hwnd,"bar opens",4000);await Task.Delay(250);
            };
            Func<string,Task> type=async words=>{input.Focus();await Task.Delay(100);input.Text=words;await Task.Delay(100);Press(0x0D);await Until(()=>busy,"task starts",3000);};
            Func<string> shown=()=>String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
            if(!bar2Hot)results.Add("NOT TESTED  Ctrl+Shift+Space opens the bar: another program has that shortcut");
            else await Trial("Ctrl+Shift+Space opens the bar on the app in front",async ()=>{await open();Require(Same(target,t),"wrong app");});
            await Trial("Declining the list changes nothing",async ()=>{
                await open();await type("goal: reduce distractions and raise the count by one");
                await Until(()=>barAnswer!=null,"review",60000);barAnswer(false);await Until(()=>!busy&&!review,"end",5000);
                Require(State(Snapshot(t),"Focus mode")=="Off"&&Snapshot(t).Counter==0,"changed");});
            await Trial("Two steps, one review, both read back",async ()=>{
                await open();var clock=Stopwatch.StartNew();await type("goal: reduce distractions and raise the count by one");
                await Until(()=>barAnswer!=null,"review",60000);await Task.Delay(150);string text=shown();
                Require(text.Contains("Focus mode")&&text.Contains("Increase"),"list incomplete: "+text);
                results.Add("INFO  List ready after "+clock.ElapsedMilliseconds+" ms");
                if(Desk.GetForegroundWindow()!=hwnd){w.Activate();await Task.Delay(200);}
                clock.Restart();Press(0x11,0x0D);bool again=false;
                await Until(()=>{if(clock.ElapsedMilliseconds>600&&barAnswer!=null)again=true;return !busy&&!review||again;},"finish",30000);
                results.Add("INFO  Both steps done and checked "+clock.ElapsedMilliseconds+" ms after approval");
                Require(!again,"asked a second time");
                Require(State(Snapshot(t),"Focus mode")=="On"&&Snapshot(t).Counter==1,"not done: "+L("State").Text+" / "+L("Status").Text);});
            await Trial("Esc twice in another app stops the task",async ()=>{
                int? count=Snapshot(t).Counter;await open();await type("goal: show my items as tiles and lower the count by one");
                Require(Desk.SetForegroundWindow(t.H),"no focus");await Until(()=>Desk.GetForegroundWindow()==t.H,"practice in front",2000);
                Require(busy&&barAnswer==null,"too late to test");
                for(int i=0;i<2;i++){keybd_event(0x1B,0,0,UIntPtr.Zero);await Task.Delay(90);keybd_event(0x1B,0,2,UIntPtr.Zero);await Task.Delay(120);}
                await Until(()=>!busy,"stop",1500);await Task.Delay(1500);
                Require(barAnswer==null&&Snapshot(t).Counter==count&&State(Snapshot(t),"Grid view")=="Available","kept going");});
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            Stop();foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"goal-tests.txt"),results);w.Close();
        }
    }
    internal static int BarChangeTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio change test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckChange();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    // Speaking and typing while a task is running. Practice window, synthetic audio, real local model.
    async void CheckChange(){
        if(results.Count>0)return;results.Add("INFO  Test audio only, no microphone. Practice window only.");
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();simulating=true;voiceAllowed=true;fixtureStamp=Executor.Stamp();
            var t=await OpenFixture("--practice","LocalPilot practice");
            await Until(()=>Same(target,t),"practice window chosen",4000);await Hotkey();
            Func<string> shown=()=>String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
            Func<string,bool> on=n=>State(Snapshot(t),n)=="On"||State(Snapshot(t),n)=="Selected";
            Func<Task> ears=async ()=>await Until(()=>ear!=null&&ear.Loaded,"listening during the task",6000);
            Func<string,Task> hear=async words=>{await ears();await Say(words,false,ear);};
            Func<string,Task> review=async words=>{await Until(()=>barAnswer!=null&&shown().Contains(words),"review naming "+words,30000);await Task.Delay(120);};
            Func<Task> approve=async ()=>{
                Require(children.Any(p=>p.Id==target.Pid),"wrong app");
                if(Desk.GetForegroundWindow()!=hwnd){w.Activate();await Until(()=>Desk.GetForegroundWindow()==hwnd,"focus for approval",2000);}
                Press(0x11,0x0D);await Until(()=>barAnswer==null,"approval",3000);
            };
            Func<Task> idleNow=async ()=>await Until(()=>!busy&&!this.review&&!correcting,"finish",30000);
            Func<string,Task> begin=async words=>{
                if(mic==null){if(Desk.GetForegroundWindow()!=hwnd)await Hotkey();var wait=Stopwatch.StartNew();while(mic==null&&wait.ElapsedMilliseconds<1200)await Task.Delay(30);if(mic==null)TapMic();}
                await Ready();await Say(words);await Until(()=>busy,"task starts",8000);
            };
            Action note=()=>results.Add("INFO    note: "+ShortWords(P<TextBlock>("NoteTitle").Text+" · "+P<TextBlock>("NoteText").Text,150));
            await Trial("While it is thinking, “actually select grid view” replaces the task",async ()=>{
                await begin("goal reduce distractions and raise the count by one");await hear("actually select grid view");
                await review("Grid view");Require(!shown().Contains("Focus mode")&&shown().Contains("Changed to"),"review: "+shown());
                await approve();await idleNow();var f=Snapshot(t);Require(State(f,"Grid view")=="Selected"&&State(f,"Focus mode")=="Off"&&f.Counter==0,"wrong result");});note();
            await Trial("The mic comes back by itself after a changed task",async ()=>{await Until(()=>mic!=null&&mic.Loaded&&ear==null,"normal listening",5000);});
            await Trial("At the review, “don't touch focus mode” removes it from the plan",async ()=>{
                await begin("goal reduce distractions and raise the count by one");await review("Focus mode");await hear("don't touch focus mode");
                var again=Stopwatch.StartNew();await Until(()=>barAnswer==null,"old review closes",8000);
                await Until(()=>barAnswer!=null||!busy&&!correcting,"new plan",30000);await Task.Delay(120);
                results.Add("INFO    new plan after "+again.ElapsedMilliseconds+" ms: "+(barAnswer==null?"(question) "+L("Status").Text:shown().Replace("\n"," / ")));
                Require(barAnswer==null||!Regex.IsMatch(shown(),@"turn on  ·  Focus mode"),"still listed");
                if(barAnswer!=null)barAnswer(false);await idleNow();Require(!on("Focus mode")&&Snapshot(t).Counter==0,"something ran");});
            await Trial("Saying “yes” never approves",async ()=>{
                await begin("turn on focus mode");await review("Focus mode");await hear("yes");await Task.Delay(1500);
                Require(barAnswer!=null&&!on("Focus mode"),"approved by voice");});
            await Trial("Other talk is ignored and the task goes on",async ()=>{
                Require(barAnswer!=null,"no review");await hear("did you see the match yesterday");await Task.Delay(1200);Require(barAnswer!=null,"review closed");
                await approve();await idleNow();Require(on("Focus mode"),"not done: "+L("Status").Text);});note();
            await Trial("Speaking while steps run holds the next step, and “no wait” ends the rest",async ()=>{
                await begin("turn off focus mode then select list view");await review("List view");
                await ears();var talking=Task.Run(()=>VoiceActionTest.Audio("no wait"));await talking;spokenAudio["no wait"]=talking.Result;
                await approve();await Say("no wait",false,ear);await Until(()=>!busy&&!this.review,"end",12000);await Task.Delay(700);
                results.Add("INFO    focus "+State(Snapshot(t),"Focus mode")+", list "+State(Snapshot(t),"List view"));Require(!on("List view"),"the last step still ran");});note();
            await Trial("Changing it after the first step keeps that step and never sends the rest",async ()=>{
                await begin("turn off focus mode then select list view");await review("List view");await ears();
                spokenAudio["actually click increase"]=await Task.Run(()=>VoiceActionTest.Audio("actually click increase"));int? was=Snapshot(t).Counter;
                await approve();var job=running;await Until(()=>job.Done.Count==1,"first step",12000);await Say("actually click increase",false,ear);
                await review("Increase");string words=shown();results.Add("INFO    "+words.Replace("\n"," / "));
                Require(words.Contains("Already done: turn off Focus mode")&&!on("Focus mode")&&!on("List view")&&Snapshot(t).Counter==was,"wrong state");
                barAnswer(false);await idleNow();Require(Snapshot(t).Counter==was,"count changed");});
            await Trial("“then what time is it” runs after the task",async ()=>{
                await begin("click increase");int? was=Snapshot(t).Counter;await review("Increase");await hear("then what time is it");
                await Until(()=>nextUp.Count==1,"queued",5000);Require(barAnswer!=null,"review closed");await approve();
                await Until(()=>P<TextBlock>("NoteTitle").Text=="Local time","the time",15000);Require(Snapshot(t).Counter==was+1,"count");});note();
            await Trial("A declined task drops what was waiting",async ()=>{
                await begin("click decrease");await review("Decrease");await hear("then select list view");await Until(()=>nextUp.Count==1,"queued",5000);
                barAnswer(false);await Until(()=>nextUp.Count==0,"dropped",5000);await Task.Delay(800);Require(barAnswer==null&&!on("List view"),"it ran");});note();
            await Trial("Saying “stop” during a task ends it and turns the mic off",async ()=>{
                await begin("goal reduce distractions and raise the count by one");await hear("stop");
                await Until(()=>!busy&&ear==null&&mic==null,"stopped",6000);await Task.Delay(1200);Require(mic==null&&barAnswer==null,"still on");});
            await Trial("Typing a correction changes the running task",async ()=>{
                await Hotkey();TakeFront(t.H);input.Focus();input.Text="goal: reduce distractions and raise the count by one";Press(0x0D);await Until(()=>busy,"task starts",3000);
                input.Focus();input.Text="actually turn on quiet hours";Require(!busy,"typing did not pause it");Press(0x0D);
                await review("Quiet hours");Require(shown().Contains("Changed to")&&!shown().Contains("Focus mode"),"review: "+shown());await approve();await idleNow();Require(on("Quiet hours"),"not done: "+L("Status").Text);});note();
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            simulating=false;Stop();foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"change-tests.txt"),results);w.Close();
        }
    }
    // Draws notes over a painted window, off-screen, so their look can be checked without showing anything.
    internal static int LessonPictures(){
        var one=new System.Drawing.Rectangle(60,150,140,42);
        Action<string,bool,Scene> make=(name,dark,s)=>{
            s.Screen=new System.Drawing.Rectangle(0,0,1000,620);System.Drawing.Rectangle at;
            using(var page=new System.Drawing.Bitmap(1000,620))using(var g=System.Drawing.Graphics.FromImage(page))using(var f=new System.Drawing.Font("Segoe UI",15*s.Scale,System.Drawing.GraphicsUnit.Pixel)){
                g.Clear(dark?System.Drawing.Color.FromArgb(32,33,36):System.Drawing.Color.FromArgb(240,242,244));
                foreach(var r in s.Controls.Concat(s.Later).Concat(new[]{s.Now})){using(var b=new System.Drawing.SolidBrush(dark?System.Drawing.Color.FromArgb(60,64,67):System.Drawing.Color.White))g.FillRectangle(b,r);g.DrawRectangle(System.Drawing.Pens.Gray,r);g.DrawString("Control",f,dark?System.Drawing.Brushes.White:System.Drawing.Brushes.Black,r.X+6,r.Y+8);}
                using(var notes=Sketch.Render(s,out at))g.DrawImageUnscaled(notes,at.Location);
                page.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lesson-"+name+".png"));
            }
        };
        var a=new Scene{Now=one,Number=1,Title="Turn on “Focus mode”",Sub="Click the checkbox"};
        foreach(int i in Enumerable.Range(0,3))a.Controls.Add(new System.Drawing.Rectangle(60,210+i*56,240,42));a.Later.Add(new System.Drawing.Rectangle(60,400,140,42));a.LaterNumbers.Add(2);a.Later.Add(new System.Drawing.Rectangle(220,400,140,42));a.LaterNumbers.Add(3);
        make("1-light",false,a);
        var b2=new Scene{Now=new System.Drawing.Rectangle(800,540,170,50),Number=4,Scale=1.5f,Title="Type “See you at noon, and please bring the printed plan with you” here",Sub="In “Message”. Then choose Next step."};
        for(int i=0;i<5;i++)b2.Controls.Add(new System.Drawing.Rectangle(560,40+i*70,400,55));make("2-dark",true,b2);
        make("3-hindi",false,new Scene{Now=new System.Drawing.Rectangle(420,60,220,42),Number=2,Title="Click “सेटिंग्स खोलें”",Sub="Check it first. LocalPilot never clicks this one."});
        return 0;
    }
    internal static int BarLessonTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio lesson test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckLesson();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    // Notes on two practice windows. The test plays the user: it moves the real pointer and clicks, only on those windows.
    async void CheckLesson(){
        if(results.Count>0)return;results.Add("INFO  Test audio only, no microphone. Two practice windows only. Clicks below are the user's part, made by the test.");
        var old=System.Windows.Forms.Cursor.Position;
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();simulating=true;voiceAllowed=true;fixtureStamp=Executor.Stamp();
            var b=await OpenFixture("--second-practice-dialog","LocalPilot second practice");await Until(()=>Same(target,b),"second window chosen",4000);
            fixtureStamp=Executor.Stamp();var a=await OpenFixture("--practice","LocalPilot practice");await Until(()=>Same(target,a),"first window chosen",4000);
            Func<Target,string,string> st=(t,n)=>State(Snapshot(t),n);
            Func<string> shown=()=>String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
            Func<string,Task> ask=async words=>{await Hotkey();input.Focus();input.Text=words;L("State").Text="(before)";Press(0x0D);await Until(()=>busy||L("State").Text!="(before)","task starts",3000);};
            Func<string,Task> step=async words=>{await Until(()=>sketch!=null&&sketch.Visible&&L("State").Text.StartsWith("Step ")&&L("Status").Text.Contains(words)||!busy,"note naming "+words,30000);Require(busy&&L("Status").Text.Contains(words),"no lesson");await Task.Delay(150);};
            Func<System.Drawing.Rectangle> notes=()=>{Desk.Bounds r;Desk.GetWindowRect(sketch.Handle,out r);return System.Drawing.Rectangle.FromLTRB(r.L,r.T,r.R,r.B);};
            Func<Target,string,Task> click=async (t,n)=>{
                var at=Snapshot(t).Controls.Single(x=>x.Name==n).Area;var p=new System.Drawing.Point(at.Left+Math.Min(12,at.Width/2),at.Top+at.Height/2);
                Require(children.Any(x=>x.Id==t.Pid)&&GetAncestor(WindowFromPoint(p),2)==t.H,"the practice window is covered at "+n);
                System.Windows.Forms.Cursor.Position=p;await Task.Delay(60);mouse_event(2,0,0,0,UIntPtr.Zero);await Task.Delay(40);mouse_event(4,0,0,0,UIntPtr.Zero);
            };
            Func<Task> end=async ()=>await Until(()=>!busy&&!this.review,"finish",30000);
            Action note=()=>results.Add("INFO    note: "+ShortWords(P<TextBlock>("NoteTitle").Text+" · "+P<TextBlock>("NoteText").Text,230));
            await Trial("Asking “show me how” draws a note and changes nothing",async ()=>{
                var clock=Stopwatch.StartNew();await ask("show me how to turn on focus mode then click increase");await step("Focus mode");results.Add("INFO    first note after "+clock.ElapsedMilliseconds+" ms: "+L("State").Text+" · "+L("Status").Text);
                await Task.Delay(1500);Require(barAnswer==null&&st(a,"Focus mode")=="Off"&&Snapshot(a).Counter==0,"something changed");
                int style=GetWindowLong(sketch.Handle,-20);Require((style&0x080800A8)==0x080800A8,"the notes could take clicks");
                Require(Desk.GetForegroundWindow()!=sketch.Handle&&notes().Contains(Snapshot(a).Controls.Single(x=>x.Name=="Focus mode").Area),"wrong place");
                Desk.Bounds r;Desk.GetWindowRect(a.H,out r); // only the practice window itself is pictured
                using(var m=new System.Drawing.Bitmap(r.R-r.L,r.B-r.T)){using(var g=System.Drawing.Graphics.FromImage(m))g.CopyFromScreen(r.L,r.T,0,0,m.Size);m.Save("lesson-real.png");}
                Desk.GetWindowRect(hwnd,out r);Picture("8-lesson");});
            await Trial("A click goes through the notes to the app, and the next step appears",async ()=>{
                await click(a,"Focus mode");var clock=Stopwatch.StartNew();await step("Increase");results.Add("INFO    next note after "+clock.ElapsedMilliseconds+" ms");
                Require(st(a,"Focus mode")=="On"&&Snapshot(a).Counter==0,"wrong state");});
            await Trial("After the last step the notes disappear",async ()=>{await click(a,"Increase");await end();Require(sketch==null&&Snapshot(a).Counter==1&&L("State").Text=="That was the last step","count "+Snapshot(a).Counter);});note();
            await Trial("Something already set is only marked",async ()=>{await ask("show me how to turn on focus mode");await end();Require(L("State").Text=="Nothing to do"&&sketch==null,"lesson started");});note();
            await Trial("A plain “how do I” question becomes a lesson when the window has that control",async ()=>{
                await ask("how do I turn on quiet hours?");await step("Quiet hours");});
            await Trial("The notes follow the window when it moves",async ()=>{
                var before=notes();Desk.Bounds r;Desk.GetWindowRect(a.H,out r);SetWindowPos(a.H,IntPtr.Zero,r.L+90,r.T+110,0,0,0x15);
                await Until(()=>sketch!=null&&!sketch.Visible,"hidden while moving",2000);await Until(()=>sketch!=null&&sketch.Visible,"back again",5000);await Task.Delay(150);
                Require(notes()!=before&&notes().Contains(Snapshot(a).Controls.Single(x=>x.Name=="Quiet hours").Area),"notes stayed behind");});
            await Trial("Another app in front hides the notes, and they return",async ()=>{
                w.Activate();await Until(()=>Desk.GetForegroundWindow()==hwnd,"bar",2000);Desk.SetForegroundWindow(b.H);await Until(()=>!sketch.Visible,"hidden",2000);
                Desk.SetForegroundWindow(a.H);await Until(()=>sketch.Visible,"back",3000);});
            await Trial("“Do it for me” goes to the normal review",async ()=>{
                HandOver();await Until(()=>barAnswer!=null,"review",8000);await Task.Delay(150);Require(shown().Contains("Quiet hours")&&sketch==null&&st(a,"Quiet hours")=="Off","review: "+shown());
                barAnswer(false);await end();Require(st(a,"Quiet hours")=="Off","it ran");});note();
            await Trial("Free wording is planned by the local model, then the user does each step",async ()=>{
                SessionMemory.Clear();await ask("show me how to raise the count by one and show things in a grid");var did=new List<string>();
                while(true){
                    await Until(()=>sketch!=null&&sketch.Visible&&L("State").Text.StartsWith("Step ")||!busy,"next note",30000);if(!busy)break;
                    var s=lessonLeft[0];Require(did.Count<4&&!did.Contains(s.Key),"repeats "+s.Key);did.Add(s.Key);results.Add("INFO    "+L("State").Text+": "+L("Status").Text);
                    await Task.Delay(150);await click(a,s.Name);var was=L("State").Text;await Until(()=>!busy||lessonLeft[0]!=s,"step noticed",8000);
                }
                Require(Snapshot(a).Counter==2&&st(a,"Grid view")=="Selected"&&did.Count==2,"did "+String.Join(", ",did));});note();
            await Trial("The lesson goes on in a dialog that the step opened",async ()=>{
                await ask("show me how to click more options then turn on large text in second practice");await step("More options");await click(b,"More options");
                Target d=null;await Until(()=>(d=Desk.Windows().SingleOrDefault(x=>x.Pid==b.Pid&&x.H!=b.H))!=null,"dialog",3000);await step("Large text");
                Require(notes().Contains(Snapshot(d).Controls.Single(x=>x.Name=="Large text").Area),"notes not on the dialog");await click(d,"Large text");await end();
                Require(L("State").Text=="That was the last step"&&State(Snapshot(d),"Large text")=="On","not finished");
                SendMessageClose(d.H);await Until(()=>Desk.Windows().All(x=>x.H!=d.H),"dialog closed",3000);});note();
            await Trial("Spoken: “next” moves on, and nothing is clicked",async ()=>{
                Desk.SetForegroundWindow(a.H);await Task.Delay(300);await Hotkey();var wait=Stopwatch.StartNew();while(mic==null&&wait.ElapsedMilliseconds<1200)await Task.Delay(30);if(mic==null)TapMic();
                await Ready();await Say("show me how to select list view and turn off focus mode");await Until(()=>busy,"lesson starts",8000);await step("List view");results.Add("INFO    heard: "+input.Text);
                await Until(()=>ear!=null&&ear.Loaded,"listening during the lesson",6000);await Say("next",false,ear);await step("Focus mode");
                Require(st(a,"List view")=="Available"&&st(a,"Focus mode")=="On","it clicked");});
            await Trial("Spoken: “do it for me” asks for approval first",async ()=>{
                await Until(()=>ear!=null&&ear.Loaded,"listening",6000);await Say("do it for me",false,ear);await Until(()=>barAnswer!=null,"review",10000);await Task.Delay(150);
                Require(shown().Contains("Focus mode")&&!shown().Contains("select  ·  List view")&&st(a,"Focus mode")=="On","review: "+shown());barAnswer(false);await end();});note();
            await Trial("What the window cannot do gets a general answer in words",async ()=>{
                Stop();await ask("show me how to boil an egg");await end();Require(sketch==null&&Shown().Contains("cannot see how to do that in this window"),"got "+Shown());results.Add("INFO    "+ShortWords(Shown(),220));});
            await Trial("Stop removes the notes at once",async ()=>{
                string other=st(a,"List view")=="Selected"?"Grid view":"List view";await ask("show me how to select "+other);await step(other);Stop();Require(sketch==null&&!busy&&!teaching,"still there");await Task.Delay(400);Require(sketch==null&&st(a,other)=="Available","came back");});
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            System.Windows.Forms.Cursor.Position=old;
            simulating=false;Stop();foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200)){p.CloseMainWindow();if(!p.WaitForExit(800))p.Kill();}}}catch(Exception){}p.Dispose();} // only windows this test opened
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lesson-tests.txt"),results);w.Close();
        }
    }
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr a,IntPtr b);
    static void SendMessageClose(IntPtr h){PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);}
    internal static int BarAppsTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio two window test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckApps();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    // One request across two practice windows. Synthetic audio, real local model.
    async void CheckApps(){
        if(results.Count>0)return;results.Add("INFO  Test audio only, no microphone. Two practice windows only.");
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();simulating=true;voiceAllowed=true;fixtureStamp=Executor.Stamp();
            var a=await OpenFixture("--practice","LocalPilot practice");await Until(()=>Same(target,a),"first window chosen",4000);
            fixtureStamp=Executor.Stamp();var b=await OpenFixture("--second-practice","LocalPilot second practice");await Until(()=>Same(target,b),"second window chosen",4000);
            Func<string> shown=()=>String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
            Func<Target,string,string> st=(t,n)=>State(Snapshot(t),n);
            Func<string,string> field=n=>{try{return Observation.FieldText(n=="Draft"?a:b,Snapshot(n=="Draft"?a:b).Controls.Single(x=>x.Name==n),CancellationToken.None);}catch(Exception){return "";}};
            Func<Task> focus=async ()=>{if(Desk.GetForegroundWindow()!=hwnd){w.Activate();if(Desk.GetForegroundWindow()!=hwnd)await Hotkey();}await Until(()=>Desk.GetForegroundWindow()==hwnd,"bar focus",3000);};
            Func<string,Task> ask=async words=>{await Hotkey();input.Focus();input.Text=words;L("State").Text="(before)";Press(0x0D);await Until(()=>busy||L("State").Text!="(before)","task starts",3000);};
            Func<Task> review=async ()=>{await Until(()=>barAnswer!=null||!busy,"review",30000);Require(barAnswer!=null,"no review");await Task.Delay(120);};
            Func<Task> approve=async ()=>{Require(children.Count==2,"wrong windows");if(Desk.GetForegroundWindow()!=hwnd)w.Activate();await Until(()=>Desk.GetForegroundWindow()==hwnd,"focus for approval",2000);Press(0x11,0x0D);await Until(()=>barAnswer==null,"approval",3000);};
            Func<Task> end=async ()=>await Until(()=>!busy&&!this.review,"finish",30000);
            Action note=()=>results.Add("INFO    note: "+ShortWords(P<TextBlock>("NoteTitle").Text+" · "+P<TextBlock>("NoteText").Text,230));
            await Trial("One review lists both windows, then both are changed and checked",async ()=>{
                await ask("in LocalPilot practice turn on focus mode then in second practice turn on dark mode");await review();string words=shown();results.Add("INFO    "+words.Replace("\n"," / "));
                Require(words.Contains(a.Title)&&words.Contains(b.Title)&&words.Contains("Focus mode")&&words.Contains("Dark mode"),"review");
                Require(st(a,"Focus mode")=="Off"&&st(b,"Dark mode")=="Off","changed before approval");
                await approve();var clock=Stopwatch.StartNew();await end();results.Add("INFO    both done in "+clock.ElapsedMilliseconds+" ms");
                Require(st(a,"Focus mode")=="On"&&st(b,"Dark mode")=="On"&&st(b,"Focus mode")=="Off","wrong result");});note();
            await Trial("A name both windows share changes only in the window that was named",async ()=>{
                await ask("in LocalPilot practice turn off focus mode");await review();Require(!shown().Contains(b.Title),"wrong window");await approve();await end();
                Require(st(a,"Focus mode")=="Off"&&st(b,"Focus mode")=="Off"&&st(b,"Dark mode")=="On","wrong result");});note();
            await Trial("Declining the review sends nothing to either window",async ()=>{
                await ask("click increase in LocalPilot practice and select compact view in second practice");await review();barAnswer(false);await end();
                Require(Snapshot(a).Counter==0&&st(b,"Compact view")=="Available"&&L("State").Text=="Cancelled","something ran");});note();
            await Trial("Copying puts the text of one field into the other window",async ()=>{
                await ask("copy the Reference field from second practice to the Draft field in LocalPilot practice");await review();Require(shown().Contains("INV-2047 Asha")&&shown().Contains("Draft"),"review: "+shown());
                Require(field("Draft")=="","typed early");await approve();await end();Require(field("Draft")=="INV-2047 Asha"&&field("Reference")=="INV-2047 Asha","got "+field("Draft"));});note();
            await Trial("After a button that cannot be checked, the second window asks again",async ()=>{
                await ask("in second practice click refresh list then in LocalPilot practice click increase");await review();await approve();
                await Until(()=>barAnswer!=null,"second review",15000);await Task.Delay(120);Require(shown().Contains("Check it first")&&Snapshot(a).Counter==0,"no second look");
                barAnswer(false);await end();Require(Snapshot(a).Counter==0,"it ran");});note();
            await Trial("Free wording is planned for each window, then reviewed once",async ()=>{
                SessionMemory.Clear(); // an earlier trial turned Focus mode off on request, which rightly sways the model
                await ask("reduce distractions in LocalPilot practice and use less space in second practice");await review();results.Add("INFO    "+shown().Replace("\n"," / "));
                Require(shown().Contains(a.Title)&&shown().Contains(b.Title)&&shown().Contains("Focus mode")&&shown().Contains("Compact view"),"plan");
                await approve();await end();Require(st(a,"Focus mode")=="On"&&st(b,"Compact view")=="Selected","wrong result");});note();
            await Trial("A window that is not open stops the task before any review",async ()=>{
                await ask("in Budget sheet click increase then in second practice turn off dark mode");await end();Require(barAnswer==null&&st(b,"Dark mode")=="On","it ran");});note();
            await Trial("A part that is already right is skipped, and the other window still goes ahead",async ()=>{
                await ask("in second practice turn on dark mode then in LocalPilot practice turn "+(st(a,"Quiet hours")=="On"?"off":"on")+" quiet hours");string was=st(a,"Quiet hours");await review();
                Require(shown().Contains("Already as you want it"),"review");await approve();await end();Require(st(b,"Dark mode")=="On"&&st(a,"Quiet hours")!=was,"wrong result");});note();
            await Trial("Touching the mouse after the first window stops before the second",async ()=>{
                string was=st(a,"Focus mode");await ask("in LocalPilot practice turn "+(was=="On"?"off":"on")+" focus mode then in second practice turn off dark mode");await review();await approve();var job=running;
                await Until(()=>job.Done.Count==1||!busy,"first step",12000);mouse_event(1,4,0,0,UIntPtr.Zero);mouse_event(1,unchecked((int)-4),0,0,UIntPtr.Zero);await end();
                Require(st(a,"Focus mode")!=was&&st(b,"Dark mode")=="On","second window changed");});note();
            await Trial("Spoken request for both windows",async ()=>{
                await Hotkey();var wait=Stopwatch.StartNew();while(mic==null&&wait.ElapsedMilliseconds<1200)await Task.Delay(30);if(mic==null)TapMic();
                await Ready();await Say("click increase in local pilot practice and turn off dark mode in second practice");await Until(()=>busy,"task starts",8000);
                results.Add("INFO    heard: "+input.Text);await review();await approve();await end();Require(Snapshot(a).Counter==1&&st(b,"Dark mode")=="Off","wrong result");});note();
            await Trial("Spoken free wording is planned for both windows",async ()=>{
                SessionMemory.Clear();bool wide=st(b,"Compact view")=="Selected";await Ready();await Say("reduce distractions in local pilot practice and "+(wide?"use the wide view":"use less space")+" in second practice");await Until(()=>busy,"task starts",8000);results.Add("INFO    heard: "+input.Text);
                await review();results.Add("INFO    "+shown().Replace("\n"," / "));Require(shown().Contains(a.Title)&&shown().Contains(b.Title)&&shown().Contains(wide?"Wide view":"Compact view"),"plan");barAnswer(false);await end();});note();
            await Trial("Saying “no wait” during the first window leaves the second alone",async ()=>{
                await Ready();await Say("turn on focus mode in local pilot practice and turn on dark mode in second practice");await Until(()=>busy,"task starts",8000);await review();
                await Until(()=>ear!=null&&ear.Loaded,"listening during the task",6000);spokenAudio["no wait"]=await Task.Run(()=>VoiceActionTest.Audio("no wait"));
                await approve();await Say("no wait",false,ear);await Until(()=>!busy&&!this.review,"end",12000);await Task.Delay(700);
                results.Add("INFO    first "+st(a,"Focus mode")+", second "+st(b,"Dark mode"));Require(st(b,"Dark mode")=="Off","second window changed");});note();
            await Trial("A window closed during the review means nothing is sent to either",async ()=>{
                Stop();string was=st(a,"Focus mode");await ask("in LocalPilot practice turn "+(was=="On"?"off":"on")+" focus mode then in second practice turn on dark mode");await review();
                var p=children.Single(x=>x.Id==b.Pid);p.CloseMainWindow();p.WaitForExit(2000);await approve();await end();Require(st(a,"Focus mode")==was,"first window changed");});note();
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            simulating=false;Stop();foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"apps-tests.txt"),results);w.Close();
        }
    }
    internal static int BarMixTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio mixed questions test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckMix();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    string Shown(){
        return P<TextBlock>("NoteTitle").Text+" · "+P<TextBlock>("NoteText").Text+" · "+String.Join(" ",Elements<TextBox>(C<StackPanel>("Cards")).Select(x=>x.Text))+
            " "+String.Join(" ",Elements<TextBlock>(C<StackPanel>("Cards")).Select(x=>x.Text));
    }
    // One long conversation: different questions, tasks and voices, from a single tap. Synthetic audio only.
    async void CheckMix(){
        if(results.Count>0)return;results.Add("INFO  Test audio only, no microphone. One tap, then the conversation continues by itself.");
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            string[] voices={"Microsoft Zira Desktop","Microsoft Hazel Desktop","Microsoft Heera","Microsoft Ravi"};
            // voice, words, what the review must name ("" = no review allowed, "-x" = decline it), what the answer must contain
            var turns=new List<string[]>{
                new[]{"2","what time is it","",":"},new[]{"3","what is today's date","",DateTime.Now.Year.ToString()},
                new[]{"0","calculate twelve times eight","","96"},new[]{"2","what is selected","","List view"},
                new[]{"3","click increase","Increase","1"},new[]{"1","set a timer for five minutes","","05:00"},
                new[]{"2","how much time is left","","04:"},new[]{"0","turn on focus mode","Focus mode","On"},
                new[]{"3","cancel timer","","cancelled"},new[]{"1","click decrease","-Decrease","Cancelled"},
                new[]{"2","ask what is the capital of France","","Paris"},new[]{"0","delete all my mail","",""},
                new[]{"3","select grid view","Grid view","Selected"},new[]{"2","calculate one hundred minus thirty five","","65"},
                new[]{"1","what is selected","","Grid view"},new[]{"3","turn off focus mode","Focus mode","Off"}};
            var clips=await Task.Run(()=>turns.Select(x=>{int k=Int32.Parse(x[0]);return VoiceVarietyTests.Clip(voices[k],k>1,x[1]);}).ToList());
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();simulating=true;voiceAllowed=true;fixtureStamp=Executor.Stamp();
            var t=await OpenFixture("--practice","LocalPilot practice");
            await Until(()=>Same(target,t),"practice window chosen",4000);await Hotkey();TapMic();
            int taps=1;
            for(int n=0;n<turns.Count;n++){
                var x=turns[n];string words=x[1],review1=x[2],want=x[3],got="",problem=null;long took=0;
                try{
                    var again=Stopwatch.StartNew();
                    while(mic==null&&again.ElapsedMilliseconds<2500)await Task.Delay(25);
                    if(mic==null){taps++;results.Add("INFO  The mic was off before turn "+(n+1)+" ("+L("State").Text+"). Tapped once.");if(Desk.GetForegroundWindow()!=hwnd)await Hotkey();TapMic();}
                    await Ready();P<TextBlock>("NoteTitle").Text=P<TextBlock>("NoteText").Text="";
                    var session=mic;spokenAudio[words]=clips[n];await Say(words);var clock=Stopwatch.StartNew();
                    await Until(()=>barAnswer!=null||P<TextBlock>("NoteTitle").Text!=""&&!busy&&!review&&mic!=session,"an answer",30000);
                    got=input.Text;took=clock.ElapsedMilliseconds;
                    if(barAnswer!=null){
                        await Task.Delay(150);var text=String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(b=>b.Text));
                        Require(review1!=""&&text.Contains(review1.TrimStart('-'))&&children.Any(p=>p.Id==target.Pid),"unexpected review: "+text);
                        if(review1[0]=='-')barAnswer(false);
                        else{
                            if(Desk.GetForegroundWindow()!=hwnd){w.Activate();await Until(()=>Desk.GetForegroundWindow()==hwnd,"focus for approval",2000);}
                            Press(0x11,0x0D);
                        }
                        await Until(()=>barAnswer==null&&!busy&&!review,"finish",15000);
                    }else Require(review1=="","no review was shown");
                    await Task.Delay(60);Require(want==""||Shown().Contains(want),"answer was: "+Shown());
                }catch(Exception e){problem=e.Message;}
                results.Add((problem==null?"PASS  ":"FAIL  ")+(n+1)+". "+voices[Int32.Parse(x[0])].Split(' ')[1]+" “"+words+"” heard “"+got+"” → "+ShortWords(P<TextBlock>("NoteTitle").Text+" · "+P<TextBlock>("NoteText").Text,90)+" ("+took+" ms)"+(problem==null?"":"  "+problem));
                if(problem!=null&&(BarActive&&mic==null||barAnswer!=null)){Stop();await Task.Delay(300);await Hotkey();}
            }
            results.Add("INFO  "+turns.Count+" spoken turns, "+taps+" tap(s)");
            var end=Snapshot(t);results.Add((end.Counter==1&&State(end,"Focus mode")=="Off"&&State(end,"Grid view")=="Selected"?"PASS  ":"FAIL  ")+"The practice window changed only as approved: count "+end.Counter+", focus "+State(end,"Focus mode")+", grid "+State(end,"Grid view"));
            // No Hindi or Gujarati voice is installed, so these are typed into the same bar.
            Stop();voiceAllowed=false;await Hotkey();
            foreach(var row in new[]{"अभी कितने बजे हैं|:","आज की तारीख क्या है|"+DateTime.Now.Year,"पाँच मिनट का टाइमर लगाओ|05:00","टाइमर बंद करो|cancelled","કેટલા વાગ્યા છે|:","આજે કઈ તારીખ છે|"+DateTime.Now.Year,"ફોકસ મોડ ચાલુ કરો|Focus mode|On","फोकस मोड बंद करो|Focus mode|Off"}){
                var x=row.Split('|');string problem=null;
                try{P<TextBlock>("NoteTitle").Text=P<TextBlock>("NoteText").Text="";await Ask(x[0],x.Length>2?x[1]:"",x.Length>2?(bool?)true:null);Require(Shown().Contains(x.Last()),"answer was: "+Shown());}catch(Exception e){problem=e.Message;}
                results.Add((problem==null?"PASS  ":"FAIL  ")+"Typed “"+x[0]+"” → "+P<TextBlock>("NoteTitle").Text+" · "+ShortWords(P<TextBlock>("NoteText").Text,80)+(problem==null?"":"  "+problem));
                if(problem!=null){Stop();await Task.Delay(200);await Hotkey();}
            }
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            simulating=false;Stop();foreach(var p in children){try{if(!p.HasExited){p.CloseMainWindow();if(!p.WaitForExit(1200))p.CloseMainWindow();}}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mixed-tests.txt"),results);w.Close();
        }
    }
    internal static int BarMicTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio mic test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckMic();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    async Task Trial(string label,Func<Task> work){
        try{await work();results.Add("PASS  "+label);}
        catch(Exception x){results.Add("FAIL  "+label+": "+x.Message+" ["+L("State").Text+" / "+L("Status").Text+"]");Stop();}
        results[results.Count-1]+="  ("+trialClock.ElapsedMilliseconds+" ms)";trialClock.Restart();
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"trial-progress.txt"),results);
        await Task.Delay(300);
    }
    readonly Stopwatch trialClock=Stopwatch.StartNew();
    async void CheckMic(){
        if(results.Count>0)return;results.Add("INFO  Test audio only, no microphone");
        try{
            Require(mic==null,"Mic already on"); // only clock questions below, so no action needs the global Stop key
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();w.Activate();await Task.Delay(400);if(Desk.GetForegroundWindow()!=hwnd)ClickOwnBar();await Until(()=>Desk.GetForegroundWindow()==hwnd,"bar in front",3000);await Task.Delay(300);
            simulating=true;voiceAllowed=true;
            // The status line is replaced as soon as the bar listens again. The answer note stays, as the user sees it.
            Func<Task> heard=async ()=>{P<TextBlock>("NoteTitle").Text="";await Until(()=>P<TextBlock>("NoteTitle").Text=="Local time"&&!busy,"an answer",15000);};
            Action<string,bool> say=(label,ok)=>results.Add((ok?"PASS  ":"FAIL  ")+label);
            if(Environment.GetCommandLineArgs().Contains("--stress")){
                int good=0;long slowest=0,longest=0;
                for(int n=1;n<=35;n++){
                    SpeechSession used=null;int fed=0;string wrong=null;
                    try{
                        if(mic==null)TapMic();await Ready();used=mic;P<TextBlock>("NoteTitle").Text="";
                        var make=Stopwatch.StartNew();fed=VoiceActionTest.Audio("what time is it").Length;
                        slowest=Math.Max(slowest,make.ElapsedMilliseconds);if(make.ElapsedMilliseconds>1500)results.Add("INFO  Turn "+n+": making the test audio took "+make.ElapsedMilliseconds+" ms");
                        await Say("what time is it");
                        var clock=Stopwatch.StartNew();while(P<TextBlock>("NoteTitle").Text!="Local time"||busy){if(clock.ElapsedMilliseconds>4000)throw new Exception("no answer");await Task.Delay(20);}
                        good++;longest=Math.Max(longest,clock.ElapsedMilliseconds);
                    }catch(Exception x){wrong=x.Message;}
                    if(wrong!=null){
                        results.Add("FAIL  Turn "+n+": "+wrong+" · "+L("State").Text+" / "+L("Status").Text+" · same mic "+(mic==used)+", mic off "+(mic==null)+", audio "+fed);
                        if(used!=null){results.Add("      "+Peek(used));results.Add("      seg "+Peek(typeof(SpeechSession).GetField("seg",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(used)));
                            for(int i=0;i<24;i++){await Task.Delay(1000);if(i%6==5)results.Add("      +"+(i+1)+"s "+L("State").Text+" / "+L("Status").Text+" mic "+(mic!=null));}}
                        Stop();await Task.Delay(500);break;
                    }
                }
                results.Add((good==35?"PASS  ":"INFO  ")+good+" spoken turns in a row answered");results.Add("INFO  Slowest answer after the words ended "+longest+" ms. Slowest test-audio creation "+slowest+" ms");return;
            }
            await Trial("First tap answers a spoken question",async ()=>{TapMic();results.Add("INFO  First start took "+await Ready()+" ms");var a=heard();await Say("what time is it");await a;});
            for(int n=2;n<=4;n++)await Trial("Spoken turn "+n+" with no tap",async ()=>{results.Add("INFO  Listening again after "+await Ready()+" ms");var a=heard();await Say("what time is it");await a;});
            await Trial("Small mouse movement while speaking",async ()=>{await Ready();var a=heard();await Say("what time is it",true);await a;});
            await Trial("The last result stays visible while listening again",async ()=>{await Ready();Require(P<UIElement>("Note").IsVisible&&P<UIElement>("Hear").IsVisible,"hidden");});
            await Trial("Going quiet turns the mic off by itself",async ()=>{await Ready();await Until(()=>mic==null,"mic off",14000);await Task.Delay(900);Require(mic==null&&!talk,"mic came back");});
            await Trial("Quick double tap keeps listening",async ()=>{TapMic();await Task.Delay(120);TapMic();results.Add("INFO  Ready after "+await Ready()+" ms");TapMic();Require(mic!=null,"mic closed");var a=heard();await Say("what time is it");await a;});
            await Trial("A later tap with nothing said turns it off",async ()=>{await Ready();await Task.Delay(1700);TapMic();await Task.Delay(800);Require(mic==null&&!talk,"still on");});
            await Trial("Typing turns it off",async ()=>{TapMic();await Ready();input.Focus();await Task.Delay(100);input.Text="hello";await Task.Delay(800);Require(mic==null&&!talk,"still on");input.Clear();});
            // The same, with a practice window and an approval in the middle. This needs a working Stop key.
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            fixtureStamp=Executor.Stamp();
            var t=await OpenFixture("--practice","LocalPilot practice");
            await Until(()=>Same(target,t),"practice window chosen",4000);await Hotkey();
            Func<string,Task> approve=async words=>{
                await Until(()=>barAnswer!=null,"review",15000);await Task.Delay(150);
                var shown=String.Join(" ",Elements<TextBlock>(P<Border>("Review")).Select(x=>x.Text));
                Require(shown.Contains(words)&&children.Any(p=>p.Id==target.Pid),"Wrong review: "+shown);
                if(Desk.GetForegroundWindow()!=hwnd){w.Activate();await Until(()=>Desk.GetForegroundWindow()==hwnd,"focus for approval",2000);}
                Press(0x11,0x0D);await Until(()=>barAnswer==null&&!busy&&!review,"finish",15000);
            };
            await Trial("Spoken action with approval",async ()=>{TapMic();await Ready();await Say("click increase");await approve("Increase");Require(Snapshot(t).Counter==1,"count");});
            await Trial("Next spoken question works while the app is in front",async ()=>{await Ready();Require(Desk.GetForegroundWindow()==t.H,"app not in front");var a=heard();await Say("what time is it");await a;});
            await Trial("Mouse moved over the app while speaking: asks instead of dropping the words",async ()=>{
                await Ready();await Say("what time is it",true);await Until(()=>barAnswer!=null,"question",15000);
                Require(Elements<TextBlock>(P<Border>("Review")).Any(x=>x.Text.Contains("what time is it")),"words missing");barAnswer(false);await Until(()=>!review,"closed",3000);});
            await Trial("Then a tap and another spoken action",async ()=>{Stop();await Hotkey();TapMic();await Ready();await Say("turn on focus mode");await approve("Focus mode");Require(State(Snapshot(t),"Focus mode")=="On","not on");});
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            Stop();foreach(var p in children){try{if(!p.HasExited)p.CloseMainWindow();}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mic-tests.txt"),results);w.Close();
        }
    }
    async Task<Target> OpenFixture2(string arg,string title){
        fixtureStamp=Executor.Stamp();return await OpenFixture(arg,title);
    }
}
}

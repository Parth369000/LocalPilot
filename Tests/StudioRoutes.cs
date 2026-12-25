using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace LocalPilot {
// Compiled only by -Flavor Fixtures. Drive this process's WPF controls directly.
// No simulated keyboard/mouse, external app launch or desktop-wide dialog search.
internal sealed partial class Shell {
    readonly List<string> results=new List<string>();
    readonly List<Process> children=new List<Process>();
    readonly Queue<string> decisions=new Queue<string>();
    readonly DispatcherTimer probeDialog=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
    uint fixtureStamp;
    string fixtureError,expectedCaption;
    Window handledDialog;
    bool stopBetween;
    internal static int StudioTests(bool timeoutOnly){
        var app=new Application();
        var shell=new Shell();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Pilot.xaml"))
            shell.w=(Window)XamlReader.Load(stream);
        shell.w.Title="LocalPilot disposable route checks";
        shell.Connect();
        shell.w.ContentRendered+=(s,e)=>shell.CheckStudio(timeoutOnly);
        return app.Run(shell.w);
    }
    void Expect(bool condition,string label){
        results.Add((condition?"PASS  ":"FAIL  ")+label);
        if(!condition)results.Add("  "+L("State").Text+" / "+L("Status").Text);
    }
    static void Require(bool condition,string reason){
        if(!condition)throw new Exception(reason);
    }
    static IEnumerable<T> Elements<T>(DependencyObject root) where T:DependencyObject{
        if(root is T)yield return (T)root;
        foreach(var node in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach(var found in Elements<T>(node))yield return found;
    }
    async void HandleDialog(object sender,EventArgs args){
        if(stopBetween&&L("State").Text.StartsWith("Verifying 1 of ")){
            stopBetween=false;B("Stop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;
        }
        var d=w.OwnedWindows.Cast<Window>().FirstOrDefault(x=>x.IsVisible&&x.IsLoaded);
        if(d==null||d==handledDialog)return;
        handledDialog=d;
        try{
            Executor.Unchanged(fixtureStamp);
            var dialogHandle=new WindowInteropHelper(d).Handle;
            if(!d.IsActive||Desk.GetForegroundWindow()!=dialogHandle){
                await Task.Delay(150);
                if(Desk.GetForegroundWindow()!=dialogHandle)RequestHandBack(dialogHandle);
                await WaitUntil(()=>d.IsActive&&Desk.GetForegroundWindow()==dialogHandle,1500);
            }
            Require(decisions.Count>0,"Unexpected dialog");
            var answer=decisions.Dequeue();
            if(answer=="Done"){
                Require(d.Title=="LocalPilot  /  Offline answer"&&Elements<TextBox>(d).Single().Text.Contains("List view"),"Wrong selected state");
            }else{
                Require(review&&d.Title=="LocalPilot  /  Review","Unexpected review owner");
                var text=String.Join(" ",Elements<TextBlock>(d).Select(x=>x.Text));
                Require(text.Contains(expectedCaption),"Missing reviewed payload: "+expectedCaption);
                if(answer=="Stop"){Stop();return;}
                if(answer=="Timeout")return;
                if(answer=="Edit"){
                    var edit=Elements<TextBox>(d).Single();
                    Require(edit.Text=="green teeth","Wrong original query");
                    edit.Text="green tea & mint";answer="Search once";
                }else if(answer!="Cancel"&&answer!="Save new note"&&answer!="Open once"){
                    Require(target!=null&&children.Any(p=>p.Id==target.Pid&&!p.HasExited)&&text.Contains(target.Title),"Wrong fixture target");
                    Desk.Check(target);
                }
            }
            var button=Elements<Button>(d).Single(b=>(string)b.Content==answer);
            ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        }catch(Exception ex){fixtureError=ex.Message;if(d.IsVisible)d.Close();}
    }
    async Task WaitUntil(Func<bool> ready,int ms=15000){
        var clock=Stopwatch.StartNew();
        while(!ready()){
            Require(clock.ElapsedMilliseconds<ms,"Timed out at "+L("State").Text);
            await Task.Delay(40);
        }
        if(fixtureError!=null)throw new Exception(fixtureError);
        if(!ownInput)Executor.Unchanged(fixtureStamp);
    }
    async Task<Target> OpenFixture(string arg,string title){
        Executor.Unchanged(fixtureStamp);
        var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,arg){
            UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true});
        children.Add(p);
        Target t=null;
        await WaitUntil(()=>(t=Desk.Windows().SingleOrDefault(x=>x.Pid==p.Id&&x.Title==title))!=null);
        Desk.Check(t);return t;
    }
    async Task ConnectFixture(Target t){
        Select(t);await WaitUntil(()=>!scanning);
        Require(Same(t,target),"Fixture disconnected");
    }
    void Answer(string caption,params string[] buttons){
        Require(decisions.Count==0,"An earlier dialog was missing");
        expectedCaption=caption;foreach(var name in buttons)decisions.Enqueue(name);
    }
    void RequestHandBack(IntPtr handle){
        Executor.Unchanged(fixtureStamp);
        var active=Desk.GetForegroundWindow();
        var child=children.SingleOrDefault(p=>!p.HasExited&&active!=IntPtr.Zero&&p.MainWindowHandle==active);
        Require(child!=null,"Another window took focus");
        child.StandardInput.WriteLine(handle.ToInt64()+" "+fixtureStamp);
    }
    async Task EnterTask(string tab,string text,string caption,params string[] buttons){
        Executor.Unchanged(fixtureStamp);
        // A typed request originates in Studio. Find may have left the fixture in front.
        if(Desk.GetForegroundWindow()!=hwnd){
            RequestHandBack(hwnd);
            await WaitUntil(()=>w.IsActive&&Desk.GetForegroundWindow()==hwnd,1500);
        }
        if(tab=="Direct"){
            var c=Command.Parse(text);
            Require(new[]{"Field","Control","Files","Note","Scroll","Time","ScreenAsk","Guide","Keys","Point","Close","Goal","Help"}.Contains(c.Kind),
                    "Unexpected Direct route "+c.Kind);
        }
        Mode(tab);input.Text=text;
        if(tab=="Draft")list.SelectedItem=list.Items.OfType<Item>().Single(a=>a.Name=="Draft");
        Answer(caption,buttons);
        B("Go").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntil(()=>!busy&&!review,buttons.Contains("Timeout")?46000:20000);
        Require(decisions.Count==0,"Review missing: "+caption+" / "+L("State").Text+" / "+L("Status").Text);
    }
    static Observation Snapshot(Target t){return Observation.Take(t,false,CancellationToken.None);}
    static string State(Observation frame,string name){return frame.Controls.Single(i=>i.Name==name).State;}
    static string Draft(Target t){
        var a=Desk.Scan(t,CancellationToken.None).Single(x=>x.Name=="Draft");
        return ((ValuePattern)a.Element.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    }
    async Task CheckControls(Target t){
        await ConnectFixture(t);
        await EnterTask("Find","Increase","");
        Expect(ring!=null&&ring.Visible&&L("State").Text=="Highlighted"&&Snapshot(t).Counter==0,"Find highlights Increase without clicking");
        await EnterTask("Direct","what is selected?","","Done");
        Expect(L("State").Text=="Window snapshot","Selected state read back from fixture without pixels");
        const string plan="turn on Focus mode then click Increase";
        await EnterTask("Run",plan,"Increase","Cancel");
        var frame=Snapshot(t);
        Expect(State(frame,"Focus mode")=="Off"&&frame.Counter==0,"Workflow cancel leaves both states unchanged");
        await EnterTask("Run",plan,"Focus mode","Run once");
        frame=Snapshot(t);
        Expect(State(frame,"Focus mode")=="On"&&frame.Counter==1&&L("Status").Text.Contains("Verified counter"),"Run steps verifies checkbox and one counter increment");
        await EnterTask("Draft","click Increase","click Increase","Cancel");
        Expect(Draft(t)=="","Cancelled Dictate leaves the field empty");
        await EnterTask("Draft","click Increase","click Increase","Insert draft");
        Expect(Draft(t)=="click Increase"&&Snapshot(t).Counter==1&&L("Status").Text.Contains("Text verified"),"Dictate inserts command-like text literally");
        await EnterTask("Draft","overwrite","overwrite","Insert draft");
        Expect(Draft(t)=="click Increase"&&L("State").Text=="Paused","Nonempty draft stays unchanged after review");
        stopBetween=true;
        await EnterTask("Direct","turn on Quiet hours then click Increase","Quiet hours","Run once");
        await Task.Delay(750);
        frame=Snapshot(t);
        Expect(!stopBetween&&target==null&&L("State").Text=="Stopped"&&State(frame,"Quiet hours")=="On"&&frame.Counter==1,
               "Stop after first dispatch suppresses the next action and late completion");
        await ConnectFixture(t);
        await EnterTask("Direct","click Increase","Increase","Stop");
        Expect(target==null&&Snapshot(t).Counter==1&&L("State").Text=="Stopped","Stop during review invalidates approval and disconnects the target");
    }
    async Task CheckForm(Target t){
        await ConnectFixture(t);
        await EnterTask("Direct","type hello into the Passcode field","");
        Expect(L("State").Text=="Could not finish"&&L("Status").Text.Contains("non-sensitive"),"Sensitive field refused before review");
        await EnterTask("Direct","type one  two into the Draft field","one  two","Insert once");
        Expect(Draft(t)=="one  two"&&L("Status").Text.Contains("Text verified"),"Direct writes the reviewed literal line with no Enter");
        await EnterTask("Direct","turn on Show options then turn on Extra hints","Extra hints","Run once","Cancel");
        var state=Snapshot(t);
        Expect(State(state,"Show options")=="On"&&State(state,"Extra hints")=="Off","New control gets separate review and cancellation");
        await EnterTask("Direct","turn on Extra hints","Extra hints","Run once");
        Expect(State(Snapshot(t),"Extra hints")=="On","Fresh Direct request verifies the revealed control");
    }
    async Task CheckScroll(){
        var t=await OpenFixture("--scroll-fixture","LocalPilot disposable scroll test");
        await ConnectFixture(t);
        Func<string,double> position=action=>ScrollAgent.Request(t,action,null,fixtureStamp,DateTime.UtcNow.AddSeconds(5).Ticks,CancellationToken.None).Position;
        double initial=position("page down");
        await EnterTask("Direct","scroll down one page",t.Title,"Cancel");
        Expect(position("page down")==initial,"Scroll cancellation leaves position unchanged");
        await EnterTask("Direct","scroll down one page",t.Title,"Scroll once");
        double after=position("up");
        Expect(after>initial&&L("State").Text=="Verified scroll direction","Reviewed page down moves forward");
        await EnterTask("Direct","scroll up",t.Title,"Scroll once");
        Expect(position("page down")<after&&L("State").Text=="Verified scroll direction","Reviewed scroll up moves backward");
    }
    async Task CheckSelectedWindow(Target t,Target other){
        await ConnectFixture(t);
        Require(Desk.GetForegroundWindow()==other.H,"Expected the second disposable form in front");
        bool refused=false;
        try{refused=ActiveTaskWindow(IntPtr.Zero)==null;}catch(Exception){refused=true;}
        Expect(refused,"Typed this-window command refuses an unrelated foreground window");
        RequestHandBack(hwnd);
        await WaitUntil(()=>w.IsActive&&Desk.GetForegroundWindow()==hwnd,1500);
        Require(Same(ActiveTaskWindow(IntPtr.Zero),t),"Selected window identity lost");
        await Direct("minimize this window",rev);
        Require(L("State").Text=="Windows"&&L("Status").Text.StartsWith("Minimized"),"Minimize unverified");
        Require(Desk.GetForegroundWindow()==hwnd,"Studio lost foreground");
        try{
            var current=ActiveTaskWindow(IntPtr.Zero,true);
            Require(Same(current,t),"Wrong restore target");
            await Direct("restore this window",rev);
            Require(L("State").Text=="Windows"&&L("Status").Text.StartsWith("Restored"),"Restore unverified");
            Desk.Check(t);Expect(true,"Restore the same selected minimized fixture");
        }catch(Exception e){Expect(false,"Restore the same selected minimized fixture: "+e.Message);}
    }
    async Task CheckFiles(string root){
        fileRoots=()=>new[]{root,root};
        var calls=new List<string>();
        openLocalFile=(exe,args)=>calls.Add(Path.GetFileName(exe)+" "+args);
        string file=Path.Combine(root,"invoice on Google.txt");File.WriteAllText(file,"Test only");
        await EnterTask("Direct","search for file invoice on Google","");
        var result=C<StackPanel>("Cards").Children.OfType<Button>().Single(b=>(string)b.ToolTip==root);
        Require(calls.Count==0,"Search launched a result");
        result.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(calls.SequenceEqual(new[]{"explorer.exe /select,\""+file+"\""}),"File card requests one exact reveal via recording adapter");
        File.Delete(file);
        result.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(calls.Count==1&&L("State").Text=="Cannot reveal file","Missing file cannot be revealed");
        await EnterTask("Direct","take a note test text","test text","Cancel");
        Expect(Directory.GetFileSystemEntries(root).Length==0&&calls.Count==1,"Cancel creates no note or editor request");
        await EnterTask("Direct","take a note test text","test text","Save new note");
        var note=Directory.GetFiles(root,"*.txt",SearchOption.AllDirectories).Single();
        Expect(File.ReadAllText(note)=="test text"&&calls.Count==2&&calls[1]=="notepad.exe \""+note+"\"","Reviewed local note and recorded editor request agree");
        File.Delete(note);Directory.Delete(Path.GetDirectoryName(note));
    }
    async void CheckStudio(bool timeoutOnly){
        if(probeDialog.IsEnabled)return;
        string root=Path.Combine(Path.GetTempPath(),"LP-ui-"+Guid.NewGuid().ToString("N"));
        try{
            Require(registered&&mic==null&&!voiceAllowed,"Need Stop and typing-only mode");
            fixtureStamp=Executor.Stamp();
            probeDialog.Tick+=HandleDialog;probeDialog.Start();
            if(timeoutOnly){
                var practice=await OpenFixture("--practice","LocalPilot practice");
                await ConnectFixture(practice);
                Require(Snapshot(practice).Counter==0,"Missing initial counter");
                var timer=Stopwatch.StartNew();
                await EnterTask("Run","click Increase","Increase","Timeout");
                Expect(timer.Elapsed.TotalSeconds>=40&&Snapshot(practice).Counter==0&&L("Status").Text.Contains("cancelled"),
                       "Unanswered review expires with no change");
                return;
            }
            Directory.CreateDirectory(root);
            await CheckFiles(root);
            Directory.Delete(root);
            // Exercise the query editor only. No dispatch function is called.
            var request=Command.Parse("search for green teeth");
            Answer("google.com","Edit");
            Expect(ApproveDirect(request)&&request.Value=="https://www.google.com/search?q=green%20tea%20%26%20mint","Editor preserves destination and encodes only edited words");
            await EnterTask("Direct","set a timer for 1 second","");
            await WaitUntil(()=>timerDone,4000);
            Expect(countdown==null&&L("State").Text=="Timer finished","One-shot timer completes");
            await EnterTask("Direct","set a timer for five minutes","");
            Stop();Expect(countdown==null&&!timerDone,"Stop clears timer");
            var t=await OpenFixture("--practice","LocalPilot practice");
            await CheckControls(t);
            var extra=await OpenFixture("--reveal-fixture",RouteTests.RevealTitle);
            await CheckForm(extra);
            await CheckSelectedWindow(t,extra);
            await CheckScroll();
        }catch(Exception ex){results.Add("FAIL  "+ex);}
        finally{
            probeDialog.Stop();Stop();
            foreach(var p in children){if(!p.HasExited)p.CloseMainWindow();p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,timeoutOnly?"review-timeout-tests.txt":"route-tests.txt"),results);
            Application.Current.Shutdown(results.Any(x=>x.StartsWith("FAIL"))?1:0);
        }
    }
}
}

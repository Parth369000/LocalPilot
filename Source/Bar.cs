using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF=System.Windows.Forms;

namespace LocalPilot {
// The small bar: one shortcut, type or speak, and it works in the app used last.
// It is the same window, target, review and Stop path as the full view, in a smaller layout.
internal sealed partial class Shell {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int name,ref int value,int size);
    bool bar,backToBar,barPlaced;
    object fullView;FrameworkElement barView;
    Border fullEditor;ScrollViewer fullCards;Thickness fullHint;
    double fullWidth,fullHeight,barLeft,barBottom;
    WF.NotifyIcon tray;
    Action<bool> barAnswer;
    readonly DispatcherTimer follow=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
    readonly Stopwatch noteAge=new Stopwatch();
    Target lastApp;

    T P<T>(string n) where T:class{return barView.FindName(n) as T;}
    void Show(string n,bool on){P<UIElement>(n).Visibility=on?Visibility.Visible:Visibility.Collapsed;}

    void MakeBar(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Bar.xaml"))barView=(FrameworkElement)XamlReader.Load(s);
        P<Button>("Talk").Click+=(s,e)=>TapTalk();
        w.PreviewKeyDown+=(s,e)=>barTouch++;w.PreviewMouseDown+=(s,e)=>barTouch++;
        P<Button>("Send").Click+=(s,e)=>Submit();
        P<Button>("App").Click+=(s,e)=>Picker();
        P<Button>("Screen").Click+=(s,e)=>{TakeAgain();ToggleScreen();};
        P<Button>("Halt").Click+=(s,e)=>Stop();
        P<Button>("Hide").Click+=(s,e)=>{if(BarActive)Stop();HideBar();};
        P<Button>("More").Click+=(s,e)=>BarMenu();
        for(int i=0;i<5;i++)P<StackPanel>("Levels").Children.Add(new Border{Width=4,Height=5,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,3,0),Background=Paint("#0E7A6B"),VerticalAlignment=VerticalAlignment.Center});
        P<Grid>("Foot").MouseLeftButtonDown+=(s,e)=>{
            if(e.ButtonState!=MouseButtonState.Pressed)return;
            w.DragMove();barLeft=w.Left;barBottom=w.Top+w.ActualHeight;
        };
        w.SizeChanged+=(s,e)=>{if(bar&&barPlaced)w.Top=Math.Max(SystemParameters.VirtualScreenTop,barBottom-e.NewSize.Height);};
        follow.Tick+=(s,e)=>Follow();
    }
    // Moves the shared text box and result cards between the two layouts. Nothing is duplicated.
    void EnterBar(){
        if(bar)return;
        if(barView==null)MakeBar();
        if(mode!="Direct")Mode("Direct");
        bar=true;fullWidth=w.Width;fullHeight=w.Height;fullView=w.Content;
        var editor=(Grid)input.Parent;fullEditor=(Border)editor.Parent;fullEditor.Child=null;P<Border>("Editor").Child=editor;
        var cards=C<StackPanel>("Cards");fullCards=(ScrollViewer)cards.Parent;fullCards.Content=null;P<ScrollViewer>("Results").Content=cards;
        fullHint=L("Hint").Margin;L("Hint").Margin=new Thickness(3,0,0,0);
        input.FontSize=L("Hint").FontSize=19;L("Hint").Text="Type a task, or just speak";
        w.Content=barView;
        w.WindowState=WindowState.Normal;w.MinWidth=w.MinHeight=0;
        w.WindowStyle=WindowStyle.None;w.ResizeMode=ResizeMode.NoResize;w.Topmost=true;w.ShowInTaskbar=false;w.Background=Brushes.White;
        w.SizeToContent=SizeToContent.WidthAndHeight;
        C<CheckBox>("VoiceRun").IsChecked=true;
        Examples();QuietNote();ShowApp();BarState();Round(true);PlaceBar();follow.Start();
    }
    void LeaveBar(){
        if(!bar)return;
        talk=false;EndEar();nextUp.Clear();
        follow.Stop();bar=false;barPlaced=false;Round(false);
        var editor=(Grid)input.Parent;P<Border>("Editor").Child=null;fullEditor.Child=editor;
        var cards=C<StackPanel>("Cards");P<ScrollViewer>("Results").Content=null;fullCards.Content=cards;
        L("Hint").Margin=fullHint;input.FontSize=L("Hint").FontSize=17;
        w.Content=fullView;w.SizeToContent=SizeToContent.Manual;
        w.WindowStyle=WindowStyle.SingleBorderWindow;w.ResizeMode=ResizeMode.CanResize;w.Topmost=false;w.ShowInTaskbar=true;
        w.MinWidth=680;w.MinHeight=480;w.Width=fullWidth;w.Height=fullHeight;
        w.Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-w.Width)/2;w.Top=SystemParameters.WorkArea.Top+(SystemParameters.WorkArea.Height-w.Height)/2;
        C<CheckBox>("VoiceRun").IsChecked=false;
        Mode("Direct");if(!w.IsVisible)w.Show();w.Activate();
    }
    void Round(bool on){
        if(hwnd==IntPtr.Zero)return;
        int corner=on?2:0;DwmSetWindowAttribute(hwnd,33,ref corner,4); // Windows 11 rounded corners. Older versions ignore it.
        int edge=on?0x00D5CDC8:-1;DwmSetWindowAttribute(hwnd,34,ref edge,4);
    }
    Rect WorkArea(){
        var screen=target!=null?WF.Screen.FromHandle(target.H):WF.Screen.FromPoint(WF.Cursor.Position);
        var source=PresentationSource.FromVisual(w);var a=screen.WorkingArea;
        var scale=source==null||source.CompositionTarget==null?Matrix.Identity:source.CompositionTarget.TransformFromDevice;
        return new Rect(scale.Transform(new Point(a.Left,a.Top)),scale.Transform(new Point(a.Right,a.Bottom)));
    }
    void PlaceBar(int spot=0){
        if(!bar)return;
        var a=WorkArea();double width=w.ActualWidth>100?w.ActualWidth:660,height=w.ActualHeight>40?w.ActualHeight:110;
        barLeft=spot==0||spot==1?a.Left+(a.Width-width)/2:spot==2||spot==4?a.Right-width-20:a.Left+20;
        bool top=spot==1||spot==4||spot==5;
        barBottom=top?a.Top+20+height:a.Bottom-22;
        w.Left=barLeft;w.Top=barBottom-height;barPlaced=true;
    }
    // A click lands on whatever is on top, so the bar steps aside. The action is still refused if anything covers the place.
    void StepAside(IEnumerable<System.Drawing.Point> places,double room=0){
        if(!bar)return;
        var points=places.ToList();
        for(int spot=-1;spot<6;spot++){
            if(spot>=0)PlaceBar(spot);
            Desk.Bounds b;if(!Desk.GetWindowRect(hwnd,out b))return;
            if(!points.Any(p=>p.X>=b.L-12&&p.X<=b.R+12&&p.Y>=b.T-12-room&&p.Y<=b.B+12))return;
        }
    }
    bool BarActive{get{return mic!=null||busy||dispatching||reading||review||correcting||voiceRelease!=null;}}
    void HideBar(){
        if(!bar||BarActive)return;
        talk=false;EndEar();RevokeScreen();QuietNote();Examples();BarState();w.Hide();
    }
    // The app in front when the bar was called. Only its name is noted here. Its controls are read when a task is submitted.
    static bool Usable(Target t){
        return t!=null&&!t.Title.StartsWith("LocalPilot   /   Studio",StringComparison.Ordinal)&&
            !new[]{"SearchHost","SearchApp","StartMenuExperienceHost","ShellExperienceHost","TextInputHost","LockApp","ScreenClippingHost"}.Contains(t.Name);
    }
    void TakeFront(IntPtr front){
        if(front==hwnd&&hwnd!=IntPtr.Zero)return;
        Target t=null;
        try{t=Desk.Current(front);}catch(Exception){}
        if(!Usable(t))try{t=Desk.Windows().FirstOrDefault(Usable);}catch(Exception){t=null;}
        Adopt(t);
    }
    void Adopt(Target t){
        lastApp=t;
        if(t==null&&target==null||Same(t,target))return;
        if(visualTarget!=null)RevokeScreen();
        ClearContext();ClearTurn();target=t;
        L("Pinned").Text=t==null?"Choose a window for screen tasks":t.ToString();L("Target").Text=t==null?"Select a window":t.Title;
        ShowApp();
    }
    // A title can change while typing in an app. The window, process and start time must still be the same.
    void TakeAgain(){
        var t=target??lastApp;if(!bar||t==null)return;
        Adopt(Desk.Windows().FirstOrDefault(x=>x.H==t.H&&x.Pid==t.Pid&&x.Birth==t.Birth));
    }
    // Esc twice within a second stops a task from any app. Only that key is read, and only while something is running.
    readonly DispatcherTimer escTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
    readonly Stopwatch escClock=Stopwatch.StartNew();
    bool bar2Hot,escHeld;long escAt=-5000;
    internal static bool SecondEsc(long now,long before){return now-before<=1000;}
    void WatchEsc(){
        bool down=(GetAsyncKeyState(0x1B)&0x8000)!=0;
        bool edge=down&&!escHeld;escHeld=down;
        if(!busy&&!dispatching&&mic==null){escAt=-5000;return;}
        if(!edge)return;
        long now=escClock.ElapsedMilliseconds;
        if(SecondEsc(now,escAt)){escAt=-5000;Stop();}else escAt=now;
    }
    // One tap starts a conversation: speak, get the result, speak again. It ends after ten quiet seconds,
    // a second tap, Esc, Stop or typing.
    bool talk,followUp;int misses,barTouch,touchMark;
    void TapTalk(){
        misses=0;
        // During a task the button turns listening for changes on or off. It does not cancel the task.
        if(busy||dispatching||review||correcting){talk=!talk;if(!talk)EndEar();else{earFailed=false;EarTick();}return;}
        if(voiceRelease!=null){CancelVoiceShortcut();followUp=false;Speak();return;}
        if(mic==null){followUp=false;Speak();return;}
        // A tap while it is opening means "listen", not "stop".
        if(mic.Draining||!mic.Loaded||!listening.IsRunning||listening.ElapsedMilliseconds<1500&&!mic.HasSpeech)return;
        if(mic.HasSpeech||mic.Speaking){mic.Finish();return;}
        talk=false;Reset();
    }
    void TalkAgain(){
        if(!talk||!bar||!w.IsVisible||settingUp||BarActive||pending!=null||!voiceAllowed||mode!="Direct"||
            (picker!=null&&picker.IsOpen)||(ring!=null&&ring.Visible))return;
        if(ear!=null){
            if(!ear.Speaking&&!ear.Pending)EndEar(); // the normal listener starts on the next tick, once the recognizer is back
            return;
        }
        followUp=true;BeginVoice(false);
    }
    void WarmSpeech(){
        if(!voiceAllowed||simulating)return;
        string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Speech\Voice.exe"),code=language;
        Task.Run(()=>Recognizer.Warm(path,code));
    }
    // Moving the mouse is not taking over. While the bar has the focus, every key or click lands on the bar and is counted,
    // so an unchanged count means the input was only movement. Used only before anything is sent. After an approval every input still cancels.
    internal static bool OnlyMoved(bool barInFront,int touches,int mark){return barInFront&&touches==mark;}
    uint? Settled(uint? stamp){
        if(stamp.HasValue&&Executor.Stamp()!=stamp.Value&&bar&&OnlyMoved(Desk.GetForegroundWindow()==hwnd,barTouch,touchMark))return Executor.Stamp();
        Executor.Unchanged(stamp);return stamp;
    }
    async void BarSpoken(string words,IntPtr origin){
        bool stands=CanApplySpeech(spokenInputStamp,origin)||
            spokenInputStamp.HasValue&&origin==hwnd&&OnlyMoved(Desk.GetForegroundWindow()==hwnd,barTouch,touchMark);
        misses=0;Reset();QuietNote();Examples();TakeAgain();
        if(stands){DispatchSpeech(words,rev,origin);return;}
        // The mouse or keyboard was used in another app while speaking. Keep the words and ask, instead of dropping them.
        int v=rev;
        if(!Approve("Run “"+words+"”?\n"+(target==null?"":"In "+target.Title+"\n")+"You used the mouse or keyboard while speaking.","Check your words","Run it")||v!=rev){
            if(v==rev)Report("Cancelled","Nothing sent.");return;
        }
        await Direct(words,v);
    }
    void Follow(){
        EarTick();if(RunNext())return;
        TalkAgain();
        if(!bar||!w.IsVisible||settingUp||BarActive||(picker!=null&&picker.IsOpen))return;
        var front=Desk.GetForegroundWindow();
        if(front!=IntPtr.Zero&&front!=hwnd&&(target==null||front!=target.H))try{
            var t=Desk.Current(front);if(Usable(t))Adopt(t);
        }catch(Exception){}
        if(front!=hwnd&&!w.IsMouseOver&&noteAge.Elapsed.TotalSeconds>9&&visualTarget==null&&P<UIElement>("Results").Visibility!=Visibility.Visible&&!Matters(L("State").Text))HideBar();
    }
    static bool Matters(string state){
        return new[]{"Which chat","Did you mean","I cannot find","Not sent","Could not","Cannot","I need","Need","Maybe","Check","Paused","Timer","I did not","Microphone"}.Any(x=>state.StartsWith(x,StringComparison.Ordinal));
    }
    void ShowApp(){
        if(barView==null)return;
        P<TextBlock>("AppName").Text=target==null?"No app selected":ShortWords(target.Title,60);
        ImageSource picture=null;
        if(target!=null)try{
            using(var p=Process.GetProcessById(target.Pid))using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(p.MainModule.FileName)){
                picture=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());picture.Freeze();
            }
        }catch(Exception){}
        P<Image>("AppIcon").Source=picture;P<Image>("AppIcon").Visibility=picture==null?Visibility.Collapsed:Visibility.Visible;
    }
    void QuietNote(){if(barView!=null)Show("Note",false);noteAge.Reset();}
    void BarNote(string title,string text){
        if(!bar||mic!=null)return; // the listening row shows progress, and the last result stays readable
        if(title=="Timer finished"&&w.IsLoaded&&!w.IsVisible){w.ShowActivated=false;PlaceBar();w.Show();w.ShowActivated=true;}
        P<TextBlock>("NoteTitle").Text=title;P<TextBlock>("NoteText").Text=text;
        P<System.Windows.Shapes.Shape>("Dot").Fill=Paint(Matters(title)?"#D2691E":"#0E7A6B");
        Show("Note",true);noteAge.Restart();
    }
    void BarState(){
        if(!bar)return;
        bool working=(busy||dispatching||reading)&&!review&&!yourTurn;
        Show("Hear",mic!=null||ear!=null);if(mic!=null&&!followUp)Show("Note",false);
        Show("Working",working);P<ProgressBar>("Working").IsIndeterminate=working;
        Show("Halt",BarActive);
        Show("Results",!review&&L("QuickTitle").Text!="Task agents"&&C<StackPanel>("Cards").Children.Count>0);
        Show("Entry",!review);Show("Screen",!review);P<Button>("App").IsEnabled=P<Button>("More").IsEnabled=!review;
        var talk=P<Button>("Talk");bool on=mic!=null||ear!=null;talk.Content=on?"\uE73E":"\uE720";talk.Background=Paint(on?"#BFE8DF":"#EDF1F2");
        talk.ToolTip=ear!=null?"Stop listening for changes":mic!=null?"Finish speaking":BarActive?"Say a change":"Speak a task";
        var screen=P<Button>("Screen");screen.Content=B("Visual").Content;screen.Background=visualTarget==null?Brushes.Transparent:Paint("#FDEBE6");
    }
    void BarPulse(double level){
        phase.Text=mic.Draining?"Working out the words…":!mic.Loaded||!listening.IsRunning?"Getting ready…":mic.Speaking?"Hearing you":followUp?"Listening for the next task":"Listening. Pause when you are done.";
        int i=0;foreach(Border b in P<StackPanel>("Levels").Children){b.Height=5+Math.Min(17,level*(i==2?26:i%2==1?20:14));i++;}
    }
    // Called by the shortcuts, the tray icon and a second launch.
    async void CallUp(bool listen){
        if(closing)return;
        if(settingUp){w.WindowState=WindowState.Normal;w.Activate();return;}
        if(!bar){if(!review&&mic==null)Summon();else w.Activate();return;}
        var front=Desk.GetForegroundWindow();
        bool showing=w.IsVisible&&front==hwnd;
        if(review){w.Activate();return;}
        if(mic!=null){if(!w.IsActive)w.Activate();if(listen)TapTalk();return;}
        if(voiceRelease!=null){CancelVoiceShortcut();return;}
        if(showing&&!listen){if(!BarActive)HideBar();return;}
        if(!BarActive){
            TakeFront(front);
            if(!showing){QuietNote();Examples();PlaceBar();}
        }
        if(!w.IsVisible)w.Show();
        BarState();Summon();WarmSpeech();Task.Run((Action)InstalledApps.Refresh);
        if(listen&&BarActive&&!talk&&voiceAllowed){TapTalk();return;}
        if(!listen||BarActive||!voiceAllowed||!registered||selectedDevice==null)return;
        int v=rev;
        for(int i=0;i<12&&Desk.GetForegroundWindow()!=hwnd;i++)await Task.Delay(30);
        if(v==rev&&!BarActive&&Desk.GetForegroundWindow()==hwnd&&mode=="Direct"){followUp=false;RequestVoiceShortcut();}
    }
    static bool OpenKeysDown(){
        // Only the letters that can open LocalPilot, while the shortcut is being released.
        return new[]{0x50,0x59,0x55,0x49,0x42,0x4B,0x4A,0x4C}.Any(k=>GetAsyncKeyState(k)<0);
    }
    // A key-up counts as input. Acting on key-down would make LocalPilot see its own Enter as the user taking over.
    async void WhenReleased(Action act){
        int v=rev;var answer=barAnswer;var clock=Stopwatch.StartNew();
        while(new[]{0x0D,0x11,0x10,0x12}.Any(k=>GetAsyncKeyState(k)<0)){
            await Task.Delay(15);
            if(clock.Elapsed.TotalSeconds>3)return;
        }
        await Task.Delay(20);
        if(v==rev&&answer==barAnswer&&!closing&&w.IsActive)act();
    }
    bool BarKey(KeyEventArgs e){
        if(!bar)return false;
        if(barAnswer!=null){
            if(e.Key==Key.Escape){barAnswer(false);return true;}
            if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control&&!e.IsRepeat){WhenReleased(()=>{if(barAnswer!=null)barAnswer(true);});return true;}
            return false;
        }
        if(e.Key==Key.Escape){if(mic!=null&&!busy&&!dispatching){talk=false;Reset();HideBar();}else if(BarActive)Stop();else HideBar();return true;}
        return false;
    }
    // Same checks as the review window: it names the target, expires after 40 seconds, and Stop or any change cancels it.
    bool BarReview(string text,string header,string action,TextBox correction,FrameworkElement preview){
        if(!w.IsVisible){PlaceBar();w.Show();}
        if(carried!="")text=carried+"\n"+text;
        int current=rev;var clock=Stopwatch.StartNew();bool ok=false;var frame=new DispatcherFrame(true);
        var stack=new StackPanel();
        stack.Children.Add(new TextBlock{Text=header,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
        stack.Children.Add(new ScrollViewer{MaxHeight=210,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false,
            Content=new TextBlock{Text=text.Replace("\n\n","\n"),TextWrapping=TextWrapping.Wrap,LineHeight=21,Foreground=Paint("#2C3A40")}});
        if(preview!=null)stack.Children.Add(preview);
        if(correction!=null){correction.Margin=new Thickness(0,10,0,0);stack.Children.Add(correction);}
        var row=new DockPanel{Margin=new Thickness(0,12,0,0),LastChildFill=true};
        var yes=new Button{Style=(Style)barView.FindResource("solid"),Content=action,ToolTip="Ctrl+Enter"};
        var no=new Button{Style=(Style)barView.FindResource("solid"),Content="Cancel",Background=Paint("#EDF1F2"),Foreground=Paint("#1A2328"),Margin=new Thickness(0,0,8,0)};
        DockPanel.SetDock(yes,Dock.Right);DockPanel.SetDock(no,Dock.Right);row.Children.Add(yes);row.Children.Add(no);
        row.Children.Add(new TextBlock{Text="Ctrl+Enter to approve, Esc to cancel. "+shortcut+" stops.",Foreground=Paint("#5B6A70"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        stack.Children.Add(row);
        barAnswer=yesPlease=>{
            if(!frame.Continue)return;
            if(yesPlease&&current==rev&&clock.Elapsed.TotalSeconds<40)try{acceptedInput=Executor.Stamp();ok=true;}catch(Exception){ok=false;}
            frame.Continue=false;
        };
        var answer=barAnswer;
        yes.Click+=(s,e)=>answer(true);no.Click+=(s,e)=>answer(false);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
        timer.Tick+=(s,e)=>{if(current!=rev||closing||clock.Elapsed.TotalSeconds>=40)frame.Continue=false;};
        try{
            P<Border>("Review").Child=stack;Show("Review",true);Show("Note",false);BarState();
            timer.Start();no.Focus();
            Dispatcher.PushFrame(frame);
        }finally{
            timer.Stop();barAnswer=null;P<Border>("Review").Child=null;Show("Review",false);
        }
        if(w.IsActive)input.Focus();
        return ok&&rev==current&&clock.Elapsed.TotalSeconds<40;
    }
    void BarAnswerCard(string text){
        var cards=C<StackPanel>("Cards");cards.Children.Clear();L("QuickTitle").Text="Answer";
        cards.Children.Add(new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,FontSize=15,Foreground=Paint("#1A2328")});
        cards.Children.Add(new TextBlock{Text="Answered on this PC. Check important details.",FontSize=12,Foreground=Paint("#5B6A70"),Margin=new Thickness(3,8,0,0)});
        QuietNote();BarState();
    }
    void BarMenu(){
        var m=new ContextMenu{PlacementTarget=P<Button>("More"),Placement=System.Windows.Controls.Primitives.PlacementMode.Top};
        Action<string,bool,Action> add=(name,on,act)=>{var i=new MenuItem{Header=name,IsChecked=on,Padding=new Thickness(8,6,8,6)};i.Click+=(s,e)=>act();m.Items.Add(i);};
        add("English",language=="en",()=>PickLanguage("en"));add("हिन्दी",language=="hi",()=>PickLanguage("hi"));add("ગુજરાતી",language=="gu",()=>PickLanguage("gu"));
        m.Items.Add(new Separator());
        add("What can I ask?",false,()=>{Examples();L("QuickTitle").Text="Things to try";BarState();});
        add("Microphone and shortcut setup",false,OpenSetup);
        add("Open the full window",false,LeaveBar);
        m.Items.Add(new Separator());
        add("Quit LocalPilot",false,()=>w.Close());
        m.IsOpen=true;
    }
    void PickLanguage(string code){Switch(code);QuietNote();}
    void FirstShown(object sender,EventArgs e){
        w.ContentRendered-=FirstShown;MakeTray();
        if(!bar)return;
        Round(true);PlaceBar();Summon();QuietNote();WarmSpeech();Task.Run((Action)InstalledApps.Refresh);
        if(voiceAllowed&&registered&&selectedDevice!=null)RequestVoiceShortcut();
        else if(!registered)Status("Another LocalPilot is open","Close it so the shortcuts and Stop work here.");
    }
    void MakeTray(){
        tray=new WF.NotifyIcon{Text="LocalPilot. "+(bar2Hot?"Ctrl+Shift+Space":voiceHot?"Ctrl+Alt+Space":directKey)+" opens it.",Visible=true};
        try{tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);}catch(Exception){tray.Icon=System.Drawing.SystemIcons.Application;}
        var menu=new WF.ContextMenuStrip();
        menu.Items.Add("Open LocalPilot",null,(s,e)=>CallUp(false));
        menu.Items.Add("Open the full window",null,(s,e)=>{if(!settingUp&&!BarActive){if(bar)LeaveBar();else w.Activate();}});
        menu.Items.Add("Quit",null,(s,e)=>w.Close());
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(s,e)=>{if(e.Button==WF.MouseButtons.Left)CallUp(false);};
        w.Closed+=(s,e)=>{tray.Visible=false;tray.Dispose();};
    }
}
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Speech.Recognition;
using System.Reflection;
namespace LocalPilot {
internal sealed partial class Shell {
    Window w; TextBox input; ListBox list; CheckBox model,watch,live;
    Stopwatch liveTime=new Stopwatch();
    DispatcherTimer heartbeat=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    Target target; CancellationTokenSource cancel=new CancellationTokenSource();
    Ring ring; SpeechSession mic; string mode="Find";
    IntPtr hwnd; bool registered,busy,closing,scanning,reading,review;
    bool initial=true; int rev;string shortcut="Ctrl+Alt+F8";
    DispatcherTimer refresh=new DispatcherTimer{Interval=TimeSpan.FromSeconds(System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline?4:2)};
    T C<T>(string n) where T:class{return w.FindName(n) as T;}
    TextBlock L(string n){return C<TextBlock>(n);}
    Button B(string n){return C<Button>(n);}
    static Brush Paint(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
    void On(string n,Action action){B(n).Click+=(s,e)=>action();}
    void Status(string state,string msg){
        L("State").Text=state;L("Status").Text=msg;L("Status").ToolTip=msg;
        L("Clock").Text=DateTime.Now.ToString("HH:mm:ss");
        BarNote(state,msg);Footer();
    }
    void Footer(){
        bool streaming=live.IsChecked==true;
        L("Foot").Text=(streaming?"●  Live text  ·  "+Math.Max(0,60-(int)liveTime.Elapsed.TotalSeconds)+"s":reading?"Reading window":visualTarget!=null?"Screen scope · "+visualTarget.Name:watch.IsChecked==true?"Watching controls":"Screen off")+"   ·   "+(mic==null&&ear==null?"Microphone off":paused?"Actions paused · Mic on":"Listening")+TimerSuffix();
        L("Foot").Foreground=Paint(streaming||reading||mic!=null?"#A02F1F":"#486867");
        L("MicTitle").Text=mic==null?"Speak":mic.Draining?"Wait":"Finish";
        B("Mic").Background=Paint(mic==null?"#EBF0EF":"#FFDBCF");
        BarState();
    }
    int Reset(){
        CancelVoiceShortcut();
        ClearTurn();
        if(visualTarget==null&&live.IsChecked!=true)HideFlag();
        ClearContext();labTarget=null;dispatching=false;endingSession=false;LoopEnd();rev++;cancel.Cancel();cancel=new CancellationTokenSource();busy=false;reading=false;
        if(ring!=null){ring.Close();ring=null;}
        EndSketch();
        if(mic!=null){var m=mic;mic=null;try{m.Dispose();}catch{}}
        Footer();return rev;
    }
    void Stop(){
        openQuestion=null;talk=false;EndEar();nextUp.Clear();paperwork=null;carried="";goalSoFar=null;leaveAlone.Clear();
        SessionMemory.Clear();
        CancelClock();
        RevokeScreen();if(picker!=null)picker.IsOpen=false;
        live.IsChecked=false;watch.IsChecked=false;Reset();target=null;
        L("Pinned").Text="Choose a window for screen tasks";B("Pin").ToolTip=null;
        L("Target").Text="Select a window";B("Choose").ToolTip=null;
        Fill(new List<Item>());
        input.Clear();
        if(mode=="Direct"){Examples();Status("Stopped","Pending work cancelled. Any request already sent may still open.");return;}
        Status("Stopped","Pending work cancelled. Check any action already sent. Select the window again to rescan.");
    }
    void Mode(string name){
        live.IsChecked=false;
        Reset();mode=name;
        bool direct=name=="Direct";B("Loop").Content=direct?"Hands-free":"Voice loop";
        if(direct)watch.IsChecked=false;
        C<Border>("Quick").Visibility=C<CheckBox>("VoiceRun").Visibility=direct?Visibility.Visible:Visibility.Collapsed;
        C<Border>("Explorer").Visibility=C<CheckBox>("AutoGuide").Visibility=direct?Visibility.Collapsed:Visibility.Visible;
        foreach(var key in new[]{"Direct","Find","Run","Draft","Ask"}){
            B(key).Background=Paint(key==name?"#133A41":"#E9EFEE"); B(key).Foreground=Paint(key==name?"White":"#34555B");
        }
        bool find=name=="Find",run=name=="Run";
        L("Eyebrow").Text=find?"01    /    GUIDE":run?"02    /    WORKFLOW":"03    /    VOICE";
        L("Headline").Text=find?"Find a control":run?"Run steps":"Dictate a draft";
        L("Sub").Text=find?"Point to a label without clicking.":run?"Check every step before it runs.":"Speak or type into an empty field.";
        L("Hint").Text=find?"What are you looking for?":run?"Turn on Focus mode then click Increase":"Select an empty edit field and write one line here.";
        B("Go").Content=find?"Highlight    →":run?"Review steps    →":"Review draft    →";
        L("Tip").Text=find?"Double-click a control to find it.":run?"Double-click to add a supported step.":"Select an empty Edit field for the draft.";
        if(name=="Ask"){
            L("Eyebrow").Text="04    /    OFFLINE AI";L("Headline").Text="Ask this window";
            L("Sub").Text="Ask about controls and optional screen text.";
            L("Hint").Text="Which settings are turned on?";B("Go").Content="Ask locally    →";
            L("Tip").Text="Click Screen off to allow text for 60 seconds.";
        }
        if(direct){
            L("Eyebrow").Text=Command.LocalOnly?"OFFLINE    /    VOICE CONTROL":"VOICE CONTROL    /    09";
            L("Headline").Text="Say a task";
            L("Sub").Text="Type a task, or enable Auto actions and choose Hands-free.";
            L("Hint").Text="Try “think through how to plan my week”";
            Examples();
        }
        input.Clear();
        if(direct){PreviewDirect();input.Focus();}
        if(!initial)Status("Mode changed",L("Hint").Text);
        initial=false;
    }
    void Fill(List<Item> rows){
        var old=list.SelectedItem as Item;
        list.ItemsSource=rows;
        if(old!=null)list.SelectedItem=rows.FirstOrDefault(x=>x.Key==old.Key);
        L("Total").Text="ITEMS   /   "+rows.Count;
        C<StackPanel>("Empty").Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        L("EmptyTitle").Text=target==null?"No window selected":"No controls listed";
        L("EmptyText").Text=target==null?"Choose an open app to see its\nbuttons and fields here.":"Refresh the window or use Read text to look for visible words.";
    }
    void Select(Target t){
        live.IsChecked=false;watch.IsChecked=false;RevokeScreen();Reset();target=t;
        L("Pinned").Text=t==null?"Choose a window for screen tasks":t.ToString();
        B("Pin").ToolTip=L("Pinned").Text;
        L("Target").Text=t==null?"Select a window":t.Title;B("Choose").ToolTip=t==null?"Select window":t.ToString();
        Fill(new List<Item>());if(t!=null)Scan(false);else Status("Window disconnected","Screen access is off.");
    }
    void Picker(){
        live.IsChecked=false;
        Reset();
        int pv=rev;var popup=picker=new ContextMenu{PlacementTarget=bar?P<Button>("App"):B(mode=="Direct"?"Pin":"Choose"),Placement=bar?System.Windows.Controls.Primitives.PlacementMode.Top:System.Windows.Controls.Primitives.PlacementMode.Bottom,MaxWidth=520,MaxHeight=420,MinWidth=310};
        foreach(var a in Desk.Windows()){
            var pick=a;
            var m=new MenuItem{Header=new TextBlock{Text=pick.ToString(),MaxWidth=445,TextTrimming=TextTrimming.CharacterEllipsis},Padding=new Thickness(9,7,9,7)};
            m.Click+=(s,e)=>{if(pv!=rev)return;if(bar)Adopt(pick);else Select(pick);};popup.Items.Add(m);
        }
        var clear=new MenuItem{Header="Disconnect window"};clear.Click+=(s,e)=>{if(pv!=rev)return;if(bar)Adopt(null);else Select(null);};popup.Items.Add(clear);popup.IsOpen=true;
    }
    async void Scan(bool passive){
        if(!passive)live.IsChecked=false;
        if(target==null){if(!passive)Status("Choose a window","Open Practice or choose an existing app.");return;}
        if(passive&&(busy||scanning||mic!=null||review))return;
        int v=passive?rev:Reset();var t=target;var ct=cancel.Token;
        scanning=true;
        if(!passive)Status("Reading controls",t.Name);
        try{
            var rows=await Task.Run(()=>Observation.Take(t,false,ct).Controls,ct);if(v!=rev||ct.IsCancellationRequested)return;
            Fill(rows);if(!passive)Status("Window connected",rows.Count+" named controls found. "+L("Tip").Text);
        }catch(Exception ex){if(v==rev){watch.IsChecked=false;Status("Scan paused",ex.Message);}}
        finally{scanning=false;}
    }
    async void Practice(){
        RevokeScreen();live.IsChecked=false;
        int v=Reset();
        try{
            using(var p=Process.Start(Assembly.GetExecutingAssembly().Location,"--practice")){
                for(int n=0;n<32;n++){
                    await Task.Delay(125);if(v!=rev)return;
                    Target t=Desk.Windows().FirstOrDefault(x=>x.Pid==p.Id);if(t==null)continue;
                    Mode("Run");input.Text="Turn on Focus mode then click Increase";
                    Select(t);w.Activate();return;
                }
            }
            Status("Practice","Choose the practice window manually.");
        }catch(Exception ex){Status("Practice unavailable",ex.Message);}
    }
    async void Read(){
        live.IsChecked=false;
        if(target==null){Status("Choose a window","First select a visible window.");return;}
        var t=target;watch.IsChecked=false;int v=Reset();
        if(MessageBox.Show(w,"Read text once from “"+t.Title+"” using Windows OCR? The entire selected window may contain private text. The image stays in memory. Avoid sensitive apps.","Read selected window",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK||rev!=v)return;
        var ct=cancel.Token;reading=busy=true;Status("Reading window","Recognizing text on this device…");
        try{
            var rows=(await Observe(t,v,ct,true)).Text;if(v!=rev)return;
            Fill(rows);Status("Windows OCR",rows.Count+" lines found. Double-click a line to locate it. This list is guide only.");
        }catch(Exception ex){if(v==rev)Status("Read failed",ex.Message);}
        finally{if(v==rev){Reset();}}
    }
    async void LiveFrame(){
        if(live.IsChecked!=true||busy||scanning||target==null||review||mic!=null||liveTime.Elapsed.TotalSeconds>=60)return;
        var ct=cancel.Token;int v=rev;var t=target;scanning=true;
        try{
            var rows=(await Observe(t,v,ct,true)).Text;
            if(v!=rev||live.IsChecked!=true)return;
            Fill(rows);
            Status("Live text",rows.Count+" lines from "+t.Name+". Double-click to locate a line. Stop ends capture.");
        }catch(Exception ex){
            if(v==rev){live.IsChecked=false;Status("Capture ended",ex.Message);}
        }finally{scanning=false;}
    }
    void LiveStart(){
        RevokeScreen();
        if(target==null||!registered){live.IsChecked=false;Status("Capture unavailable","Select a window and make sure global Stop is available.");return;}
        watch.IsChecked=false;
        int v=Reset();
        if(MessageBox.Show(w,"Read “"+target.Title+"” every two seconds (four on battery) for one minute? Windows OCR processes the selected window in memory. Avoid sensitive content. "+shortcut+" stops capture.","Live text · LocalPilot",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes||v!=rev){
            live.IsChecked=false;return;
        }
        liveTime.Restart();refresh.Start();heartbeat.Start();Footer();LiveFrame();
    }
    void Row(){
        var a=list.SelectedItem as Item;if(a==null)return;
        if(a.Kind=="Text"){Locate(a);return;}
        if(mode=="Run"){
            if(a.Kind!="Button"&&a.Kind!="CheckBox"&&a.Kind!="TabItem"&&a.Kind!="RadioButton"){Status("Guide only","Use buttons, checkboxes, tabs or radio choices.");return;}
            input.Text+=(input.Text.Trim()==""?"":" then ")+(a.Kind=="Button"?"click ":a.Kind!="CheckBox"?"select ":a.State=="On"?"turn off ":"turn on ")+a.Name;return;
        }
        if(mode=="Ask"){input.Text="What does "+a.Name+" mean?";return;}
        if(mode=="Draft"){Status("Field selected",a.Name+" · Only empty editable fields are supported.");return;}
        input.Text=a.Name;Submit();
    }
    async void Locate(Item row){
        live.IsChecked=false;
        if(target==null)return;
        var t=target;int v=Reset();var ct=cancel.Token;
        try{
            busy=true;Status("Checking text","Rechecking the chosen line on this window.");
            if(visualTarget==null&&(!Approve("Check this line with one new local snapshot of "+t.Title+"?","Read screen text","Read once")||v!=rev))return;
            uint stamp=Executor.Stamp();
            var fresh=(await Observe(t,v,ct,true)).Text;if(v!=rev)return;
            Executor.Unchanged(stamp);
            var a=Desk.Fresh(fresh,row);reading=false;await Mark(t,a,v);
        }catch(Exception ex){if(v==rev)Status("Read again",ex.Message);}
        finally{if(v==rev){busy=reading=false;Footer();}}
    }
    async Task Mark(Target t,Item a,int v,bool suggested=false){
        Desk.Check(t);Desk.SetForegroundWindow(t.H);
        await Task.Delay(145);if(v!=rev)return;
        if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Bring the selected window to the front and try again.");
        ring=new Ring(a.Area);ring.Show();
        Status(suggested?"Suggested match":"Highlighted",a.Name+" · No click sent.");
    }
    bool Approve(string text,string header=null,string action=null,TextBox correction=null,FrameworkElement preview=null){
        if(review||settingUp||closing)return false;
        EndVoiceForReview();
        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        w.Activate();review=true;
        try{
            if(bar)return BarReview(text,header??"Review request",action??"Run once",correction,preview);
            var dialog=new Window{Owner=w,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title="LocalPilot  /  Review",ShowInTaskbar=false,Topmost=true, // a later goal step opens while the target app is in front
               
                Background=Paint("#F3F5F4"),Width=510,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,FontFamily=w.FontFamily,FontSize=14};
            var pane=new StackPanel{Margin=new Thickness(23)};
            var stack=new StackPanel{Margin=new Thickness(4)};
            stack.Children.Add(new TextBlock{Text=header??(mode!="Draft"?"Review workflow":"Review draft"),FontWeight=FontWeights.SemiBold,FontSize=24,Foreground=Paint("#133A41")});
            stack.Children.Add(new TextBlock{Text="Only approve if the window and intended effects match.",Margin=new Thickness(0,6,0,16),Foreground=Paint("#335455")});
            var content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Paint("#133A41"),FontSize=15,LineHeight=24};
            var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Min(260,SystemParameters.WorkArea.Height*.38)};
            var card=new Border{Background=Brushes.White,Padding=new Thickness(16),CornerRadius=new CornerRadius(12),Child=scroll};stack.Children.Add(card);
            if(preview!=null)stack.Children.Add(preview);
        if(correction!=null){
            stack.Children.Add(new TextBlock{Text="Check or edit the words before searching",Margin=new Thickness(0,12,0,5),FontWeight=FontWeights.SemiBold});
            stack.Children.Add(correction);
        }
            stack.Children.Add(new TextBlock{Text="Stop cancels pending steps. It cannot undo a submitted action.",FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=Paint("#7A4535"),Margin=new Thickness(0,14,0,20)});
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            var style=(Style)w.FindResource(typeof(Button));
            var no=new Button{Style=style,Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,10,0),MinWidth=95};
            var clock=Stopwatch.StartNew();int current=rev;
            var yes=new Button{Style=style,Background=Paint("#106D60"),Foreground=Brushes.White,Content=action??(mode!="Draft"?"Run once":"Insert draft"),MinWidth=124};
            yes.Click+=(s,e)=>{if(current==rev&&clock.Elapsed.TotalSeconds<40){try{acceptedInput=Executor.Stamp();dialog.DialogResult=true;}catch{dialog.DialogResult=false;}}};actions.Children.Add(no);actions.Children.Add(yes);stack.Children.Add(actions);
            pane.Children.Add(stack);dialog.Content=pane;
            var timeout=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
            
            timeout.Tick+=(s,e)=>{if(current!=rev||clock.Elapsed.TotalSeconds>=40)dialog.Close();};
            dialog.Loaded+=(s,e)=>{no.Focus();timeout.Start();};dialog.Closed+=(s,e)=>timeout.Stop();
            return dialog.ShowDialog()==true&&rev==current&&clock.Elapsed.TotalSeconds<40;
        }
        finally{review=false;BarState();}
    }
    async void Submit(){
        if(review)return;
        if(mic!=null){Speak();return;}
        live.IsChecked=false;
        var chosen=list.SelectedItem as Item;
        string text=input.Text.Trim();int v=Reset();
        if(mode=="Direct"&&TypedCorrection(text))return;
        if(mode=="Direct"){await Direct(text,v);return;}
        if(target==null){Status("Choose a window","Use Window explorer or open Practice first.");return;}
        if(text==""){Status("Add a request",L("Hint").Text);return;}
        var t=target;var ct=cancel.Token;busy=true;
        try{
            uint stamp=Executor.Stamp();
            if(mode=="Ask"){await AnswerWindow(t,text,v,ct);return;}
            Status("Checking window","Reading fresh names and states…");
            var observed=await Observe(t,v,ct);
            var rows=observed.Controls;
            if(mode=="Find"){
                string query=Request.Parse(Phrases.Translate(text,rows)).Label;
                if(observed.Visual){
                    var candidate=Grounding.Locate(query,rows,observed.Text);
                    var check=await Observe(t,v,ct);
                    var next=Grounding.Locate(query,check.Controls,check.Text);
                    Desk.Fresh(new List<Item>{next},candidate);Executor.Unchanged(stamp);
                    await Mark(t,next,v,next.Kind=="Text"||!next.Name.Equals(query,StringComparison.OrdinalIgnoreCase));return;
                }
                int i=Desk.Match(rows,query);bool suggested=i<0;
                if(i==-2)throw new Exception("Several controls match. Choose a more specific label.");
                if(i<0&&model.IsChecked==true&&rows.Count>0){
                    Status("Matching locally","Comparing the request with named controls on this PC.");
                    try{i=await Task.Run(()=>Intelligence.Match(query,rows,ct));}
                    catch{throw new Exception("Smart matching unavailable. Check the Language folder or use an exact label.");}
                    if(v!=rev)return;
                }
                if(i<0)throw new Exception("No matching control. Try Read text for a visible label.");
                var fresh=(await Observe(t,v,ct)).Controls;Executor.Unchanged(stamp);
                var a=Desk.Fresh(fresh,rows[i]);Fill(fresh);list.SelectedItem=a;list.ScrollIntoView(a);await Mark(t,a,v,suggested);return;
            }
            if(!registered)throw new Exception("Global Stop is unavailable. Close other instances and restart.");
            if(mode=="Run"){
                var steps=Flow.Plan(t,Phrases.Translate(text,rows),rows);
                var result=await PerformPlan(t,steps,observed,v,ct,false,stamp);
                if(v==rev)Status("Review result",result);
                return;
            }
            if(chosen==null||chosen.Kind!="Edit")throw new Exception("Select an empty Edit field in the explorer.");
            Desk.Fresh(rows,chosen);
            string block=Desk.Block(t,chosen,"write");if(block!="")throw new Exception(block);
            if(!Approve(t.Name+"   /   "+t.Title+"\n\nInsert this line in the empty field "+chosen.Name+" without Enter\n\n"+text)||v!=rev){
                if(v==rev)Status("Review cancelled","Nothing sent.");return;
            }
            stamp=await ReturnToTarget(t,ct);
            string draft=await Task.Run(()=>Executor.Dispatch(t,chosen,"write",text,stamp,ct),ct);
            if(v==rev&&!ct.IsCancellationRequested)Status("Review result",draft);
        }catch(Exception ex){if(v==rev)Status("Paused",ex.Message);}
        finally{if(v==rev){busy=false;Footer();}}
    }
    void Activate(){
        hwnd=new WindowInteropHelper(w).Handle;
        foreach(var key in new[]{System.Windows.Forms.Keys.K,System.Windows.Forms.Keys.J,System.Windows.Forms.Keys.L}){
            if(Desk.RegisterHotKey(hwnd,19,0x4003,(int)key)){directKey="Ctrl+Alt+"+key;break;}
        }
        voiceHot=Desk.RegisterHotKey(hwnd,18,0x4003,(int)System.Windows.Forms.Keys.Space);
        bar2Hot=Desk.RegisterHotKey(hwnd,21,0x4006,(int)System.Windows.Forms.Keys.Space); // Ctrl+Shift+Space
        for(int f=8;f<=10;f++){
            registered=Desk.RegisterHotKey(hwnd,17,0x4003,(int)System.Windows.Forms.Keys.F8+(f-8));
            if(registered){shortcut="Ctrl+Alt+F"+f;break;}
        }
        HwndSource.FromHwnd(hwnd).AddHook(Hot);
        escTimer.Tick+=(s,e)=>WatchEsc();escTimer.Start();
        RefreshKeys();
    }
    void RefreshKeys(){
        bool hold=SetupPushToTalk();
        L("Hot").Text=(directKey==""?"":directKey+" Direct   ")+(registered?shortcut+" Stop":"Guide only")+
            (voiceHot?"   Ctrl+Alt+Space Voice":"   F4 Speak")+(hold?"   Ctrl+Alt+F6 Hold":"");
    }
    IntPtr Hot(IntPtr h,int m,IntPtr p,IntPtr l,ref bool handled){
        if(m==Shortcut.Wake){CallUp(true);handled=true;return IntPtr.Zero;}
        if(m==0x312&&settingUp){if(p.ToInt32()==17)EndTest("Test stopped. Microphone off.");handled=true;return IntPtr.Zero;}
        if(m==0x312&&p.ToInt32()==19){CallUp(false);handled=true;return IntPtr.Zero;}
        if(m==0x312&&p.ToInt32()==18){if(bar)CallUp(true);else RequestVoiceShortcut();handled=true;return IntPtr.Zero;}
        if(m==0x312&&p.ToInt32()==21){if(bar)CallUp(true);else RequestVoiceShortcut();handled=true;return IntPtr.Zero;}
        if(m==0x312&&p.ToInt32()==PushId){PressToTalk();handled=true;return IntPtr.Zero;}
        if(m==0x312&&p.ToInt32()==17){Stop();handled=true;}return IntPtr.Zero;
    }
    void Connect(){
        list=C<ListBox>("Items");input=C<TextBox>("Input");watch=C<CheckBox>("Watch");live=C<CheckBox>("Live");model=C<CheckBox>("Model");
        On("Pin",Picker);On("Visual",ToggleScreen);screenTimer.Tick+=(s,e)=>ScreenTick();
        On("VoiceLab",()=>HumanLab());On("Direct",()=>Mode("Direct"));On("Choose",Picker);On("Practice",Practice);On("Stop",Stop);On("Read",Read);
        On("Refresh",()=>{if(target==null)Picker();else Scan(false);});
        On("Ask",()=>Mode("Ask"));On("Loop",VoiceLoop);On("Find",()=>Mode("Find"));On("Run",()=>Mode("Run"));On("Draft",()=>Mode("Draft"));
        On("Go",Submit);On("Clear",()=>{live.IsChecked=false;Reset();input.Clear();if(mode=="Direct"){Examples();input.Focus();}Status("Cleared","Type or speak a new request.");});On("Mic",Speak);
        On("Help",()=>MessageBox.Show(w,"Direct accepts explicit tasks. Press Enter to submit. Unknown requests stay local. "+(Command.LocalOnly?"Websites and browser launches are blocked.":"Web destinations need review.")+" New notes need review.\n\nChoose a window for typed controls or an offline question such as “ask window what is selected?”. Screen off enables a separate 60-second permission prompt for local snapshots of this window. Stop revokes permission.\n\nHands-free listens for up to a minute. Enable Auto actions for spoken commands. Pause keeps the mic on. Say stop or use "+shortcut+" to cancel pending tasks.\n\nPractice opens a disposable window. Run steps reviews the checkbox and counter together. Find highlights. Dictate writes one reviewed line to an empty field. Ask AI uses local evidence.\n\nहिन्दी   फोकस मोड चालू करो     ગુજરાતી   ફોકસ મોડ ચાલુ કરો","LocalPilot · Quick help"));
        list.MouseDoubleClick+=(s,e)=>Row();
        input.TextChanged+=(s,e)=>{if(!fromSpeech){if(input.IsKeyboardFocused){talk=false;RememberTyped();}Reset();if(bar&&input.IsKeyboardFocused){QuietNote();Examples();BarState();}}PreviewDirect();L("Count").Text=input.Text.Length+" / 500";L("Hint").Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
        w.PreviewKeyDown+=(s,e)=>{if(settingUp){if(e.Key==Key.Escape){EndTest("Microphone off.");e.Handled=true;}return;}if(BarKey(e)){e.Handled=true;return;}if(e.Key==Key.Escape){Stop();e.Handled=true;}else if(e.Key==Key.F4&&!e.IsRepeat&&Keyboard.Modifiers==ModifierKeys.None){Speak();e.Handled=true;}else if(e.Key==Key.Enter&&(Keyboard.Modifiers==ModifierKeys.Control||(mode=="Direct"&&input.IsKeyboardFocused&&Keyboard.Modifiers==ModifierKeys.None))&&!e.IsRepeat){WhenReleased(Submit);e.Handled=true;}};
        watch.Checked+=(s,e)=>{live.IsChecked=false;if(target==null){watch.IsChecked=false;Status("Select a window","Choose a window to watch.");return;}refresh.Start();Footer();};
        watch.Unchecked+=(s,e)=>{refresh.Stop();Footer();};
        live.Checked+=(s,e)=>LiveStart();
        live.Unchecked+=(s,e)=>{HideFlag();refresh.Stop();heartbeat.Stop();liveTime.Reset();Reset();Fill(new List<Item>());Status("Live text off","Window capture is off. Refresh to read named controls.");};
        heartbeat.Tick+=(s,e)=>{if(liveTime.Elapsed.TotalSeconds>=60)live.IsChecked=false;else Footer();};
        refresh.Tick+=(s,e)=>{if(live.IsChecked==true)LiveFrame();else Scan(true);};
        model.IsChecked=Intelligence.HasModel;model.IsEnabled=Intelligence.HasModel;
        model.Unchecked+=(s,e)=>Reset();
        if(!Intelligence.HasReader)B("Ask").ToolTip="Extract the Brain folder for offline answers.";
        w.SourceInitialized+=(s,e)=>Activate();
        w.Closing+=(s,e)=>{CancelClock();UnregisterPushToTalk();};
        w.Closing+=(s,e)=>{closing=true;EndEar();RevokeScreen();EndTest("");heartbeat.Stop();refresh.Stop();Reset();if(registered)Desk.UnregisterHotKey(hwnd,17);if(voiceHot)Desk.UnregisterHotKey(hwnd,18);if(bar2Hot)Desk.UnregisterHotKey(hwnd,21);escTimer.Stop();if(directKey!="")Desk.UnregisterHotKey(hwnd,19);};
        var lines=C<Canvas>("Contours");
        for(int i=0;i<13;i++){
            lines.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M "+(193+i*9)+",166 Q "+(310+i*6)+","+(116-i*3)+" 407,"+(148-i*5)+" C 515,"+(175-i*3)+" 530,"+(87-i*4)+" 617,"+(131-i*5)),Stroke=Paint("#39E3F9C4"),StrokeThickness=.85});
        }
        SetupAudio();
        Mode("Direct");w.Loaded+=(s,e)=>input.Focus();
        if(Thinker.Available&&!Environment.GetCommandLineArgs().Contains("--layout"))w.Loaded+=(s,e)=>Task.Run(()=>Thinker.Warm());
        w.Closed+=(s,e)=>{Thinker.Shutdown();Task.Run(()=>Recognizer.Close()).Wait(3000);};
        Status("Ready for a command","Choose Hands-free to run spoken tasks. Voice test lets you try a command in practice.");
    }
    public static int Start(string[] args){
        try{
            var front=Desk.GetForegroundWindow();
            var app=new System.Windows.Application();var shell=new Shell();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Pilot.xaml"))
                shell.w=(Window)XamlReader.Load(stream);
            var w=shell.w;w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width-10);w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height-10);
            shell.Connect();
            if(args.Contains("--handsfree-test")){
                w.Loaded+=(s,e)=>w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>shell.Lab(true)));
            }else shell.InitSetup(args);
            if(!args.Contains("--layout")&&!args.Contains("--handsfree-test")){
                w.ContentRendered+=shell.FirstShown;
                if(!args.Contains("--full")){
                    shell.TakeFront(front);
                    if(shell.settingUp)shell.backToBar=true;else shell.EnterBar();
                }
            }

            if(args.Contains("--layout")){
                w.Loaded+=(s,e)=>{
                    w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                        if(args.Contains("--example")){
                            shell.Mode("Run");
                            shell.input.Text="Turn on Focus mode then click Increase";
                            shell.L("Target").Text="LocalPilot practice";
                            shell.Fill(new List<Item>{new Item{Name="Increase",Kind="Button"},new Item{Name="Decrease",Kind="Button"},new Item{Name="Focus mode",Kind="CheckBox",State="Off"},new Item{Name="Quiet hours",Kind="CheckBox",State="Off"},new Item{Name="Draft",Kind="Edit"}});
                            shell.Status("Window connected","5 named controls found. Double-click to add a supported step.");
                            shell.list.SelectedIndex=2;
                            w.UpdateLayout();
                        }
                        var root=(FrameworkElement)w.Content;
                        var bmp=new RenderTargetBitmap(1020,712,96,96,PixelFormats.Pbgra32);
                        var artwork=new DrawingVisual();
                        using(var dc=artwork.RenderOpen())dc.DrawRectangle(new VisualBrush(((Viewbox)root).Child){Stretch=Stretch.Fill},null,new Rect(0,0,1020,712));
                        bmp.Render(artwork);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
                        using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layout.png")))enc.Save(file);
                        w.Close();
                    }));
                };
            }
            return app.Run(w);
        }catch(Exception e){
            if(args.Contains("--layout"))File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"error.txt"),e.ToString());
            else MessageBox.Show(e.Message,"LocalPilot");return 1;
        }
    }
}
}




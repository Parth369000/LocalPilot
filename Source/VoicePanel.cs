using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace LocalPilot {
internal sealed partial class Shell{
    bool fromSpeech,voiceHot,loop;
    AudioDevice selectedDevice;
    string language="en",spoken="";
    Window strip;TextBlock caption,phase;
    readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
    readonly Stopwatch listening=new Stopwatch();
    int lastQuietCheck=-1;
    int lastLine;
    string Lang{get{return language=="hi"?"हिन्दी":language=="gu"?"ગુજરાતી":"English";}}
    void SetupAudio(){
        for(int i=0;i<18;i++)C<StackPanel>("Meter").Children.Add(new Border{Width=4,Margin=new Thickness(0,0,3,0),CornerRadius=new CornerRadius(2),Height=5,Background=Paint("#BED2CC")});
        try{selectedDevice=AudioDevice.List().FirstOrDefault();}catch{}
        ShowDevice();On("Device",Devices);
        On("En",()=>Switch("en"));On("Hi",()=>Switch("hi"));On("Gu",()=>Switch("gu"));
        Switch("en");pulse.Tick+=(s,e)=>Pulse();
    }
    void Switch(string lang){
        EndEar();Reset();language=lang;if(loadedPrefs&&!settingUp)Remember();
        foreach(string key in new[]{"En","Hi","Gu"}){
            B(key).Background=Paint(key.ToLowerInvariant()==lang?"#123D44":"Transparent");
            B(key).Foreground=Paint(key.ToLowerInvariant()==lang?"White":"#29514E");
        }
        if(mode=="Direct"){Status(Lang+" · Direct",lang=="hi"?"गूगल पर मौसम खोजो   ·   नोटपैड खोलो":lang=="gu"?"ગૂગલ પર હવામાન શોધો   ·   નોટપેડ ખોલો":"Search for the weather   ·   Open Notepad");return;}
        Status(Lang+" · Speech",lang=="hi"?"बोलने के लिए Speak दबाएँ। उदाहरण: फोकस मोड चालू करो":lang=="gu"?"બોલવા માટે Speak દબાવો. ઉદાહરણ: ફોકસ મોડ ચાલુ કરો":"Speak once or start Voice loop for corrections.");
    }
    void ShowDevice(){
        L("SourceName").Text=selectedDevice==null?"Choose microphone":selectedDevice.Title;
        B("Device").ToolTip=selectedDevice==null?"No microphone found. Click to refresh.":selectedDevice.Title+" · Choose a recording source";
    }
    void Devices(){
        Reset();
        var menu=new ContextMenu{PlacementTarget=B("Device"),Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,MinWidth=310};
        try{
            foreach(var device in AudioDevice.List()){
                var choice=device;
                var mi=new MenuItem{Header=device.Title,IsChecked=selectedDevice!=null&&selectedDevice.Number==device.Number,Padding=new Thickness(9,7,9,7)};
                mi.Click+=(s,e)=>{selectedDevice=choice;ShowDevice();if(loadedPrefs)Remember();Status("Microphone selected","Press Speak. Green bars mean the selected input is receiving audio.");};
                menu.Items.Add(mi);
            }
        }catch{}
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="No inputs detected. Reconnect your microphone.",IsEnabled=false});
        var help=new MenuItem{Header="Troubleshoot microphone…"};
        help.Click+=(s,e)=>MessageBox.Show(w,"Choose the physical microphone or headset. Stereo Mix and Virtual Cable usually do not carry your voice.\n\nPress Speak and look for moving green bars. If they stay flat, check your hardware mute switch, Windows Settings → System → Sound → Input and Privacy & security → Microphone → Let desktop apps access your microphone.\n\nIf you see bars but no text, check the language and try a longer phrase in a quiet room. Use Finish instead of Stop to keep a phrase.","Microphone help");
        menu.Items.Add(new Separator());menu.Items.Add(help);menu.IsOpen=true;
    }
    void Strip(){
        if(bar){
            phase=P<TextBlock>("Phase");caption=P<TextBlock>("Caption");caption.Text="";phase.Text="Getting ready…";
            heard=null;editVoice=null;acceptSuggestion=null;BarState();return;
        }
        double width=Math.Min(SystemParameters.WorkArea.Width-12,mode=="Direct"?734:598);
        strip=new Window{Width=width,MinHeight=mode=="Direct"?120:94,SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,Topmost=true,
            ShowActivated=false,ResizeMode=ResizeMode.NoResize,Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-width)/2,Top=SystemParameters.WorkArea.Top+14};
        var box=new Border{Background=Paint("#F9133740"),CornerRadius=new CornerRadius(18),Padding=new Thickness(18,12,13,12)};
        strip.Content=box;
        var grid=new Grid();box.Child=grid;
        var text=new StackPanel{Margin=new Thickness(0,0,mode=="Direct"?266:164,0),VerticalAlignment=VerticalAlignment.Center};
        phase=new TextBlock{Foreground=Paint("#9BEBCB"),FontSize=13,FontWeight=FontWeights.SemiBold,Text="●   "+Lang+"   /   Loading locally…"};
        caption=new TextBlock{Text="Speak now…",FontSize=15,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=65};
        caption.SetBinding(TextBlock.ToolTipProperty,new System.Windows.Data.Binding("Text"){Source=caption});
        text.Children.Add(phase);
        heard=new TextBlock{FontSize=15,Foreground=Paint("#B9E9F0"),Margin=new Thickness(0,4,0,3),TextTrimming=TextTrimming.CharacterEllipsis,Visibility=Visibility.Collapsed};
        text.Children.Add(heard);text.Children.Add(caption);grid.Children.Add(text);
        text.MouseLeftButtonDown+=(s,e)=>{if(strip!=null&&e.ButtonState==System.Windows.Input.MouseButtonState.Pressed)strip.DragMove();};
        var buttons=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right,Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var ok=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Finish",Background=Paint("#B4F2D5"),Padding=new Thickness(12,9,12,9)};
        var no=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Stop",Background=Paint("#FFCEBF"),Padding=new Thickness(12,9,12,9),Margin=new Thickness(7,0,0,0)};
        ok.Click+=(s,e)=>{if(mic!=null)mic.Finish();};no.Click+=(s,e)=>Stop();
        if(loop&&mode=="Direct"){
            pauseButton=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Pause",Background=Paint("#FFF1CA"),Padding=new Thickness(11,9,11,9),Margin=new Thickness(0,0,7,0),ToolTip="Pause commands while the microphone listens for resume or stop."};
            pauseButton.Click+=(s,e)=>PauseActions(!paused);buttons.Children.Add(pauseButton);
        }
        buttons.Children.Add(ok);buttons.Children.Add(no);
        var right=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
        right.Children.Add(buttons);
        if(mode=="Direct"){
            var tools=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Right};
            editVoice=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Edit words",Background=Paint("#D7EBF0"),Padding=new Thickness(10,6,10,6)};
            editVoice.Click+=(s,e)=>EditVoice();
            acceptSuggestion=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Review idea",Visibility=Visibility.Collapsed,Background=Paint("#B4F2D5"),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,6,0)};
            acceptSuggestion.Click+=(s,e)=>{var t=pending;if(t!=null)ChooseTurn(t,t.Suggested);};
            tools.Children.Add(acceptSuggestion);tools.Children.Add(editVoice);right.Children.Add(tools);
        }
        grid.Children.Add(right);
        strip.Closed+=(s,e)=>{if(strip==s){strip=null;Stop();}};strip.Show();
    }
    void LoopEnd(){
        EndPushToTalk();heard=null;editVoice=null;acceptSuggestion=null;
        pulse.Stop();loop=false;paused=false;pauseButton=null;interim="";lastLine++;
        if(strip!=null){var previous=strip;strip=null;previous.Close();}
        if(B("Loop")!=null){B("Loop").Content=mode=="Direct"?"Hands-free":"Voice loop";B("Loop").Background=Paint("#E9EFEE");}
        Meter(0);
    }
    void Meter(double level){
        var m=C<StackPanel>("Meter");if(m==null)return;
        int k=0;
        foreach(Border bar in m.Children){
            bool on=k<Math.Round(level*18);
            bar.Height=on?7+(k%4)*4+level*4:5;
            bar.Background=Paint(on?(k>15?"#F58951":"#03866E"):"#BED2CC");k++;
        }
    }
    void Pulse(){
        if(mic==null)return;
        if(editVoice!=null)editVoice.IsEnabled=labTarget==null&&!busy&&!dispatching&&!review;
        if(pending!=null&&pending.Age.Elapsed.TotalSeconds>=35){
            ClearTurn();Report("Choice expired","Listening for a new task.");
        }
        int seconds=(int)listening.Elapsed.TotalSeconds;
        if(seconds>=(loop?60:20)&&!mic.Draining)mic.Finish(true);
        if(bar&&followUp&&seconds>=10&&!mic.HasSpeech&&!mic.Speaking&&!mic.Draining){talk=false;Reset();return;}
        if(!simulating&&!mic.Draining&&!mic.HasAudio&&seconds>=5){Reset();Status("No input stream","Select a different microphone. Check the device menu for troubleshooting.");return;}
        double v=mic.Draining?0:mic.Meter;Meter(v);
        phase.Text="●   "+Lang+"   /   "+(mic.Draining?"Transcribing…":(paused?"Actions paused · Mic on":!mic.Loaded||!listening.IsRunning?"Loading locally…":interim!=""?interim:dispatching?"Working":mic.Speaking?"Hearing speech":pending!=null?"Waiting for your answer":"Listening")+"   "+Math.Max(0,(loop?60:20)-seconds)+"s   "+new string('▮',(int)(v*9)));
        if(seconds>=5&&!paused&&!mic.Draining&&!mic.HasSpeech&&seconds%3==0&&seconds!=lastQuietCheck){
            lastQuietCheck=seconds;caption.Text=mic.InputHint+" · "+(labTarget!=null?"Say “"+ExerciseWords(language)+"” and pause.":"Check the selected microphone.");
        }
        if(bar)BarPulse(v);
        if(mic.Draining){L("Foot").Text="Microphone off   ·   Transcribing";L("MicTitle").Text="Wait";}
    }
    void Speak(){BeginVoice(false);}
    void VoiceLoop(){BeginVoice(true);}
    void Say(Action a,int v){if(!closing)w.Dispatcher.BeginInvoke(new Action(()=>{if(v==rev&&!closing)a();}));}
    void BeginVoice(bool repeat){
        if(settingUp)return;
        if(!voiceAllowed){OpenSetup();return;}
        if(mic!=null){mic.Finish();return;}
        if(review)return;
        EndEar();
        live.IsChecked=false;int v=Reset();
        try{
            if(!simulating&&selectedDevice==null)throw new Exception("Select a connected microphone in the input menu.");
            var found=simulating?new AudioDevice{Number=-1,Title="Test input"}:AudioDevice.List().FirstOrDefault(a=>a.Number==selectedDevice.Number&&a.Title==selectedDevice.Title);
            if(found==null)throw new Exception("Recording devices changed. Choose the microphone again.");
            if(repeat&&!registered)throw new Exception("Voice loop needs the global Stop shortcut. Close other instances.");
            loop=repeat;spoken="";talk=bar;touchMark=barTouch;actionStatus="";spokenWindow=IntPtr.Zero;
            spokenInputStamp=null;invalidSpeechThrough=0;lastQuietCheck=-1;
            int lastFinal=0;Command priorCommand=null;
            bool incomplete=false;
            var session=new SpeechSession(language,repeat,mode=="Direct");mic=session;
            session.Transcript=(s,final)=>{
                var origin=session.LastOrigin;var stamp=session.LastInputStamp;int serial=session.LastSerial;bool truncated=session.LastTruncated;
                var original=session.LastOriginal;
                Say(()=>{
                if(mic!=session)return;
                if(IsPushToTalk(session)&&!PushToTalkInFocus(session)){Reset();return;}
                if(!SpeechIntent.FreshPhrase(serial,final,invalidSpeechThrough,ref lastFinal)){
                    if(mode!="Draft"&&SpeechIntent.SessionWord(s)=="stop")Stop();
                    return;
                }
                if(HandleSpeechControl(s,final))return;
                // A slot answer is data. Never replace it with a control.
                if(original!=null&&pending!=null){s=original;original=null;}
                if(mode=="Direct"&&(s.Length==0||Dialogue.Fragment(s))){
                    if(final){
                        interim="";
                        if(!dispatching&&!busy&&pending==null){
                            Report("No complete phrase",loop&&!session.Draining?"Still listening. Say a full task, or press Edit words.":pushHot?"Try holding Ctrl+Alt+F6 while speaking or type your task.":"Try speaking again or type your task.");
                        }
                    }
                    return;
                }
                                                if(s.Length==0)return;
                if(SpeechIntent.BlockWhileDispatching(s,mode=="Direct",dispatching)){
                    if(final){ interim=""; Report("Still working","Finished the current task first. Say stop to cancel pending work, or say a full correction."); }
                    return;
                }
                interim=final||mode!="Direct"?"":SpeechIntent.Preview(s);
                caption.Text=s;
                if(!final){Status(interim==""?"Hearing speech — "+Lang:"Preview — "+interim,s);return;}
if(mode=="Direct"&&heard!=null){
                    heard.Text="Heard   “"+s+"”";heard.ToolTip=s;heard.Visibility=Visibility.Visible;
                }
                bool repair=false,across=false;
                if(mode=="Direct"){
                    string replacement;
                    repair=SpeechIntent.Repair(s,out replacement,out across);
                    if(repair){
                        s=replacement;
                        caption.Text=s;
                        if(HandleSpeechControl(s,true))return;
                    }
                }
                string next=mode=="Draft"?(input.Text+" "+s).Trim():s;
                if(next.Length>500){Reset();Status("Editor full","The existing text was preserved. Use a shorter phrase.");return;}
                bool automatic=mode=="Direct"&&!IsPushToTalk(session)&&(labTarget!=null||C<CheckBox>("VoiceRun").IsChecked==true);
                Command resolved=null;
                bool correctingMiss=pending!=null&&Current(pending)&&pending.Origin==origin&&pending.Stamp==stamp;
                if(repeat&&automatic&&!repair&&!truncated)resolved=ResumeTurn(s,origin,stamp);
                else ClearTurn();
                fromSpeech=true;try{input.Text=next;input.CaretIndex=next.Length;}finally{fromSpeech=false;}
                spoken=s;lastLine++;spokenWindow=origin;spokenInputStamp=stamp;
                bool guide=mode=="Find"&&target!=null&&C<CheckBox>("AutoGuide").IsChecked==true;
                incomplete=truncated;
                if(original!=null){
                    spoken="";priorCommand=null;ClearContext();
                    if(labTarget!=null){
                        Report("Repeat the command","The two recognizers disagreed. No action sent.");return;
                    }
                    EndVoiceForReview();
                    Report("Check the words","First heard “"+original+"”. Second pass heard “"+s+"”. Edit or press Enter to review. No action sent.");
                    return;
                }
                if(truncated){
                    spoken="";priorCommand=null;ClearContext();
                    if(repair&&(dispatching||busy)){InterruptSpeech("Incomplete correction","Check any completed steps. Edit your words before continuing.");return;}
                    Report("Partial transcript",session.Draining?"Time ended while speaking. Edit your words before submitting.":"No task sent. Waiting for a fresh phrase. Check background noise.");
                    return;
                }
                if(automatic||guide){
                    // The bar decides once the phrase is complete, below.
                    if(!bar&&!CanApplySpeech(stamp,origin)){
                        InterruptSpeech("Input changed","Automatic action skipped. Review the text before submitting it.");
                        return;
                    }
                    var nextTask=automatic?(resolved??Command.Parse(s)):null;
                    if(repair){
                        ClearContext();
                        if(dispatching||busy||review){
                            InterruptSpeech("Correction received","Cancelled pending work. Check any action already sent. Review the replacement before submitting.");
                            return;
                        }
                        if(s==""||nextTask==null||!nextTask.Explicit||(across&&!correctingMiss&&!SpeechIntent.Replaces(priorCommand,nextTask))){
                            InterruptSpeech("Clarify the correction","Repeat the full replacement or type it. No new action was sent.");
                            return;
                        }
                    }
                    priorCommand=nextTask;
                }
                Status((repair?"Corrected · ":"Heard · ")+Lang,s);
                if(repeat&&automatic){DispatchSpeech(s,v,origin,resolved);return;}
                if(mode=="Direct")caption.Text=automatic?"Checking command…":"Review mode · Finish to edit, then press Enter.";
                if(repeat&&guide)VoiceMark(s,v,lastLine);
            },v);};
            session.Ended=reason=>Say(()=>{
                if(mic!=session)return;
                if(IsPushToTalk(session)&&!PushToTalkInFocus(session)){Reset();return;}
                bool guide=spoken!=""&&reason==""&&mode=="Find"&&target!=null&&C<CheckBox>("AutoGuide").IsChecked==true;
                bool auto=mode=="Direct"&&!IsPushToTalk(session)&&(labTarget!=null||C<CheckBox>("VoiceRun").IsChecked==true);
                if(auto&&loop&&reason==""){
                    if(dispatching){endingSession=true;return;}
                    EndHandsFree();return;
                }
                bool direct=auto&&spoken!="";
                bool continuous=loop;
                if(bar&&direct&&!continuous&&!incomplete&&reason==""){BarSpoken(spoken,spokenWindow);return;}
                if(bar&&followUp&&spoken==""&&!session.HasSpeech){talk=false;Reset();return;} // nothing more was said
                if((direct||guide)&&!continuous&&!CanApplySpeech(spokenInputStamp,spokenWindow)){
                    InterruptSpeech("Input changed","Automatic action skipped. Review the text or speak again.");return;
                }
                Reset();
                if(reason!=""){talk=talk&&session.HasSpeech&&++misses<2;Status(bar?"I did not hear a task":"Check microphone",reason);return;}
                if(incomplete){Status("Partial transcript","No task sent. Check the words and edit before pressing Enter.");return;}
                if(mode=="Direct"&&spoken==""){Status("No complete request","Try a full sentence in the selected language. Your previous text was kept.");return;}
                Status("Transcript ready",mode=="Draft"?"Check the words and select the empty field for your draft.":"Review the words or speak again to correct them.");
                if(direct&&!continuous)DispatchSpeech(spoken,rev,spokenWindow);else if(guide&&!continuous)Submit();
                else if(mode=="Direct"){Summon();Status("Review transcript","Check the recognized words, then press Enter to submit.");}
            },v);
            listening.Reset();Strip();pulse.Start();
            session.Start(found.Number,0,()=>Say(()=>{
                if(mic!=session||closing)return;
                listening.Restart();
                Status("Listening · "+Lang,found.Title+" · Finish keeps the phrase. Stop cancels.");
            },v));
            if(repeat){B("Loop").Content="Finish";B("Loop").Background=Paint("#FFDBC9");}
            Status("Loading locally · "+Lang,found.Title+" · Waiting for the offline recognizer before listening.");
        }catch(Exception ex){Reset();Status("Microphone unavailable",ex.Message);}
    }
    async void VoiceMark(string text,int v,int stamp){
        var ct=cancel.Token;var t=target;
        try{
            var frame=await Observe(t,v,ct);if(v!=rev||stamp!=lastLine)return;
            var rows=frame.Controls;
            string query=Request.Parse(Phrases.Translate(text,rows)).Label;
            if(frame.Visual){
                var visual=Grounding.Locate(query,rows,frame.Text);
                var second=await Observe(t,v,ct);
                if(v!=rev||stamp!=lastLine||!CanApplySpeech(spokenInputStamp,spokenWindow))return;
                var match=Grounding.Locate(query,second.Controls,second.Text);
                Desk.Fresh(new List<Item>{match},visual);
                if(ring!=null)ring.Close();
                await Mark(t,match,v,match.Kind=="Text"||!match.Name.Equals(query,StringComparison.OrdinalIgnoreCase));return;
            }
            int i=Desk.Match(rows,query);bool guess=i<0;
            if(i==-1&&model.IsChecked==true)i=await Task.Run(()=>Intelligence.Match(query,rows,ct));
            if(v!=rev||stamp!=lastLine)return;
            if(i<0){Status("No unique match","Say another label to correct the request.");return;}
            var fresh=(await Observe(t,v,ct)).Controls;if(v!=rev||stamp!=lastLine)return;
            var a=Desk.Fresh(fresh,rows[i]);Fill(fresh);list.SelectedItem=a;
            if(ring!=null)ring.Close();
            if(!CanApplySpeech(spokenInputStamp,spokenWindow)){
                InterruptSpeech("Input changed","Highlight cancelled. Speak again when ready.");return;
            }
            await Mark(t,a,v,guess);
        }catch(Exception ex){if(v==rev&&stamp==lastLine)Status("Guide paused",ex.Message);}
    }
}
}

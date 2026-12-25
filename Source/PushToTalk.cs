using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace LocalPilot {
internal sealed partial class Shell {
    const int PushId=20,PushKey=0x75; // VK_F6
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    readonly DispatcherTimer pushTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(45)};
    bool pushHot;
    SpeechSession pushSession;
    IntPtr pushOrigin;
    int pushRevision;

    bool SetupPushToTalk(){
        if(closing||!voiceAllowed||!registered||hwnd==IntPtr.Zero){
            UnregisterPushToTalk();
            return false;
        }
        if(!pushHot){
            pushHot=Desk.RegisterHotKey(hwnd,PushId,0x4003,PushKey); // Ctrl+Alt, no repeat
            if(pushHot)pushTimer.Tick+=CheckPushKeys;
        }
        return pushHot;
    }
    void UnregisterPushToTalk(){
        if(IsPushToTalk(mic))Reset();
        EndPushToTalk();
        if(!pushHot)return;
        pushTimer.Tick-=CheckPushKeys;
        Desk.UnregisterHotKey(hwnd,PushId);
        pushHot=false;
    }
    void EndPushToTalk(){
        pushTimer.Stop();
        pushSession=null;pushOrigin=IntPtr.Zero;pushRevision=0;
    }
    // A key-up changes the system input stamp just like unrelated manual input.
    // This session remains review-only through decoder drain. Never restamp it.
    bool IsPushToTalk(SpeechSession session){
        return session!=null&&session==pushSession;
    }
    bool PushToTalkInFocus(SpeechSession session){
        return IsPushToTalk(session)&&session==mic&&pushRevision==rev&&
            pushOrigin!=IntPtr.Zero&&Desk.GetForegroundWindow()==pushOrigin;
    }
    static bool PushKeysDown(){
        // Only inspect the registered chord while the user is holding it.
        return GetAsyncKeyState(PushKey)<0&&GetAsyncKeyState(0x11)<0&&GetAsyncKeyState(0x12)<0;
    }
    bool PushAllowed(){
        return pushHot&&registered&&voiceAllowed&&!closing&&!settingUp&&!review&&!busy&&
            !reading&&!scanning&&!dispatching&&!simulating&&labTarget==null&&probe==null&&
            mode=="Direct"&&w.IsLoaded&&w.IsEnabled&&live.IsChecked!=true&&
            (picker==null||!picker.IsOpen)&&(target==null||target.Title!="LocalPilot practice");
    }
    void PressToTalk(){
        if(mic!=null||!PushAllowed()||!PushKeysDown())return;
        IntPtr origin=Desk.GetForegroundWindow();
        if(origin==IntPtr.Zero)return;
        try{
            BeginVoice(false);
            if(mic==null)return;
            pushSession=mic;pushOrigin=origin;pushRevision=rev;
            mic.HoldUntilRelease();
            caption.Text="Release to transcribe. Review the words before submitting.";
            Status("Hold Ctrl+Alt+F6","Release for an editable transcript. "+shortcut+" cancels.");
            pushTimer.Start();
            CheckPushKeys(null,EventArgs.Empty);
        }catch(Exception ex){
            Reset();Status("Hold to talk unavailable",ex.Message);
        }
    }
    void CheckPushKeys(object sender,EventArgs args){
        if(!IsPushToTalk(mic)){EndPushToTalk();return;}
        if(!PushAllowed()||!PushToTalkInFocus(mic)){
            Reset();
            if(!closing)Status("Hold to talk cancelled","Window or session changed. Microphone off.");
            return;
        }
        if(mic.Draining)return;
        if(!PushKeysDown()){
            mic.Finish();
            Status("Transcribing locally","Microphone off. Check the transcript before pressing Enter.");
        }
    }
}
}

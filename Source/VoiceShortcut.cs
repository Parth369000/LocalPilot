using System;
using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LocalPilot {
internal sealed partial class Shell {
    DispatcherTimer voiceRelease;

    void CancelVoiceShortcut(){
        var timer=voiceRelease;
        voiceRelease=null;
        if(timer!=null)timer.Stop();
    }
    bool VoiceShortcutReady(){
        return (voiceHot||bar)&&registered&&voiceAllowed&&!closing&&w.IsLoaded&&w.IsEnabled&&
            !settingUp&&!review&&probe==null&&!busy&&!dispatching&&!reading&&!scanning&&
            !simulating&&labTarget==null&&mic==null&&(picker==null||!picker.IsOpen);
    }
    void RequestVoiceShortcut(){
        if(closing||settingUp||!w.IsEnabled)return;
        if(review){Status("Finish review","Approve or cancel the current review before using the voice shortcut.");return;}
        if(!voiceHot&&!bar){Status("Voice unavailable","Ctrl+Alt+Space was not registered. Restart LocalPilot after closing other copies.");return;}
        if(voiceRelease!=null){
            CancelVoiceShortcut();
            Status("Voice cancelled","Microphone off.");
            return;
        }
        if(mic!=null){
            if(!mic.Draining)mic.Finish();
            return;
        }
        if(!voiceAllowed){OpenSetup();return;}
        if(!registered){Status("Voice unavailable","Global Stop needs to be available. Close other copies.");return;}
        if(!VoiceShortcutReady()){Status("Voice unavailable","Finish the current task or window read before using the voice shortcut.");return;}
        if(mode!="Direct"){
            Status(mode=="Draft"?"Dictation mode":"Direct needed",mode=="Draft"?
                "Use Speak or hold Ctrl+Alt+F6 to dictate. The voice shortcut is for commands.":
                "Press Ctrl+Alt+K or choose Direct before speaking a command.");
            return;
        }
        var origin=Desk.GetForegroundWindow();
        if(origin==IntPtr.Zero){Status("No active window","Select a window before using the voice shortcut.");return;}
        int revision=rev;
        string initialMode=mode;
        var age=Stopwatch.StartNew();
        uint? releasedAt=null;
        var timer=voiceRelease=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
        timer.Tick+=(sender,args)=>{
            if(voiceRelease!=timer)return;
            if(revision!=rev||mode!=initialMode||!VoiceShortcutReady()){
                CancelVoiceShortcut();return;
            }
            if(age.ElapsedMilliseconds>=4000||Desk.GetForegroundWindow()!=origin){
                CancelVoiceShortcut();
                Status("Voice cancelled","Release Ctrl+Alt+Space in the same window and try again.");return;
            }
            // Only the registered chord is sampled. Key-up changes the Windows
            // last-input time, so all three keys must be up before recording.
            if(GetAsyncKeyState(0x11)<0||GetAsyncKeyState(0x12)<0||bar&&GetAsyncKeyState(0x10)<0||GetAsyncKeyState(0x20)<0||bar&&OpenKeysDown()){
                if(releasedAt.HasValue){CancelVoiceShortcut();Status("Voice cancelled","New key input. Microphone off.");}
                return;
            }
            if(!bar)try{
                if(!releasedAt.HasValue){releasedAt=Executor.Stamp();return;}
                Executor.Unchanged(releasedAt);
            }catch(Exception){
                CancelVoiceShortcut();Status("Voice cancelled","Input changed. Microphone off.");return;
            }
            CancelVoiceShortcut();
            // Start a normal session. Never alter a phrase's own input stamp.
            BeginVoice(initialMode=="Direct"&&!bar);
            if(mic!=null&&Desk.GetForegroundWindow()!=origin){
                Reset();Status("Voice cancelled","Window changed. Microphone off.");
            }
        };
        string hint="Wait for the listening strip before speaking.";
        if(labTarget==null&&C<CheckBox>("VoiceRun").IsChecked!=true)
            hint+=" Auto actions is off, so the phrase will wait for Enter.";
        if(!bar)Status("Release Ctrl+Alt+Space",hint);
        timer.Start();
    }
}
}

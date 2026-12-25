using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace LocalPilot {
internal sealed class Settings {
    internal string Language,Device;internal bool Voice;
    internal static Settings Read(string path){
        try{
            string[] a=File.ReadAllLines(path);
            if(a.Length!=4||a[0]!="LP1"||!new[]{"en","hi","gu"}.Contains(a[1])||(a[2]!="yes"&&a[2]!="no")||(a[2]=="yes"&&a[3]==""))return null;
            return new Settings{Language=a[1],Voice=a[2]=="yes",Device=a[3]};
        }catch{return null;}
    }
    internal static bool Write(string path,string lang,bool voice,string device){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path,new[]{"LP1",lang,voice?"yes":"no",voice?device:""});
            return true;
        }catch{return false;}
    }
    internal static int Test(){
        var log=new List<string>();string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".txt");
        Action<bool,string> check=(ok,label)=>{if(!ok)throw new Exception(label);log.Add("PASS  "+label);};
        try{
            check(Read(file)==null,"New user needs setup");
            Write(file,"gu",true,"Test input");var s=Read(file);
            check(s.Voice&&s.Device=="Test input"&&s.Language=="gu","Voice and language round trip");
            Write(file,"hi",false,"Test input");s=Read(file);
            check(!s.Voice&&s.Language=="hi"&&s.Device=="","Typing only revokes access and clears device");
            File.WriteAllText(file,"LP1\nen\nyes");check(Read(file)==null,"Truncated permission fails closed");
            Write(file,"en",true,"");check(Read(file)==null,"No implicit device");
            check(Ready.MissingPart(@"C:\x",p=>true)==null,"Complete package opens");
            check(Ready.MissingPart(@"C:\x",p=>p==@"C:\x\LocalPilot.exe")=="NAudio.Core.dll","Opening the app inside the ZIP is explained");
            check(Ready.MissingPart(@"C:\x",p=>!p.EndsWith("qwen.gguf"))==@"Brain\qwen.gguf","Partly extracted package is explained");
            check(Ready.HasRuntime(@"C:\w",p=>true)&&!Ready.HasRuntime(@"C:\w",p=>!p.EndsWith("msvcp140_1.dll")),"Missing Visual C++ runtime is noticed");
            check(Ready.MissingPart(AppDomain.CurrentDomain.BaseDirectory,File.Exists)==null,"This package has every part it needs");
            return 0;
        }catch(Exception e){log.Add(e.Message);return 1;}
        finally{if(File.Exists(file))File.Delete(file);File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"setup-tests.txt"),log);}
    }
}
internal sealed partial class Shell {
    readonly string settingsFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalPilot","preferences-09.txt");
    bool voiceAllowed,settingUp,loadedPrefs;
    SpeechSession probe;
    readonly DispatcherTimer testClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
    readonly Stopwatch elapsed=new Stopwatch();
    ComboBox devices,langs;CheckBox permission;
    string SetupLanguage{get{return langs.SelectedIndex==2?"gu":langs.SelectedIndex==1?"hi":"en";}}
    bool Remember(){return Settings.Write(settingsFile,language,voiceAllowed,selectedDevice==null?"":selectedDevice.Title);}
    void InitSetup(string[] args){
        devices=C<ComboBox>("SetupDevice");langs=C<ComboBox>("SetupLang");permission=C<CheckBox>("Permission");
        On("CreateKey",SetShortcut);On("Setup",OpenSetup);On("Skip",()=>SaveSetup(false));On("SaveSetup",()=>SaveSetup(permission.IsChecked==true));
        On("Rescan",RefreshInputs);On("TestMic",TestMic);
        On("Privacy",()=>{
            EndTest("Turn on Microphone access, app access and desktop app access in Windows. Return here to test again.");
            try{Command.Launch("ms-settings:privacy-microphone");}catch{L("TestNote").Text="Open Windows Settings → Privacy & security → Microphone.";}
        });
        permission.Checked+=(s,e)=>UpdateTest();permission.Unchecked+=(s,e)=>UpdateTest();
        devices.SelectionChanged+=(s,e)=>UpdateTest();langs.SelectionChanged+=(s,e)=>UpdateTest();
        testClock.Tick+=(s,e)=>{
            if(probe==null)return;
            C<ProgressBar>("TestLevel").Value=probe.Meter;
            if(elapsed.Elapsed.TotalSeconds>=8&&!probe.Draining)probe.Finish(true);
            if(elapsed.Elapsed.TotalSeconds>30){EndTest("Speech processing timed out. Microphone off. Try again.");return;}
            if(probe.Draining)L("TestNote").Text="Microphone off. Checking speech on this PC…";
            else L("TestNote").Text="Listening · "+probe.InputHint+(probe.Speaking?" · Pause to finish.":" · Say a short sentence, then pause.");
        };
        if(args.Contains("--layout")){
            if(args.Contains("--welcome"))OpenSetup();
            if(args.Contains("--typing-check")){voiceAllowed=false;BeginVoice(false);if(!settingUp||mic!=null||probe!=null)throw new Exception("Voice gate failed");}
            return;
        }
        var saved=Settings.Read(settingsFile);
        if(saved!=null){
            Switch(saved.Language);
            if(saved.Voice){
                var match=AudioDevice.List().Where(a=>a.Title==saved.Device).ToList();
                if(match.Count!=1){OpenSetup();L("TestNote").Text="Your saved microphone changed. Select a device and confirm access again.";return;}
                selectedDevice=match[0];ShowDevice();voiceAllowed=true;
            }
            loadedPrefs=true;Status(voiceAllowed?"Voice ready":"Typing only",voiceAllowed?"Auto actions starts off. Review the transcript or enable it for voice tasks.":"Press Enter to submit. Open Setup to enable voice.");
        }else OpenSetup();
    }
    void RefreshInputs(){
        EndTest("");
        string old=devices.SelectedItem==null?(selectedDevice==null?"":selectedDevice.Title):devices.SelectedItem.ToString();
        var items=new List<AudioDevice>();try{items=AudioDevice.List();}catch{}
        devices.ItemsSource=items;devices.SelectedItem=items.FirstOrDefault(a=>a.Title==old)??items.FirstOrDefault();
        UpdateTest();
    }
    void OpenSetup(){
        if(review||settingUp)return;
        if(w.IsLoaded){if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;w.Activate();}
        if(bar){LeaveBar();backToBar=true;}
        RevokeScreen();live.IsChecked=false;watch.IsChecked=false;Reset();settingUp=true;
        C<Grid>("Studio").IsEnabled=false;C<Grid>("Welcome").Visibility=Visibility.Visible;
        langs.SelectedIndex=language=="gu"?2:language=="hi"?1:0;
        permission.IsChecked=voiceAllowed;RefreshInputs();langs.Focus();
    }
    void UpdateTest(){
        bool has=devices.SelectedItem!=null,yes=permission.IsChecked==true;
        EndTest(!has?"No input found. Connect a microphone and refresh devices, or use typing only.":yes?"Press Test microphone, say a short sentence and pause. Listening lasts up to eight seconds.":"Microphone off. Check the box above to enable voice and test your input.");
        B("TestMic").IsEnabled=has&&yes;B("SaveSetup").IsEnabled=!yes||has;
    }
    void EndTest(string note){
        testClock.Stop();var old=probe;probe=null;if(old!=null)old.Dispose();
        C<ProgressBar>("TestLevel").Value=0;B("TestMic").Content="Test microphone";
        L("TestNote").Text=note;L("TestNote").ToolTip=note;
    }
    internal static string ProbeResult(string reason,string hint,string words,bool cutoff){
        if(cutoff)return "Eight-second limit reached during audio. Try a shorter phrase, then pause in a quiet room.";
        if(reason!="")return reason;
        if(String.IsNullOrWhiteSpace(words)||Dialogue.Fragment(words))
            return hint+" · No complete phrase. Check the language and try a short sentence.";
        return "Heard “"+words+"” · Check that the words match what you said.";
    }
    void TestMic(){
        if(probe!=null){EndTest("Test stopped. Microphone off.");return;}
        var choice=devices.SelectedItem as AudioDevice;
        if(!settingUp||permission.IsChecked!=true||choice==null)return;
        try{
            if(!AudioDevice.List().Any(a=>a.Number==choice.Number&&a.Title==choice.Title)){RefreshInputs();L("TestNote").Text="Inputs changed. Check the selection and retry.";return;}
            var session=new SpeechSession(SetupLanguage,false);probe=session;
            string result="";
            session.Transcript=(line,final)=>{if(final)result=line;};
            session.Ended=why=>Say(()=>{
                if(probe==session)EndTest(ProbeResult(why,session.InputHint,result,session.LastTruncated));
            },rev);
            B("TestMic").Content="Stop test";L("TestNote").Text="Loading the local recognizer. Wait for Listening.";
            session.Start(choice.Number,8,()=>Say(()=>{
                if(probe!=session||session.Draining)return;
                elapsed.Restart();testClock.Start();
                L("TestNote").Text="Listening for up to eight seconds. Say a sentence in the selected language.";
            },rev));
        }catch(Exception ex){EndTest("Could not start. Check Windows microphone settings, refresh devices and retry. "+ex.Message);}
    }
    void SaveSetup(bool enable){
        var choice=devices.SelectedItem as AudioDevice;if(enable&&choice==null)return;
        EndTest("");voiceAllowed=enable;selectedDevice=choice;ShowDevice();Switch(SetupLanguage);
        RefreshKeys();
        C<CheckBox>("VoiceRun").IsChecked=false;
        loadedPrefs=true;bool ok=Remember();
        if(!ok&&File.Exists(settingsFile)){L("TestNote").Text="Could not update saved settings. Check permissions for "+settingsFile;return;}
        settingUp=false;C<Grid>("Welcome").Visibility=Visibility.Collapsed;C<Grid>("Studio").IsEnabled=true;input.Focus();
        Status(enable?"Voice enabled":"Typing only",!ok?"Preferences could not be saved. These choices last for this session.":enable?"Enable Auto actions in Direct for spoken tasks. F4 listens once.":"Press Enter to submit. Use Setup to enable your microphone.");
        if(backToBar){backToBar=false;EnterBar();Summon();}
    }
}
}

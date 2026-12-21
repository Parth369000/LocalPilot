using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
namespace LocalPilot {
internal static class AgentTests {
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    internal static int Run(){
        var log=new List<string>{"Window actions use only the test process's own practice window. Browser and launch checks are parse-only."};
        Action<bool,string> check=(ok,name)=>{if(!ok)throw new Exception(name);log.Add("PASS  "+name);};
        var ct=CancellationToken.None;
        var temp=Path.Combine(Path.GetTempPath(),"LocalPilotTests-"+Guid.NewGuid().ToString("N"));
        Process child=null;
        try{
            var cmd=Command.Parse("open Chrome and search for tea & coffee");
            check(cmd.Kind=="Browser"&&cmd.Label=="Chrome"&&cmd.Value=="https://www.google.com/search?q=tea%20%26%20coffee","Chrome search encoded");
            cmd=Command.Parse("open YouTube and search for jazz");
            check(cmd.Kind=="Web"&&cmd.Value=="https://www.youtube.com/results?search_query=jazz","YouTube launch and search");
            cmd=Command.Parse("क्रोम पर मौसम खोजो");
            check(cmd.Kind=="Browser"&&Uri.UnescapeDataString(cmd.Value).EndsWith("=मौसम"),"Hindi browser request");
            cmd=Command.Parse("ક્રોમ પર હવામાન શોધો");
            check(cmd.Kind=="Browser"&&Uri.UnescapeDataString(cmd.Value).EndsWith("=હવામાન"),"Gujarati browser request");
            check(Command.Parse("open bluetooth settings").Value=="ms-settings:bluetooth","Fixed Windows Settings page");
            check(LaunchAgent.Parse("open cmd.exe /c whoami")==null&&LaunchAgent.Parse("open file:///C:/test.exe")==null,"No arbitrary launch target");
            check(WindowAgent.Parse("close all windows")==null,"Unsupported bulk close rejected");
            check(WindowAgent.Parse("विंडो बड़ा करो").Label=="Maximize"&&WindowAgent.Parse("વિન્ડો રિસ્ટોર કરો").Label=="Restore","Hindi and Gujarati window actions");
            check(Command.Parse("ફોકસ મોડ બતાવો").Kind=="Guide"&&Command.Parse("इसे चालू करो").Kind=="Follow","Guide and follow-up translation");
            check(Command.Parse("कृपया नोटपैड खोलो").Kind=="App"&&Command.Parse("નોટપેડ ખોલો").Kind=="App","Hindi and Gujarati app routing");
            check(Command.Parse("फोकस मोड चालू करो").Kind=="Control"&&Command.Parse("ફોકસ મોડ ચાલુ કરો").Kind=="Control","Hindi and Gujarati control tasks");
            check(Command.Parse("delete all photos").Kind=="Help"&&!Command.Parse("a vague phrase").Explicit,"No automatic destructive or unmarked search");
            check(Command.Parse("open notepad and write hello there").Value=="hello there","Note content extracted");
            check(Command.Parse("turn on foks mode").Value=="turn on focus mode","Known ASR confusion corrected");
            check(SpeechIntent.Correct("open calculator no actually open notepad")=="open notepad","Correction replaces a command before dispatch");
            check(SpeechIntent.Correct("take a note no actually open notepad")=="take a note no actually open notepad","Note stays literal");
            check(SpeechIntent.Preview("maximize this window").Contains("Maximize")&&SpeechIntent.Preview("search for clouds").Contains("Online"),"Local partial previews");
            check(SpeechIntent.SessionWord("stop listening")=="stop"&&SpeechIntent.SessionWord("ફરી સાંભળો")=="resume"&&SpeechIntent.SessionWord("थोड़ा रुको")=="pause","Multilingual session controls");
            var fake=new List<Target>{new Target{Name="chrome",Title="First"},new Target{Name="chrome",Title="Second"}};
            bool rejected=false;
            try{WindowAgent.Resolve(fake,"chrome",null);}catch(Exception){rejected=true;}
            check(rejected,"Ambiguous window rejected");
            check(WindowAgent.Resolve(fake,"second",null)==fake[1],"Unique title resolved");
            Directory.CreateDirectory(temp);
            string text="Hello नमस्ते નમસ્તે";
            NoteAgent.Create(temp,text,ct);
            var original=Directory.GetFiles(temp,"*.txt",SearchOption.AllDirectories).Single();
            check(File.ReadAllText(original).Trim()==text,"Multilingual note round trip");
            NoteAgent.Create(temp,"Second note",ct);
            check(File.ReadAllText(original).Trim()==text&&Directory.GetFiles(temp,"*.txt",SearchOption.AllDirectories).Any(f=>f!=original&&File.ReadAllText(f).Trim()=="Second note"),"Second note preserves existing file");

            child=Process.Start(typeof(AgentTests).Assembly.Location,"--practice");
            child.WaitForInputIdle(5000);
            Target practice=null;
            for(int i=0;i<50&&practice==null;i++){
                Thread.Sleep(100);
                practice=Desk.Windows().SingleOrDefault(t=>t.Pid==child.Id&&t.Title=="LocalPilot practice");
            }
            check(practice!=null,"Own practice window detected");
            Action<string> run=phrase=>{
                var action=WindowAgent.Parse(phrase);
                if(child.HasExited||action.Kind!="Window"||!action.Value.EndsWith("|",StringComparison.Ordinal))throw new Exception("Practice target unavailable");
                Task.Run(()=>WindowAgent.Execute(action,practice,ct)).GetAwaiter().GetResult();
            };
            run("switch to this window");check(Desk.GetForegroundWindow()==practice.H,"Switch to practice");
            run("maximize this window");check(IsZoomed(practice.H),"Maximize practice");
            run("restore this window");check(!IsZoomed(practice.H)&&!IsIconic(practice.H),"Restore practice");
            run("minimize this window");check(IsIconic(practice.H),"Minimize practice");
            run("restore this window");check(!IsIconic(practice.H),"Restore minimized practice");
            return 0;
        }catch(Exception e){log.Add("FAIL  "+e);return 1;}
        finally{
            if(child!=null){if(!child.HasExited)child.CloseMainWindow();child.Dispose();}
            if(Directory.Exists(temp)){foreach(string path in Directory.GetFiles(temp,"*.txt",SearchOption.AllDirectories))File.Delete(path);if(Directory.Exists(Path.Combine(temp,"LocalPilot Notes")))Directory.Delete(Path.Combine(temp,"LocalPilot Notes"));Directory.Delete(temp);}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"agent-tests.txt"),log);
        }
    }
}
}


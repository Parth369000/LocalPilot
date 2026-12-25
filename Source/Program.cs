using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;
namespace LocalPilot {
internal class Practice:Form{
    public Practice(){
        Text="LocalPilot practice";ClientSize=new Size(338,356);StartPosition=FormStartPosition.Manual;
        Location=new Point(18,54);BackColor=Color.White;Font=new Font("Segoe UI",11);
        var title=new Label{Text="Practice window",Font=new Font("Segoe UI",16,FontStyle.Bold),Bounds=new Rectangle(18,17,300,40)};
        var count=new Label{Text="Count   /   0",Bounds=new Rectangle(21,70,275,32)};
        var inc=new Button{Name="increment",Text="Increase",Bounds=new Rectangle(20,111,140,42)};
        var dec=new Button{Name="decrement",Text="Decrease",Bounds=new Rectangle(169,111,140,42)};
        int n=0;inc.Click+=(s,e)=>count.Text="Count   /   "+(++n);dec.Click+=(s,e)=>count.Text="Count   /   "+(--n);
        var check=new CheckBox{Name="focusMode",Text="Focus mode",Bounds=new Rectangle(21,176,220,44)};
        var second=new CheckBox{Name="quiet",Text="Quiet hours",Bounds=new Rectangle(21,213,250,38)};
        var draft=new TextBox{Name="draft",AccessibleName="Draft",Bounds=new Rectangle(21,286,286,38)};
        var lab=new Label{Text="Draft",Bounds=new Rectangle(21,254,250,28)};
        Controls.AddRange(new Control[]{title,count,inc,dec,check,second,lab,draft});
        ClientSize=new Size(338,406);
        Controls.Add(new RadioButton{Name="listview",Text="List view",Checked=true,Bounds=new Rectangle(21,334,140,40)});
        Controls.Add(new RadioButton{Name="gridview",Text="Grid view",Bounds=new Rectangle(169,334,140,40)});
    }
}
internal class Program {
    static void Assert(bool ok,string name){if(!ok)throw new Exception(name);log.Add("PASS   "+name);}
    static List<string> log=new List<string>();
    static int Test(){
        Process proc=null;
        try{
            Assert(Request.Parse("Where is Increase?").Verb=="show","Guide defaults");
            Assert(Request.Parse("Please click Increase").Label=="Increase","Command parsing");
            Assert(Request.Parse("turn on Focus mode").Verb=="turn on","Checkbox request");
            Assert(Desk.Match(new List<Item>{new Item{Name="One"},new Item{Name="One"}},"one")==-2,"Ambiguity rejected");
            Assert(Desk.Block(new Target{Name="Test"},new Item{Name="Send",Kind="Button"},"click")!="","Sensitive label refused");
            proc=Process.Start(Application.ExecutablePath,"--practice");
            proc.WaitForInputIdle(5000);Thread.Sleep(700);
            Target t=Desk.Windows().First(x=>x.Pid==proc.Id);
            var ct=CancellationToken.None;
            var items=Desk.Scan(t,ct);
            Assert(items.Any(x=>x.Name=="Increase"),"Cross-process scan");
            Assert(items[Desk.Match(items,"how do I add one")].Name=="Increase","Offline synonym resolution");
            var inc=items.First(x=>x.Name=="Increase");
            var toggle=items.First(x=>x.Name=="Focus mode");
            bool rejected=false;try{Desk.Fresh(items,new Item{Key=inc.Key,Area=Rectangle.Empty,State=inc.State});}catch{rejected=true;}
            Assert(rejected,"Moved target rejected");
            Desk.SetForegroundWindow(t.H);for(int retry=0;retry<180 && Desk.GetForegroundWindow()!=t.H;retry++){Thread.Sleep(250);}
            Assert(Desk.GetForegroundWindow()==t.H,"Practice active");
            bool cancel=false;try{Desk.Act(t,inc,"click",new CancellationToken(true));}catch(OperationCanceledException){cancel=true;}
            Assert(cancel,"Cancelled dispatch refused");
            Desk.Act(t,inc,"click",ct);Thread.Sleep(230);
            var root=System.Windows.Automation.AutomationElement.FromHandle(t.H);
            var prop=System.Windows.Automation.AutomationElement.NameProperty;
            var count=root.FindFirst(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(prop,"Count   /   1"));
            Assert(count!=null,"Button invoked once, count read back");
            Assert(Desk.Act(t,toggle,"turn on",ct).StartsWith("Verified"),"Checkbox verified");
            rejected=false;try{Desk.Act(t,toggle,"turn on",ct);}catch{rejected=true;}
            Assert(rejected,"Stale checkbox state rejected");
            items=Desk.Scan(t,ct);
            var steps=Flow.Plan(t,"turn off Focus mode then turn on Quiet hours then click Decrease",items);
            Assert(steps.Count==3,"Plan three steps");
            rejected=false;try{Flow.Plan(t,"click Increase then click Decrease",items);}catch{rejected=true;}
            Assert(rejected,"Unverified intermediate action rejected");
            rejected=false;try{Flow.Plan(t,"turn on Quiet hours then turn on Quiet hours",items);}catch{rejected=true;}
            Assert(rejected,"Duplicate workflow step rejected");
            uint stamp=Executor.Stamp();
            foreach(var step in steps)Executor.Dispatch(t,step.Control,step.Verb,"",stamp,ct);
            items=Desk.Scan(t,ct);
            Assert(items.Any(x=>x.Name=="Quiet hours"&&x.State=="On")&&items.Any(x=>x.Name=="Focus mode"&&x.State=="Off")&&root.FindFirst(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(prop,"Count   /   0"))!=null,"Three-step workflow readback");
            var edit=items.First(x=>x.Kind=="Edit");
            Assert(Executor.Dispatch(t,edit,"write","Click Increase",stamp,ct).StartsWith("Text verified"),"Draft treated as literal text");
            rejected=false;try{Flow.Write(t,edit,"Overwrite",ct);}catch{rejected=true;}
            Assert(rejected,"Non-empty field protected");
            rejected=false;try{Executor.Unchanged(Executor.Stamp()^0x80000000u);}catch{rejected=true;}
            Assert(rejected,"New user input cancels dispatch");
            items=Desk.Scan(t,ct);
            var grid=items.First(x=>x.Name=="Grid view");
            Assert(Executor.Dispatch(t,grid,"select","",stamp,ct).StartsWith("Verified"),"Radio selection in separate worker");
            rejected=false;
            try{Executor.Dispatch(t,grid,"select","",stamp,ct);}catch{rejected=true;}
            Assert(rejected,"Stale radio action rejected");
            using(var timeout=new CancellationTokenSource(10000)){
                var lines=System.Threading.Tasks.Task.Run(()=>Vision.Read(t,timeout.Token)).GetAwaiter().GetResult();
                Assert(lines.Any(x=>x.Name.ToLower().Contains("increase")&&x.Area.Width>0&&x.Kind=="Text"),"Windows OCR on isolated window");
                var before=lines.First(x=>x.Name.ToLower().Contains("increase"));
                Thread.Sleep(2000);
                var next=System.Threading.Tasks.Task.Run(()=>Vision.Read(t,timeout.Token)).GetAwaiter().GetResult();
                Assert(Desk.Fresh(next,before)!=null,"Repeated OCR refresh and coordinate stability");
            }
            return 0;
        }catch(Exception ex){log.Add("FAIL   "+ex.ToString());return 1;}
        finally{
            if(proc!=null&&!proc.HasExited)proc.CloseMainWindow();
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt"),log);
        }
    }
    // Runs Voice.exe's isolated PCM-preprocess checks (no model load, mic, files or network).
    static int VoicePreprocessTest(){
        var lines=new List<string>();int code=1;
        try{
            var psi=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Speech\Voice.exe"),"--preprocess-test"){
                UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true,
                StandardOutputEncoding=System.Text.Encoding.UTF8
            };
            using(var proc=Process.Start(psi)){
                string line;while((line=proc.StandardOutput.ReadLine())!=null)lines.Add(line);
                proc.WaitForExit(15000);
                code=proc.HasExited&&proc.ExitCode==0&&lines.Count>=10&&!lines.Any(l=>l.StartsWith("FAIL"))?0:1;
            }
        }catch(Exception e){lines.Add("FAIL  "+e.Message);}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-preprocess-tests.txt"),lines);
        return code;
    }
    // Runs Voice.exe's isolated CTC beam-decode checks (no model load, mic, files or network).
    static int VoiceDecodeTest(){
        var lines=new List<string>();int code=1;
        try{
            var psi=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Speech\Voice.exe"),"--decode-test"){
                UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true,
                StandardOutputEncoding=System.Text.Encoding.UTF8
            };
            using(var proc=Process.Start(psi)){
                string line;while((line=proc.StandardOutput.ReadLine())!=null)lines.Add(line);
                proc.WaitForExit(15000);
                code=proc.HasExited&&proc.ExitCode==0&&lines.Count>=8&&!lines.Any(l=>l.StartsWith("FAIL"))?0:1;
            }
        }catch(Exception e){lines.Add("FAIL  "+e.Message);}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-decode-tests.txt"),lines);
        return code;
    }
    [STAThread] public static int Main(string[] args){
        Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(args.Contains("--observe-window"))return Observation.Worker();
        if(args.Contains("--policy-test"))return PolicyTests.Run();
        if(args.Contains("--speech-decode-test"))return VoiceDecodeTest();
        if(args.Contains("--speech-preprocess-test"))return VoicePreprocessTest();
        if(args.Contains("--planner-test"))return DialogueTests.Planner();
        if(args.Contains("--approved-step"))return Executor.Worker();
        if(args.Contains("--action-worker"))return ActionAgent.Worker();
        if(args.Contains("--chat-worker"))return ChatPage.Worker();
        if(args.Contains("--picture-test"))return NextTests.PracticePicture();
        if(args.Contains("--model-test"))return NextTests.Live(args.Length>1?args[1]:"goals");
        if(args.Contains("--scroll-worker"))return ScrollAgent.Worker();
        if(args.Contains("--scroll-test"))return ScrollFixture.Run();
        if(args.Contains("--scroll-fixture"))return ScrollFixture.Show();
        if(args.Length>0&&args[0]=="--speech-test")return VoiceTests.Run(args.Length>1?args[1]:null);
        if((args.Length==0||args.Contains("--summon"))&&Shortcut.WakeExisting())return 0;
        if(args.Contains("--shortcut-test"))return Shortcut.Test();
        if(args.Contains("--agent-test"))return AgentTests.Run();
        if(args.Contains("--voice-action-test"))return VoiceActionTest.Run();
        if(args.Contains("--speech-pipeline-test"))return VoiceActionTest.Pipeline();
        if(args.Contains("--speech-extended-test"))return VoiceActionTest.Pipeline(true);
        if(args.Contains("--natural-commands-test"))return NaturalCommandTests.Run(false);
        if(args.Contains("--voice-variety-test"))return VoiceVarietyTests.Run(args.Length>1?args[1]:null);
        if(args.Contains("--natural-audio-test"))return NaturalCommandTests.Run(true);
        if(args.Contains("--setup-test"))return Settings.Test();
        if(args.Contains("--direct-test"))return DirectTests.Run();
        if(args.Contains("--offline-test"))return Checks.Run();
        if(args.Contains("--test"))return Test();
        if(args.Contains("--practice")){Application.Run(new Practice());return 0;}
        if(!args.Contains("--layout")&&!Ready.Check())return 1;
        return Shell.Start(args);
    }
}
}





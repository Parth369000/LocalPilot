using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LocalPilot {
// Messages in a pretend chat app: Tests/ChatPage.html in a separate Edge window with an empty, temporary profile and no network.
// The real WhatsApp and the user's own browser are never used.
internal sealed partial class Shell {
    internal static int BarChatTest(){
        var app=new Application();var s=TestBar();s.w.Title="LocalPilot   /   Studio chat test";
        s.EnterBar();s.w.ContentRendered+=(o,e)=>s.CheckChat();
        app.Run(s.w);return s.results.Any(x=>x.StartsWith("FAIL"))?1:0;
    }
    Process page;string profile;string pageMode="";
    const string PageTitle="LocalPilot chat practice";
    void StartPage(string mode){
        StopPage();pageMode=mode;
        string edge=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Microsoft\Edge\Application\msedge.exe");
        string file=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\..\Tests\ChatPage.html"));
        Require(File.Exists(edge)&&File.Exists(file),"Edge or the practice page is missing");
        profile=Path.Combine(Path.GetTempPath(),"LocalPilot-chat-practice-"+Guid.NewGuid().ToString("N"));
        page=Process.Start(new ProcessStartInfo(edge,"--app=\""+new Uri(file).AbsoluteUri+"#"+mode+"\" --user-data-dir=\""+profile+"\" --no-first-run --no-default-browser-check --disable-sync --disable-extensions "+
            "--disable-background-networking --disable-component-update --disable-domain-reliability --disable-breakpad --proxy-server=127.0.0.1:9 --window-size=900,560 --window-position=40,40"){UseShellExecute=false});
    }
    void StopPage(){
        if(page==null)return;
        try{if(!page.HasExited){page.CloseMainWindow();if(!page.WaitForExit(3000))page.Kill();}}catch(Exception){}
        page.Dispose();page=null;
        for(int i=0;i<12;i++)try{Directory.Delete(profile,true);break;}catch(DirectoryNotFoundException){break;}catch(Exception){System.Threading.Thread.Sleep(250);}
    }
    Target PageWindow(){return page==null?null:Desk.Windows(true).FirstOrDefault(x=>x.Pid==page.Id&&x.Title.StartsWith(PageTitle,StringComparison.Ordinal));}
    int SentCount(){var t=PageWindow();var m=Regex.Match(t==null?"":t.Title,@"\((\d+)\)");return m.Success?Int32.Parse(m.Groups[1].Value):0;}
    // What the page shows as sent, and the draft that is in the message box.
    List<string> SentLines(){
        var uia=Uia.Start();var all=uia.ElementFromHandle(PageWindow().H).FindAll(4,uia.PropertyCondition(Uia.TypeId,Uia.Text));var seen=new HashSet<string>();var lines=new List<string>();
        for(int i=0;i<all.Length();i++){var e=all.Get(i);if(seen.Add(Uia.Id(e))&&Regex.IsMatch(e.Name()??"",@"^(?:Asha|Krupa|Krupalini|Family Group|Ravi|Meera|Office|Dev|Nisha|Zoya)[^:]*: "))lines.Add(e.Name());}
        return lines;
    }
    string Draft(){
        var uia=Uia.Start();var e=uia.ElementFromHandle(PageWindow().H).FindFirst(4,uia.AndCondition(uia.PropertyCondition(Uia.TypeId,Uia.Edit),uia.PropertyConditionEx(Uia.NameId,"Type a message",3)));
        return e==null?null:e.Name().Substring("Type a message to ".Length)+" | "+((IUiaValue)e.Pattern(Uia.ValueId)).Value().Trim();
    }
    async void CheckChat(){
        if(results.Count>0)return;results.Add("INFO  A pretend chat page in a separate Edge window without network. Test audio only, no microphone.");
        try{
            if(!registered&&Desk.RegisterHotKey(hwnd,17,0x4003,0x7A)){registered=true;shortcut="Ctrl+Alt+F11";}
            if(directKey==""&&Desk.RegisterHotKey(hwnd,19,0x4003,0x55))directKey="Ctrl+Alt+U";
            Require(registered,"No Stop key free");
            var idle=Stopwatch.StartNew();
            while(unchecked((uint)Environment.TickCount-Executor.Stamp())<4000){Require(idle.Elapsed.TotalSeconds<60,"The PC was in use. Nothing was tested.");await Task.Delay(200);}
            Round(true);PlaceBar();simulating=true;voiceAllowed=true;fixtureStamp=Executor.Stamp();
            chatWindow=PageWindow;openChatApp=()=>{if(page==null)StartPage("");else Desk.SetForegroundWindow(PageWindow().H);};
            bool asked=false;string expected="";
            Func<string,Task> ask=async words=>{await Hotkey();input.Focus();input.Text=words;L("State").Text="(before)";asked=false;Press(0x0D);await Until(()=>busy||L("State").Text!="(before)","task starts",3000);};
            Func<Task> end=async ()=>{var c=Stopwatch.StartNew();while(busy||this.review){if(barAnswer!=null){asked=true;return;}Require(c.Elapsed.TotalSeconds<40,"finish");await Task.Delay(30);}};
            Action note=()=>results.Add("INFO    "+L("State").Text+" · "+ShortWords(L("Status").Text,170));
            Func<string,int,Task> sent=async (state,count)=>{await end();note();Require(!asked,"it asked for approval");Require(L("State").Text==state,"wrong result");await Task.Delay(250);Require(SentCount()==count,"sent count "+SentCount());};
            Func<string,int,Task> not=async (state,count)=>{await end();note();Require(!asked,"it asked for approval");Require(L("State").Text.StartsWith(state),"wrong result");await Task.Delay(400);Require(SentCount()==count,"sent count "+SentCount());};
            await Trial("Your sentence: opens the app, finds the chat, sends “hi”, with no approval step",async ()=>{
                var clock=Stopwatch.StartNew();await ask("open whatsapp and find the Krupa chat and send a hi message");await sent("Sent to Krupa \u2764\ufe0f",1);
                results.Add("INFO    whole task "+clock.ElapsedMilliseconds+" ms, including starting the app and the 3 second notice");
                var lines=SentLines();Require(lines.Count==1&&lines[0]=="Krupa \u2764\ufe0f: hi","page shows "+String.Join(" / ",lines));});
            await Trial("A chat that only the search can find",async ()=>{await ask("open whatsapp and send good morning to Zoya");await sent("Sent to Zoya",2);Require(SentLines().Last()=="Zoya: good morning","page shows "+SentLines().Last());});
            await Trial("A first name that fits exactly one chat",async ()=>{await ask("send hi to Nisha on whatsapp");await sent("Sent to Nisha Mehta",3);});
            await Trial("Two people with that name: it asks, and sends only to the one you choose",async ()=>{
                await ask("open whatsapp and send hello to Ravi");await not("Which chat?",3);var cards=C<StackPanel>("Cards").Children.OfType<Button>().ToList();
                var names=cards.Select(x=>((StackPanel)x.Content).Children.OfType<TextBlock>().First().Text).ToList();Require(names.SequenceEqual(new[]{"Ravi Patel","Ravi Shah"}),"offers "+String.Join(",",names));
                cards[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>busy,"starts",2000);await sent("Sent to Ravi Shah",4);Require(SentLines().Last()=="Ravi Shah: hello","page shows "+SentLines().Last());});
            await Trial("“Which chat?” can be answered in words",async ()=>{
                await ask("open whatsapp and send ok to Ravi");await not("Which chat?",4);await ask("the first one");await sent("Sent to Ravi Patel",5);});
            await Trial("Two identical chat names: stops",async ()=>{await ask("send hi to Dev on whatsapp");await not("Could not finish",5);});
            await Trial("No chat with that name: sends nothing",async ()=>{await ask("send hi to Bhavna on whatsapp");await not("I cannot find Bhavna",5);});
            await Trial("Unsent words already in the chat are left alone",async ()=>{await ask("send hi to Meera Joshi on whatsapp");await not("Could not finish",5);Require(Draft()=="Meera Joshi | half written","draft is "+Draft());});
            await Trial("Esc during the notice stops it, and the words stay as a draft",async ()=>{
                await ask("send thank you to Asha on whatsapp");await Until(()=>L("State").Text.StartsWith("Sending to Asha"),"notice",20000);results.Add("INFO    "+L("State").Text+" · "+L("Status").Text);Picture("9-chat");
                await Task.Delay(400);keybd_event(0x1B,0,0,UIntPtr.Zero);await Task.Delay(80);keybd_event(0x1B,0,2,UIntPtr.Zero);await not("Not sent",5);Require(Draft()=="Asha | thank you","draft is "+Draft());});
            await Trial("Asking again sends that same draft once",async ()=>{await ask("send thank you to Asha on whatsapp");await sent("Sent to Asha",6);Require(SentLines().Last()=="Asha: thank you","page shows "+SentLines().Last());});
            await Trial("Only moving the mouse does not stop it",async ()=>{
                await ask("send ok to Asha on whatsapp");await Until(()=>L("State").Text.StartsWith("Sending to Asha"),"notice",20000);
                for(int i=0;i<8;i++){mouse_event(1,i%2==0?6:-6,0,0,UIntPtr.Zero);await Task.Delay(90);}await sent("Sent to Asha",7);});
            await Trial("Another window coming to the front stops it",async ()=>{
                await ask("send bye to Asha on whatsapp");await Until(()=>L("State").Text.StartsWith("Sending to Asha"),"notice",20000);ClickOwnBar();await not("Not sent",7);Require(Draft()=="Asha | bye","draft is "+Draft());});
            await Trial("Missing details are asked one at a time, then it sends",async ()=>{
                await ask("open whatsapp and send a message");await end();note();Require(L("State").Text=="Need a detail"&&L("Status").Text.StartsWith("Who is it for"),"no question");
                await ask("Krupa");await end();note();Require(L("Status").Text.StartsWith("What should it say to Krupa"),"no second question");
                await ask("see you at 5, bring the plan & \"notes\"");await sent("Sent to Krupa \u2764\ufe0f",8);Require(SentLines().Last()=="Krupa \u2764\ufe0f: see you at 5, bring the plan & \"notes\"","page shows "+SentLines().Last());});
            await Trial("Without the app's name it asks for approval first",async ()=>{
                await ask("send a message to Krupa saying hello");await end();Require(asked,"no approval");barAnswer(false);await Until(()=>!busy&&!this.review,"declined",5000);note();Require(L("State").Text=="Cancelled"&&SentCount()==8,"it ran");});
            await Trial("Gujarati words arrive exactly",async ()=>{await ask("વોટ્સએપ ખોલો અને Krupa ને કેમ છો મોકલો");await sent("Sent to Krupa \u2764\ufe0f",9);Require(SentLines().Last()=="Krupa \u2764\ufe0f: કેમ છો","page shows "+SentLines().Last());});
            await Trial("Opening a chat types nothing",async ()=>{await ask("open whatsapp and open the Office chat");await sent("Opened Office",9);Require(Draft()=="Office | ","draft is "+Draft());});
            Func<Task> talk1=async ()=>{Stop();Desk.SetForegroundWindow(PageWindow().H);await Task.Delay(300);await Hotkey();var wait=Stopwatch.StartNew();while(mic==null&&wait.ElapsedMilliseconds<1200)await Task.Delay(30);if(mic==null)TapMic();await Ready();};
            Func<string,string,int,Task> spoken=async (words,to,count)=>{
                await talk1();await Say(words);await Until(()=>busy,"task starts",9000);results.Add("INFO    heard: "+input.Text);await end();note();Require(!asked,"it asked for approval");
                if(L("State").Text!="Sent to "+to){
                    Require(L("State").Text=="Did you mean "+to+"?"&&SentCount()==count-1,"wrong result");
                    await Ready();await Say("yes");await Until(()=>busy,"yes starts it",9000);results.Add("INFO    heard: "+input.Text);await end();note();
                }
                Require(L("State").Text=="Sent to "+to,"not sent");await Task.Delay(250);Require(SentCount()==count,"sent count "+SentCount());results.Add("INFO    page: "+SentLines().Last());};
            await Trial("Spoken: a name heard a little wrong is confirmed with “yes”",async ()=>await spoken("open whatsapp and send good night to asha","Asha",10));
            await Trial("A confirmed name is not asked about twice, until the notice is stopped",async ()=>{
                Stop();confirmed.Clear();
                await ask("open whatsapp and send one to asher");await not("Did you mean Asha?",10);await ask("yes");await sent("Sent to Asha",11);
                await ask("open whatsapp and send two to asher");await Until(()=>L("State").Text.StartsWith("Sending to Asha"),"notice without a question",20000);
                await Task.Delay(300);keybd_event(0x1B,0,0,UIntPtr.Zero);await Task.Delay(80);keybd_event(0x1B,0,2,UIntPtr.Zero);await not("Not sent",11);
                await ask("open whatsapp and send two to asher");await not("Did you mean Asha?",11);await ask("yes");await sent("Sent to Asha",12);});
            await Trial("Spoken: your sentence",async ()=>await spoken("open whatsapp and find the krupa chat and send a hi message","Krupa \u2764\ufe0f",13));
            await Trial("Spoken: “stop” during the notice ends it",async ()=>{
                NoticeMs=9000;await talk1();await Say("open whatsapp and send hello to office");await Until(()=>busy,"task starts",9000);results.Add("INFO    heard: "+input.Text);
                await Until(()=>L("State").Text.StartsWith("Sending to")||!busy,"notice",20000);Require(busy,"no notice");await Until(()=>ear!=null&&ear.Loaded,"listening",6000);await Say("stop",false,ear);
                await Until(()=>!busy,"stops",6000);note();await Task.Delay(500);Require(SentCount()==13,"sent count "+SentCount());});
            Stop();NoticeMs=3000;
            await Trial("A list that answers only to a real click",async ()=>{StartPage("mouse");await Until(()=>PageWindow()!=null,"page",15000);await ask("send hi to Krupa on whatsapp");await sent("Sent to Krupa \u2764\ufe0f",1);});
            await Trial("No Send button to press: uses Enter once",async ()=>{StartPage("nosend");await Until(()=>PageWindow()!=null,"page",15000);await ask("send hi to Krupa on whatsapp");await sent("Sent to Krupa \u2764\ufe0f",1);});
            await Trial("If the message box does not empty, it says so and does not send twice",async ()=>{StartPage("stuck");await Until(()=>PageWindow()!=null,"page",15000);await ask("send hi to Krupa on whatsapp");await not("Could not finish",1);Require(L("Status").Text.Contains("did not empty"),"wrong words");});
            if(expected!="")results.Add(expected);
        }catch(Exception x){results.Add("FAIL  "+x.Message);}
        finally{
            simulating=false;Stop();StopPage();foreach(var p in children){try{if(!p.HasExited)p.CloseMainWindow();}catch(Exception){}p.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"chat-tests.txt"),results);w.Close();
        }
    }
}
}

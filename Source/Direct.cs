using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace LocalPilot {
internal sealed class Command {
#if LOCAL_ONLY
    internal static readonly bool LocalOnly=true;
#else
    internal static readonly bool LocalOnly=false;
#endif
    internal bool OnlineDestination {
        get{return Kind=="Web"||Kind=="Browser"||Kind=="App"&&(Label=="Chrome"||Label=="Edge");}
    }
    internal bool BlockedOffline {get{return LocalOnly&&(OnlineDestination||Missing=="google"||Missing=="youtube"||Missing=="chrome"||Missing=="edge");}}
    public string Kind,Value,Label;
    public bool Explicit;
    // Only a completed, current turn can consume these. Suggestions still go through review.
    internal string Missing,Original,FieldName;
    internal Item Expected;
    internal Target Bound;
    internal bool Suggested;
    internal Command(string kind,string value,string label,bool active=true){Kind=kind;Value=value;Label=label;Explicit=active;}
    static Command Help(string message){return new Command("Help",message,"Check command",false);}
    static string Win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string[] Roots(){return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)};}
    static Command Open(string name){
        var c=Known(name);
        // Offline mode keeps websites closed, but an installed app with that name can open.
        if(c.Kind=="Web"&&LocalOnly)return InstalledApps.Open(name,true)??c;
        return c.Kind=="Help"&&!c.Suggested?InstalledApps.Open(name)??c:c;
    }
    static Command Known(string name){
        // A phonetic near-match can only offer the fixed app with an explicit review.
        if(Regex.IsMatch(name.Trim(),@"^no(?:t|te|td|tde|tdee|de) ?pa+d{1,2}[.!?]*$",Opt)&&
           !Regex.IsMatch(name.Trim(),@"^note ?pad[.!?]*$",Opt))
            return new Command("App",Path.Combine(Environment.SystemDirectory,"notepad.exe"),"Notepad"){Suggested=true,Original="open "+name};
        switch(name.Trim().TrimEnd('.','!','?','।').ToLowerInvariant()){
            case "calculator":case "calc":case "कैलकुलेटर":case "कैलक्युलेटर":case "કેલ્ક્યુલેટર":case "કેલક્યુલેટર":return new Command("App",Path.Combine(Environment.SystemDirectory,"calc.exe"),"Calculator");
            case "notepad":case "note pad":case "नोटपैड":case "नोट पैड":case "નોટપેડ":case "નોટ પેડ":return new Command("App",Path.Combine(Environment.SystemDirectory,"notepad.exe"),"Notepad");
            case "paint":case "पेंट":case "પેઇન્ટ":return new Command("App",Path.Combine(Environment.SystemDirectory,"mspaint.exe"),"Paint");
            case "explorer":case "file explorer":case "files":case "फाइल एक्सप्लोरर":case "ફાઇલ એક્સપ્લોરર":return new Command("App",Path.Combine(Win,"explorer.exe"),"File Explorer");
            case "desktop":case "डेस्कटॉप":case "ડેસ્કટોપ":return new Command("Folder",Roots()[0],"Desktop");
            case "documents":case "डॉक्यूमेंट्स":case "ડોક્યુમેન્ટ્સ":return new Command("Folder",Roots()[1],"Documents");
            case "downloads":case "डाउनलोड":case "डाउनलोड्स":case "ડાઉનલોડ":case "ડાઉનલોડ્સ":return new Command("Folder",Roots()[2],"Downloads");
            case "pictures":return new Command("Folder",Roots()[3],"Pictures");
            case "google":case "गूगल":case "ગૂગલ":return new Command("Web","https://www.google.com/","Google");
            case "youtube":case "you tube":case "यूट्यूब":case "यूट्यूब्":case "યુટ્યુબ":case "યૂટ્યૂબ":case "યુટ્યૂબ":return new Command("Web","https://www.youtube.com/","YouTube");
            case "github":case "git hub":return new Command("Web","https://github.com/","GitHub");
            case "gmail":case "जीमेल":case "જીમેલ":return new Command("Web","https://mail.google.com/","Gmail");
            case "chatgpt":case "chat gpt":return new Command("Web","https://chatgpt.com/","ChatGPT");
            case "claude":return new Command("Web","https://claude.ai/","Claude");
            default:return Dialogue.SafeTopic(name)?
                new Command("Help","No exact app found. Check the name or review a suggestion.","Choose a task",false){Missing="intent"}:
                Help("Only named apps and sites are supported. No program path or web address was opened.");
        }
    }
    const string Search=@"(?:search(?: google| the web)?(?: for)?|google(?: search)?(?: for)?|web|सर्च(?: करो| करें)?|खोजो|શોધો|સર્ચ(?: કરો)?)";
    const string Video=@"(?:you ?tube|यूट्यूब|यू ट्यूब|યુટ્યુબ|યૂટ્યૂબ|યુટ્યૂબ|યુટયુબ)";
    const string End=@"\s+(?:सर्च करो|सर्च करें|खोजो|खोजें|शोधो|શોધો|શોધી આપો|સર્ચ કરો|સર્ચ કર)[।.!?]*$";
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    public static Command Parse(string raw){
        string s=raw.Trim();
        if(s=="")return Help("Type a search or choose a shortcut.");
        if(s.Length>500)return Help("Keep your request under 500 characters.");
        if(s.Any(Char.IsControl))return Help("Use one line for a Direct request.");
        // Preserve literal text before normalizing whitespace in the command grammar.
        string literal=NaturalSpeech.WithoutCourtesy(s);
        var payload=NoteAgent.Parse(literal)??Lesson.Parse(literal)??ChatTask.Parse(literal)??AppTask.Parse(literal)??DirectField.Parse(literal);
        if(payload!=null)return payload;
        s=NaturalSpeech.Normalize(Regex.Replace(s,@"\s+"," "));
        s=Regex.Replace(s,@"^(?:please|कृपया|કૃપા કરીને) ","",Opt);
        s=Regex.Replace(s,@"^(?:(?:can|could|would|will) you (?:please )?|please |i want you to |hey pilot |local pilot )","",Opt);
        s=Regex.Replace(s,@"^(?:open up|bring up|go ahead and open) ","open ",Opt);
        s=Regex.Replace(s,@"^(?:look up|search the internet for) ","search for ",Opt);
        // Drop a closing courtesy only from a control, scroll or timer request.
        // Searches, questions, notes and draft text keep their exact words.
        if(Regex.IsMatch(s,@"^(?:(?:click|press|tap|turn|switch|select|choose|enable|disable|check|uncheck|scroll|page) .+|(?:set|start|cancel|stop) (?:.+ )?timer(?: .+)?),? please[.!?]*$",Opt))
            s=Regex.Replace(s,@",? please[.!?]*$","",Opt);
        var agent=Dialogue.Missing(s)??GoalAgent.Parse(s)??Shell.ScreenQuestion(s)??ActionAgent.Parse(s)??FileOpener.Parse(s)??NoteAgent.Parse(s)??DirectField.Parse(s)??TimeAgent.Parse(s)??ScrollAgent.Parse(s)??AppSequence.Parse(s);
        if(agent!=null)return agent;
        // A destination-like suffix can be part of a local filename.
        var file=Regex.Match(s,@"^(?:(?:find|search)(?: for)? (?:a )?)?(?:files?|फाइल|फ़ाइल|ફાઇલ|ફાઈલ)(?: for)?(?: (.+))?$",Opt);
        if(file.Success)return FindFiles(file.Groups[1].Value);
        agent=LaunchAgent.Parse(s)??WindowAgent.Parse(s)??Dialogue.WindowWords(s)??Shell.ParseContext(s)??ControlAgent.Parse(s);
        if(agent!=null)return agent;
        if(Regex.IsMatch(s,@"^(?:delete|erase|remove|send|submit|pay|buy|shutdown|shut down|restart|reboot|format|execute|install|uninstall|close|kill|run|download|upload|publish|share|type|write|save|move|copy|paste|change|set|create)\b",Opt))return Help("This action needs manual control. Say a supported task or use Run steps for review.");
        var m=Regex.Match(s,@"^(?:(?:open|launch|start|खोलो|खोलें|ખોલો) (.+)|(.+?) (?:खोलो|खोलें|खोल दो|चालू करो|ખોલો|ખોલી આપો|ચાલુ કરો)[.!?।]*)$",Opt);
        if(m.Success)return Open(m.Groups[1].Value+m.Groups[2].Value);
        m=Regex.Match(s,@"^(?:ask(?: ai)?|पूछो|પૂછો)(?: (.+))?$",Opt);
        if(m.Success)return m.Groups[1].Success?new Command("Ask",m.Groups[1].Value,"Ask offline"):Help("Add a question after Ask.");
        m=Regex.Match(s,@"^find(?: (.+))?$",Opt);
        if(m.Success||Regex.IsMatch(s,@" (?:फाइल|फ़ाइल|ફાઇલ|ફાઈલ)"+End,Opt))
            return FindFiles(m.Success?m.Groups[1].Value:s);
        if(Regex.IsMatch(s,@"^(?:open|launch|start|search|search for|web)$",Opt))return Help("Add a search or app name.");
        bool yt=Regex.IsMatch(s,@"^(?:search )?"+Video+@"(?: |$)| on "+Video+"$",Opt);
        bool prefix=Regex.IsMatch(s,@"^(?:"+Search+@"|(?:गूगल|ગૂગલ) (?:पर|પર)) ",Opt);
        bool explicitSearch=yt||prefix||Regex.IsMatch(s,End,Opt);
        if(!explicitSearch&&Regex.IsMatch(s,@"^(?:calculator|notepad|paint|downloads|documents|file explorer|gmail|github|google|chatgpt|claude)$",Opt))return Open(s);
        if(!explicitSearch)return Dialogue.Question(s)??new Command("Help","Say a different task, or choose how to use these words.","Choose a task",false){Missing="intent"};
        if(yt){
            s=Regex.Replace(s,@"^(?:search )?"+Video+@"(?: पर| પર)?(?: search)?(?: for)?(?: |$)| on "+Video+"$","",Opt);
            if(s=="")return Open("youtube");
        }
        s=Regex.Replace(s,@"^(?:"+Search+@"|(?:गूगल|ગૂગલ) (?:पर|પર)) ","",Opt);
        s=Regex.Replace(s,End,"",Opt).Trim();
        if(s=="")return Help("Add search terms.");
        return new Command("Web",(yt?"https://www.youtube.com/results?search_query=":"https://www.google.com/search?q=")+Uri.EscapeDataString(s),yt?"YouTube":"Google",explicitSearch);
    }
    static Command FindFiles(string words){
        string q=Regex.Replace(words,End,"",Opt);
        q=Regex.Replace(q,@" (?:फाइल|फ़ाइल|ફાઇલ|ફાઈલ)$","").Trim();
        return q==""?Help("Add part of a file name."):new Command("Files",q,"Find files");
    }
    public static List<string> Files(string term,IEnumerable<string> roots,CancellationToken ct,out bool partial){
        var q=new Queue<string>(roots.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase));
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hits=new List<string>();var clock=Stopwatch.StartNew();int count=0;partial=false;
        const FileAttributes skip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint;
        while(q.Count>0){
            ct.ThrowIfCancellationRequested();
            try{
                var dir=new DirectoryInfo(q.Dequeue());
                if(!visited.Add(dir.FullName.TrimEnd(Path.DirectorySeparatorChar))||!dir.Exists||(dir.Attributes&skip)!=0)continue;
                foreach(var f in dir.EnumerateFileSystemInfos()){
                    ct.ThrowIfCancellationRequested();
                    if(++count>60000||clock.ElapsedMilliseconds>6000||hits.Count>=30){partial=true;return hits;}
                    if((f.Attributes&skip)!=0)continue;
                    if((f.Attributes&FileAttributes.Directory)!=0)q.Enqueue(f.FullName);
                    else if(f.Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)hits.Add(f.FullName);
                }
            }catch(IOException){partial=true;}catch(UnauthorizedAccessException){partial=true;}
        }
        return hits;
    }
    public static void Launch(string path,string args=""){
        using(var process=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=true})){}
    }
}
internal sealed partial class Shell {
    string directKey="";
    // Local file boundaries are separate from web and app dispatch.
    Func<string[]> fileRoots=Command.Roots;
    Action<string,string> openLocalFile=Command.Launch;
    void Summon(){
        if(review||!w.IsEnabled)return;
        if(bar&&!w.IsVisible){PlaceBar();w.Show();}
        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        w.Activate();Desk.SetForegroundWindow(hwnd);
        if(mode!="Direct")Mode("Direct");
        input.Focus();input.SelectAll();
    }
    void Examples(){
        var cards=C<StackPanel>("Cards");cards.Children.Clear();
        L("QuickTitle").Text="Task agents";

        string[] labels={"Read this window","Think through a question","Find a control","Open and arrange","WhatsApp message","Local files","Count controls","Scroll · review","Practice workflow","Local timer","Work on a goal · review","Shortcuts · review","Show me how"};
        string[] examples={"describe this window","think through how to organize a small project","where is Focus mode","open Notepad then maximize it","open WhatsApp and send hi to Krupa","find file invoice","how many buttons are visible?","scroll down one page","turn on Focus mode then click Increase","set a timer for five minutes","goal: reduce distractions","undo that","show me how to turn on Focus mode"};
        string[] prefixes={"","think through ","where is ","","open WhatsApp and send hi to ","find file ","","","","","goal: ","","show me how to "};
        for(int i=0;i<labels.Length;i++){
            string example=examples[i];int start=prefixes[i].Length;
            Card(labels[i],example,()=>{input.Text=example;input.Focus();input.Select(start,example.Length-start);});
        }
        BarState();
    }
    void Card(string title,string hint,Action action){
        var stack=new StackPanel{Width=bar?590:267};
        stack.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=15,TextTrimming=TextTrimming.CharacterEllipsis});
        stack.Children.Add(new TextBlock{Text=hint,Foreground=Paint("#496760"),FontWeight=FontWeights.Normal,FontSize=13,Margin=new Thickness(0,3,0,0),TextTrimming=TextTrimming.CharacterEllipsis});
        var b=new Button{Content=stack,ToolTip=hint,Background=Paint("#F0F5F3"),Margin=new Thickness(0,0,0,7),Padding=new Thickness(10,11,10,11)};
        b.Click+=(s,e)=>action();C<StackPanel>("Cards").Children.Add(b);
    }
    void PreviewDirect(){
        if(mode!="Direct")return;
        var c=Command.Parse(input.Text);
        B("Go").Content=(input.Text.Trim()==""?"Enter task":c.Label)+"    →";
        L("Destination").Text=c.BlockedOffline?"Offline · destination blocked":
            (c.Kind=="Web"||c.Kind=="Browser")?"Review online  ·  "+c.Label:c.Kind=="Chat"?"Uses the WhatsApp app":c.Kind=="Note"?"Saves a new text file in Documents":c.Kind=="Control"?"Use the selected window":c.Kind=="Help"?"Choose a supported task.":"On device  ·  "+c.Label;
    }
    async Task Direct(string text,int v,IntPtr origin=default(IntPtr),Command chosen=null,bool parsed=false){
        // "parsed" means chosen is only the plain reading of these words, not something the user picked from a list.
        bool open=chosen==null||parsed;
        var ct=cancel.Token;string asked=null;
        var ended=new TaskCompletionSource<bool>();var job=new Unfinished{Text=text,Ending=ended.Task};running=job;paperwork=null;
        try{
            if(chosen==null)TakeAgain();
            uint stamp=Executor.Stamp();
            if(origin!=IntPtr.Zero){spokenInputStamp=Settled(spokenInputStamp);if(Desk.GetForegroundWindow()!=origin)throw new Exception("Focus changed during speech.");}
            touchMark=barTouch;
            var answer=open?Answered(text):null;if(!open)openQuestion=null;
            var c=answer!=null?new Command("Chat",text,"WhatsApp message"):chosen??Command.Parse(text);
            if(c.Kind!="Follow")ClearContext();
            var named=open&&(origin==IntPtr.Zero||bar)?NamedApps(text,c):null;
            // Typed requests with no fixed meaning become a reviewed goal for the selected window.
            if(c.Kind=="Help"&&c.Missing=="intent"&&(origin==IntPtr.Zero||bar&&target!=null&&(origin==hwnd||origin==target.H))&&Thinker.Available&&registered&&target!=null&&labTarget==null&&GoalAgent.Suitable(text))
                c=new Command("Goal",text,"Work on goal");
            if(open)c=named??c;
            asked=c.Kind=="Help"?null:text;job.Now=c;
            if(c.Kind=="Help"&&!c.BlockedOffline){Clarify(text,c,origin,stamp);return;}
            ClearTurn();
            busy=true;
            if(c.BlockedOffline){
                Report("Offline mode","No browser or website opened. Start with “ask” for a local answer or “find file” for a local search.");
                return;
            }
            if(c.Kind=="About"){Examples();Report("Ready","Try “open Notepad”, “calculate 12 times 8”, or choose a window and say “what is selected?”");return;}
            if(c.Bound!=null&&!Same(c.Bound,target))throw new Exception("The selected window changed. Ask again.");
            if(c.Kind=="Goal"){await WorkOnGoal(c.Value,ScreenTarget(origin),v,ct);return;}
            string lead="",maybe=c.Kind=="Ask"&&open&&bar&&target!=null?Lesson.Maybe(text):null;
            if(c.Kind=="Teach"||maybe!=null){
                if(await Teach(maybe??c.Value,maybe==null,ScreenTarget(origin),v,ct))return;
                if(v!=rev)return;
                // Not something this window offers. A general answer in words is better than nothing, and it says so.
                if(maybe==null){lead="I cannot see how to do that in this window. In general: ";c=new Command("Ask","How do I "+c.Value+"? Answer in at most four short sentences for someone using a computer or doing it by hand, not for a programmer.","Ask offline");}
                stamp=Executor.Stamp();
            }
            if(c.Kind=="Chat"){await RunChat(answer??ChatTask.Read(c.Value),v,ct);return;}
            if(c.Kind=="Across"){await RunNamedApps(c.Value,v,ct);return;}
            if(c.Kind=="Keys"){await PressKeys(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Close"){await CloseWindow(c,origin,v,ct);return;}
            if(c.Kind=="Point"){await PointAt(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Field"){await WriteField(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Scroll"){await ScrollWindow(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Time"){RunTime(c);return;}
            if(c.Kind=="AppSequence"){await RunApps(c,v,ct);return;}
            if(c.Kind=="ScreenAsk"){await AnswerWindow(ScreenTarget(origin),c.Value,v,ct);return;}
            if(NeedsReview(c)){
                if(!ApproveDirect(c)||v!=rev){
                    if(v==rev)Report("Cancelled","Nothing sent.");return;
                }
                stamp=acceptedInput;
            }
            ct.ThrowIfCancellationRequested();
            if(NeedsReview(c))Executor.Unchanged(stamp);else stamp=Settled(stamp).Value;
            if(c.Kind=="Window"){
                bool relative=c.Value.EndsWith("|",StringComparison.Ordinal);
                var current=relative?ActiveTaskWindow(origin,c.Value=="2|"):null;
                string result=await WindowAgent.Execute(c,current,ct,stamp,relative?(origin==IntPtr.Zero?hwnd:origin):IntPtr.Zero);
                if(v==rev)Report("Windows",result);return;
            }
            if(c.Kind=="Guide"||c.Kind=="Follow"){await GuideSpeech(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Control"){await RunControl(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Note"){
                string note=await Task.Run(()=>NoteAgent.Create(fileRoots()[1],c.Value,ct,stamp));
                if(v!=rev||ct.IsCancellationRequested)return;
                if(Executor.Stamp()!=stamp){Report("Note saved","User input detected. Notepad will stay closed.");return;}
                openLocalFile(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+note+"\"");
                Report("Note saved","Documents → LocalPilot Notes · "+Path.GetFileName(note));return;
            }
            if(c.Kind=="Browser"){LaunchAgent.Browser(c);Report(c.Label,"Search sent to "+c.Label);return;}
            if(c.Kind=="Ask"){
                Status("Thinking locally",Intelligence.Deliberate(c.Value)?
                    "Checking the question locally. Stop cancels the answer.":"For deeper reasoning, start with “think through”.");
                var a=lead+await Task.Run(()=>Intelligence.Ask(c.Value,null,ct));
                if(v==rev&&!ct.IsCancellationRequested){Report("Offline answer",a);if(mic==null)ShowAnswer(a);else {L("QuickTitle").Text="Offline answer";C<StackPanel>("Cards").Children.Clear();C<StackPanel>("Cards").Children.Add(new TextBlock{Text=a,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});Card("Back to agents","Show examples",Examples);}}return;
            }
            if(c.Kind=="Files"){
                busy=true;Status("Finding files","Checking names in Desktop, Documents, Downloads and Pictures.");
                bool partial=false;
                var rows=await Task.Run(()=>Command.Files(c.Value,fileRoots(),ct,out partial));if(v!=rev||ct.IsCancellationRequested)return;
                C<StackPanel>("Cards").Children.Clear();
                L("QuickTitle").Text="Files  /  "+rows.Count;
                Card("Back to commands","Show examples",Examples);
                foreach(var file in rows){
                    string path=file;
                    if(c.Label=="Open file"){Card(Path.GetFileName(path),Path.GetDirectoryName(path),()=>OpenFound(path));continue;}
                    Card(Path.GetFileName(path),Path.GetDirectoryName(path),()=>{
                        try{if(!File.Exists(path))throw new IOException("File moved or unavailable.");
                            openLocalFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\"");
                        }catch(Exception e){Status("Cannot reveal file",e.Message);}
                    });
                }
                if(origin!=IntPtr.Zero&&Executor.Stamp()==stamp)Summon();
                if(c.Label=="Open file"&&rows.Count==1&&!partial){OpenFound(rows[0]);return;}
                Report(rows.Count+" matches",partial?"Partial results. Refine the name to narrow the search.":rows.Count==0?"Try a shorter part of the file name.":c.Label=="Open file"?"Choose which file to open. You review it first.":"Choose a file on the right to reveal its location.");return;
            }
            if(c.Kind!="Folder"&&c.Kind!="App"&&c.Kind!="Web")throw new Exception("Unsupported command. Nothing launched.");
            if(c.Kind=="Folder"&&!Directory.Exists(c.Value))throw new IOException("Folder unavailable.");
            if(!InstalledApps.Launch(c.Value))Command.Launch(c.Value);
            Report("Opening "+c.Label,c.Kind=="Web"?"Sent to your default browser. Check the browser for results.":"Launch requested from Windows.");
            input.SelectAll();
        }catch(Exception e){if(v==rev&&!ct.IsCancellationRequested){
            if(e.Message.StartsWith("Review cancelled.",StringComparison.Ordinal))Report("Cancelled","Nothing sent.");else Report("Could not finish",e.Message);}}
        finally{
            ended.TrySetResult(true);if(running==job)running=null;
            if(v==rev){if(asked!=null)SessionMemory.Add(asked,actionStatus);busy=false;Footer();}
        }
    }
}
}

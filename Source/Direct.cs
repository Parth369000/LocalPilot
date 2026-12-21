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
    public string Kind,Value,Label;
    public bool Explicit;
    internal Command(string kind,string value,string label,bool active=true){Kind=kind;Value=value;Label=label;Explicit=active;}
    static Command Help(string message){return new Command("Help",message,"Check command",false);}
    static string Win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string[] Roots(){return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)};}
    static Command Open(string name){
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
            default:return Help("Try Calculator, Notepad, Paint, Explorer, Downloads, Documents, Desktop, Pictures, Google, YouTube, Gmail, GitHub, ChatGPT or Claude.");
        }
    }
    const string Search=@"(?:search(?: google| the web)?(?: for)?|google(?: search)?(?: for)?|web|सर्च(?: करो| करें)?|खोजो|શોધો|સર્ચ(?: કરો)?)";
    const string Video=@"(?:you ?tube|यूट्यूब|यू ट्यूब|યુટ્યુબ|યૂટ્યૂબ|યુટ્યૂબ|યુટયુબ)";
    const string End=@"\s+(?:सर्च करो|सर्च करें|खोजो|खोजें|शोधो|શોધો|શોધી આપો|સર્ચ કરો|સર્ચ કર)[।.!?]*$";
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    public static Command Parse(string raw){
        string s=Regex.Replace(raw.Trim(),@"\s+"," ");
        if(s=="")return Help("Type a search or choose a shortcut.");
        s=Regex.Replace(s,@"^(?:please|कृपया|કૃપા કરીને) ","",Opt);
        s=Regex.Replace(s,@"^(?:(?:can|could|would|will) you (?:please )?|please |i want you to |hey pilot |local pilot )","",Opt);
        s=Regex.Replace(s,@"^(?:open up|bring up|go ahead and open) ","open ",Opt);
        s=Regex.Replace(s,@"^(?:look up|search the internet for) ","search for ",Opt);
        var agent=Shell.ScreenQuestion(s)??NoteAgent.Parse(s)??LaunchAgent.Parse(s)??WindowAgent.Parse(s)??Shell.ParseContext(s)??ControlAgent.Parse(s);
        if(agent!=null)return agent;
        if(Regex.IsMatch(s,@"^(?:delete|erase|remove|send|submit|pay|buy|shutdown|shut down|restart|reboot|format|execute|install|uninstall|close|kill|run|download|upload|publish|share|type|write|save|move|copy|paste|change|set|create)\b",Opt))return Help("This action needs manual control. Say a supported task or use Run steps for review.");
        var m=Regex.Match(s,@"^(?:(?:open|launch|start|खोलो|खोलें|ખોલો) (.+)|(.+?) (?:खोलो|खोलें|खोल दो|चालू करो|ખોલો|ખોલી આપો|ચાલુ કરો)[.!?।]*)$",Opt);
        if(m.Success)return Open(m.Groups[1].Value+m.Groups[2].Value);
        m=Regex.Match(s,@"^(?:ask(?: ai)?|पूछो|પૂછો)(?: (.+))?$",Opt);
        if(m.Success)return m.Groups[1].Success?new Command("Ask",m.Groups[1].Value,"Ask offline"):Help("Add a question after Ask.");
        m=Regex.Match(s,@"^(?:(?:(?:find|search)(?: for)? (?:a )?)?(?:files?|फाइल|फ़ाइल|ફાઇલ|ફાઈલ)(?: for)?|find)(?: (.+))?$",Opt);
        if(m.Success||Regex.IsMatch(s,@" (?:फाइल|फ़ाइल|ફાઇલ|ફાઈલ)"+End,Opt)){
            string q=Regex.Replace(m.Success?m.Groups[1].Value:s,End,"",Opt);
            q=Regex.Replace(q,@" (?:फाइल|फ़ाइल|ફાઇલ|ફાઈલ)$","").Trim();
            return q==""?Help("Add part of a file name."):new Command("Files",q,"Find files");
        }
        if(Regex.IsMatch(s,@"^(?:open|launch|start|search|search for|web)$",Opt))return Help("Add a search or app name.");
        bool yt=Regex.IsMatch(s,@"^(?:search )?"+Video+@"(?: |$)| on "+Video+"$",Opt);
        bool prefix=Regex.IsMatch(s,@"^(?:"+Search+@"|(?:गूगल|ગૂગલ) (?:पर|પર)) ",Opt);
        bool explicitSearch=yt||prefix||Regex.IsMatch(s,End,Opt);
        if(!explicitSearch&&Regex.IsMatch(s,@"^(?:calculator|notepad|paint|downloads|documents|file explorer|gmail|github|google|chatgpt|claude)$",Opt))return Open(s);
        if(!explicitSearch)return Help("Unrecognized request. Use ask, ask window, search for, open or find file. Nothing was sent.");
        if(yt){
            s=Regex.Replace(s,@"^(?:search )?"+Video+@"(?: पर| પર)?(?: search)?(?: for)?(?: |$)| on "+Video+"$","",Opt);
            if(s=="")return Open("youtube");
        }
        s=Regex.Replace(s,@"^(?:"+Search+@"|(?:गूगल|ગૂગલ) (?:पर|પર)) ","",Opt);
        s=Regex.Replace(s,End,"",Opt).Trim();
        if(s=="")return Help("Add search terms.");
        return new Command("Web",(yt?"https://www.youtube.com/results?search_query=":"https://www.google.com/search?q=")+Uri.EscapeDataString(s),yt?"YouTube":"Google",explicitSearch);
    }
    public static List<string> Files(string term,IEnumerable<string> roots,CancellationToken ct,out bool partial){
        var q=new Queue<string>(roots.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase));
        var hits=new List<string>();var clock=Stopwatch.StartNew();int count=0;partial=false;
        const FileAttributes skip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint;
        while(q.Count>0){
            ct.ThrowIfCancellationRequested();
            try{
                var dir=new DirectoryInfo(q.Dequeue());
                if(!dir.Exists||(dir.Attributes&skip)!=0)continue;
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
    void Summon(){
        if(review||!w.IsEnabled)return;
        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        w.Activate();Desk.SetForegroundWindow(hwnd);
        if(mode!="Direct")Mode("Direct");
        input.Focus();input.SelectAll();
    }
    void Examples(){
        var cards=C<StackPanel>("Cards");cards.Children.Clear();
        L("QuickTitle").Text="Task agents";

        string[] labels={"Ask this window","Find a control","Windows","Local files","Web search · review"};
        string[] examples={"ask window which options are checked?","where is Focus mode","maximize Notepad","find file invoice","search for jazz"};
        string[] prefixes={"ask window ","where is ","maximize ","find file ","search for "};
        for(int i=0;i<labels.Length;i++){
            string example=examples[i];int start=prefixes[i].Length;
            Card(labels[i],example,()=>{input.Text=example;input.Focus();input.Select(start,example.Length-start);});
        }
    }
    void Card(string title,string hint,Action action){
        var stack=new StackPanel{Width=267};
        stack.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=15,TextTrimming=TextTrimming.CharacterEllipsis});
        stack.Children.Add(new TextBlock{Text=hint,Foreground=Paint("#496760"),FontWeight=FontWeights.Normal,FontSize=13,Margin=new Thickness(0,3,0,0),TextTrimming=TextTrimming.CharacterEllipsis});
        var b=new Button{Content=stack,ToolTip=hint,Background=Paint("#F0F5F3"),Margin=new Thickness(0,0,0,7),Padding=new Thickness(10,11,10,11)};
        b.Click+=(s,e)=>action();C<StackPanel>("Cards").Children.Add(b);
    }
    void PreviewDirect(){
        if(mode!="Direct")return;
        var c=Command.Parse(input.Text);
        B("Go").Content=(input.Text.Trim()==""?"Enter task":c.Label)+"    →";
        L("Destination").Text=(c.Kind=="Web"||c.Kind=="Browser")?"Review online  ·  "+c.Label:c.Kind=="Note"?"Saves a new text file in Documents":c.Kind=="Control"?"Reads controls in the active app":c.Kind=="Help"?"Local by default · web requests need review.":"On device  ·  "+c.Label;
    }
    async Task Direct(string text,int v,IntPtr origin=default(IntPtr)){
        var ct=cancel.Token;
        try{
            uint stamp=Executor.Stamp();
            if(origin!=IntPtr.Zero){Executor.Unchanged(spokenInputStamp);if(Desk.GetForegroundWindow()!=origin)throw new Exception("Focus changed during speech.");}
            var c=Command.Parse(text);
            if(c.Kind!="Follow")ClearContext();
            if(c.Kind=="Help"){Status("Try another command",c.Value);return;}
            busy=true;
            if(c.Kind=="ScreenAsk"){await AnswerWindow(ScreenTarget(origin),c.Value,v,ct);return;}
            if(NeedsReview(c)){
                if(!Approve(ReviewDirect(c),"Review request",c.Kind=="Note"?"Save new note":"Open once")||v!=rev){
                    if(v==rev)Report("Cancelled","Nothing sent.");return;
                }
                stamp=acceptedInput;
            }
            ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
            if(c.Kind=="Window"){
                var current=c.Value.EndsWith("|")?ActiveTaskWindow(origin):null;
                string result=await WindowAgent.Execute(c,current,ct,stamp);
                if(v==rev)Report("Windows",result);return;
            }
            if(c.Kind=="Guide"||c.Kind=="Follow"){await GuideSpeech(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Control"){await RunControl(c,ScreenTarget(origin),v,ct);return;}
            if(c.Kind=="Note"){
                string note=await Task.Run(()=>NoteAgent.Create(Command.Roots()[1],c.Value,ct,stamp));
                if(v!=rev||ct.IsCancellationRequested)return;
                if(Executor.Stamp()!=stamp){Report("Note saved","User input detected. Notepad will stay closed.");return;}
                Command.Launch(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+note+"\"");
                Report("Note saved","Documents → LocalPilot Notes · "+Path.GetFileName(note));return;
            }
            if(c.Kind=="Browser"){LaunchAgent.Browser(c);Report(c.Label,"Search sent to "+c.Label);return;}
            if(c.Kind=="Ask"){
                busy=true;Status("Thinking locally","The offline model has no live web access.");
                var a=await Task.Run(()=>Intelligence.Ask(c.Value,null,ct));
                if(v==rev&&!ct.IsCancellationRequested){Report("Offline answer",a);if(mic==null)ShowAnswer(a);else {L("QuickTitle").Text="Offline answer";C<StackPanel>("Cards").Children.Clear();C<StackPanel>("Cards").Children.Add(new TextBlock{Text=a,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});Card("Back to agents","Show examples",Examples);}}return;
            }
            if(c.Kind=="Files"){
                busy=true;Status("Finding files","Checking names in Desktop, Documents, Downloads and Pictures.");
                bool partial=false;
                var rows=await Task.Run(()=>Command.Files(c.Value,Command.Roots(),ct,out partial));if(v!=rev||ct.IsCancellationRequested)return;
                C<StackPanel>("Cards").Children.Clear();
                L("QuickTitle").Text="Files  /  "+rows.Count;
                Card("Back to commands","Show examples",Examples);
                foreach(var file in rows){
                    string path=file;
                    Card(Path.GetFileName(path),Path.GetDirectoryName(path),()=>{
                        try{if(!File.Exists(path))throw new IOException("File moved or unavailable.");
                            Command.Launch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\"");
                        }catch(Exception e){Status("Cannot reveal file",e.Message);}
                    });
                }
                if(origin!=IntPtr.Zero&&Executor.Stamp()==stamp)Summon();Report(rows.Count+" matches",partial?"Partial results. Refine the name to narrow the search.":rows.Count==0?"Try a shorter part of the file name.":"Choose a file on the right to reveal its location.");return;
            }
            if(c.Kind!="Folder"&&c.Kind!="App"&&c.Kind!="Web")throw new Exception("Unsupported command. Nothing launched.");
            if(c.Kind=="Folder"&&!Directory.Exists(c.Value))throw new IOException("Folder unavailable.");
            Command.Launch(c.Value);Report("Opening "+c.Label,c.Kind=="Web"?"Sent to your default browser. Check the browser for results.":"Launch requested from Windows.");
            input.SelectAll();
        }catch(Exception e){if(v==rev&&!ct.IsCancellationRequested)Report("Could not finish",e.Message);}
        finally{if(v==rev){busy=false;Footer();}}
    }
}
}

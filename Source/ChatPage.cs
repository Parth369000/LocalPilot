using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LocalPilot {
// Keys, clicks and focus changes by the user end the work. Only moving the mouse does not.
internal sealed class Hands {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    uint last;System.Drawing.Point at;
    internal Hands(){Mine();}
    internal void Mine(){last=Executor.Stamp();at=System.Windows.Forms.Cursor.Position;}
    static bool Down(params int[] keys){return keys.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0);}
    internal static bool Escape(){return Down(0x1B);}
    internal static bool Holding(){return Down(1,2,4,0x10,0x11,0x12,0x5B,0x5C);}
    internal bool Taken(){
        uint now=Executor.Stamp();if(now==last)return false;
        var p=System.Windows.Forms.Cursor.Position;
        if(p==at||Down(1,2,4))return true;
        last=now;at=p;return false;
    }
    internal void Check(){if(Taken())throw new Exception("You took control, so I stopped.");}
}
// One chat window. Reads only the search box, the chat names, the message box and the Send button.
// The worker is a separate process with a short life, so Stop ends it at once.
internal sealed class ChatPage {
    const string Box="Type a message";
    static readonly string[] Finders={"Search or start a new chat","Search input textbox","Search name or number","Ask Meta AI or Search","Search or start new chat","Search"};
    public sealed class Order {public long Window,Birth,Deadline;public int Pid;public string App,Stage,Who,Words;public bool Exact;}
    public sealed class Reply {public string Person,Note;public string[] Names;public bool Sure;}
    [StructLayout(LayoutKind.Sequential)] struct KeyIn {public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] struct MouseIn {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Explicit)] struct Either {[FieldOffset(0)]public MouseIn Mouse;[FieldOffset(0)]public KeyIn Key;}
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint Type;public Either Value;}
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] list,int size);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(UiaPoint p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint kind);

    readonly IUia uia=Uia.Start();readonly IUiaElement root;readonly Order o;readonly IntPtr h;readonly Hands hands=new Hands();
    ChatPage(Order order){o=order;h=new IntPtr(o.Window);Guard();root=uia.ElementFromHandle(h);}

    // The window, its process and the user's hands are checked again before every step.
    void Guard(){
        if(Desk.GetForegroundWindow()!=h)throw new Exception("Another window came to the front, so I stopped.");
        using(var p=Process.GetProcessById(o.Pid))if(p.ProcessName!=o.App||p.StartTime.ToUniversalTime().Ticks!=o.Birth)throw new Exception("The app restarted. Say it again.");
        if(DateTime.UtcNow.Ticks>o.Deadline)throw new Exception("This took too long, so I stopped.");
        hands.Check();
    }
    T Until<T>(Func<T> look,int ms) where T:class{
        var clock=Stopwatch.StartNew();
        while(true){
            Guard();T got=null;
            try{got=look();}catch(COMException){}
            if(got!=null||clock.ElapsedMilliseconds>ms)return got;
            Thread.Sleep(60);
        }
    }
    IUiaElement First(int type,string name,int flags){
        return root.FindFirst(4,uia.AndCondition(uia.PropertyCondition(Uia.TypeId,type),uia.PropertyConditionEx(Uia.NameId,name,flags)));
    }
    IUiaElement Compose(){return First(Uia.Edit,Box,3);}
    IUiaElement Finder(){foreach(string n in Finders){var e=First(Uia.Edit,n,1);if(e!=null)return e;}return null;}
    // The app itself names the message box after the open chat. This is what decides whether a message may be sent.
    static string PersonOf(IUiaElement box){
        if(box==null)return null;
        var m=Regex.Match(box.Name()??"","^"+Box+" to (.+)$",RegexOptions.IgnoreCase);
        return m.Success?m.Groups[1].Value.Trim():null;
    }
    string Person(){return PersonOf(Compose());}
    static string Plain(string s){return Regex.Replace((s??"").Replace('\u00a0',' '),"[\u200b-\u200f\u2060\ufeff\r\n]","").Trim();}
    static string Value(IUiaElement e){
        var v=e==null?null:e.Pattern(Uia.ValueId) as IUiaValue;
        if(v==null)throw new Exception("I cannot read the message box, so nothing was sent.");
        return Plain(v.Value());
    }
    static bool Same(string a,string b){return String.Equals(Plain(a),Plain(b),StringComparison.OrdinalIgnoreCase);}

    sealed class Row {internal string Title;internal IUiaElement Element,Cell;}
    void Cells(IUiaElement e,int depth,List<IUiaElement> found,ref int left){
        var walk=uia.ControlViewWalker();
        for(var k=walk.FirstChild(e);k!=null&&left-->0&&found.Count<2;k=walk.NextSibling(k)){
            if(k.ControlType()==Uia.DataItem)found.Add(k);
            if(depth<6&&found.Count<2)Cells(k,depth+1,found,ref left);
        }
    }
    // A row holds one cell for the whole line, and inside it a first cell with only the chat's name.
    List<Row> Rows(){
        var rows=new List<Row>();var seen=new HashSet<string>();var walk=uia.ControlViewWalker();
        var grids=new List<IUiaElement>();
        foreach(int type in new[]{Uia.DataGrid,Uia.List}){
            var all=root.FindAll(4,uia.PropertyCondition(Uia.TypeId,type));
            for(int i=0;i<all.Length();i++){
                // The page can be reported many times over. Each part is used once.
                var g=all.Get(i);if(seen.Add(Uia.Id(g))&&Regex.IsMatch(g.Name()??"",@"^(?:chat list|search results)",RegexOptions.IgnoreCase))grids.Add(g);
                if(seen.Count>40)break;
            }
        }
        foreach(var g in grids)for(var r=walk.FirstChild(g);r!=null&&rows.Count<60;r=walk.NextSibling(r)){
            if(!seen.Add(Uia.Id(r)))continue;
            var cells=new List<IUiaElement>();int left=30;Cells(r,0,cells,ref left);
            if(cells.Count==0){
                // Below this heading are old messages that contain the word, not chats with that name.
                if(Regex.IsMatch(Plain(r.Name()),"^messages$",RegexOptions.IgnoreCase))break;
                continue;
            }
            string title=Plain(cells[cells.Count-1].Name());
            if(cells.Count==2&&!Plain(cells[0].Name()).StartsWith(title,StringComparison.OrdinalIgnoreCase)&&!Plain(cells[0].Name()).Contains(title))title=Plain(cells[0].Name());
            if(title!="")rows.Add(new Row{Title=title,Element=r,Cell=cells[0]});
        }
        return rows;
    }
    // The list redraws while typing. It counts only once it has stayed the same.
    List<Row> Settled(){
        var clock=Stopwatch.StartNew();string before=null;int same=0;List<Row> rows=null;
        while(clock.ElapsedMilliseconds<5000){
            Guard();
            try{rows=Rows();}catch(COMException){rows=null;}
            string now=rows==null?null:String.Join("\n",rows.Select(x=>x.Title));
            same=now!=null&&now==before?same+1:0;before=now;
            if(same>=2&&clock.ElapsedMilliseconds>700)return rows;
            Thread.Sleep(140);
        }
        return rows??new List<Row>();
    }
    static Input Key(ushort vk,char c,bool up){return new Input{Type=1,Value=new Either{Key=new KeyIn{Key=vk,Scan=vk==0?c:(ushort)0,Flags=(up?2u:0u)|(vk==0?4u:0u)}}};}
    void Send(List<Input> list){
        if(SendInput((uint)list.Count,list.ToArray(),Marshal.SizeOf(typeof(Input)))!=list.Count)throw new Exception("Windows blocked the typing. Check the app.");
        Thread.Sleep(60);hands.Mine();
    }
    void Focus(Func<IUiaElement> which){
        var clock=Stopwatch.StartNew();
        while(Hands.Holding()&&clock.ElapsedMilliseconds<1500)Thread.Sleep(30);
        if(Hands.Holding())throw new Exception("A key or mouse button is held down, so I stopped.");
        Guard();which().SetFocus();
        if(Until(()=>{var e=which();return e!=null&&e.HasKeyboardFocus()!=0?e:null;},1500)==null)throw new Exception("I could not place the cursor there. Nothing was sent.");
    }
    // One batch, so nothing typed by the user can land between the characters.
    void Type(Func<IUiaElement> where,string words,bool replace){
        Focus(where);if(where().IsPassword()!=0)throw new Exception("Password field. Use the app yourself.");
        Guard();var list=new List<Input>();
        if(replace)foreach(var k in new[]{Key(0x11,'\0',false),Key(0x41,'\0',false),Key(0x41,'\0',true),Key(0x11,'\0',true)})list.Add(k);
        foreach(char c in words){list.Add(Key(0,c,false));list.Add(Key(0,c,true));}
        Send(list);
    }
    // Leaves the app's search box as empty as it was. Not important enough to end the task when it fails.
    void Clear(){
        try{
            if(Finder()==null||Value(Finder())=="")return;
            Focus(Finder);Guard();
            Send(new List<Input>{Key(0x11,'\0',false),Key(0x41,'\0',false),Key(0x41,'\0',true),Key(0x11,'\0',true),Key(8,'\0',false),Key(8,'\0',true)});
        }catch(COMException){}
    }
    void Open(string title){
        var row=Rows().FirstOrDefault(x=>x.Title==title);
        if(row==null)throw new Exception("“"+title+"” moved in the list. Say it again.");
        Guard();
        var pick=row.Cell.Pattern(Uia.SelectId) as IUiaSelect;
        if(pick!=null)try{pick.Select();}catch(COMException){}
        if(Until(()=>Same(Person(),title)?title:null,pick==null?0:1300)!=null)return;
        // Some lists answer only to a real click.
        row=Rows().FirstOrDefault(x=>x.Title==title);if(row==null)throw new Exception("“"+title+"” moved in the list. Say it again.");
        var b=row.Cell.Bounds();var p=new UiaPoint{X=(b.L+b.R)/2,Y=(b.T+b.B)/2};
        if(b.R-b.L<8||b.B-b.T<8||GetAncestor(WindowFromPoint(p),2)!=h)throw new Exception("“"+title+"” is covered by another window. Nothing was sent.");
        string id=Uia.Id(row.Element);bool inside=false;var e=uia.ElementFromPoint(p);
        for(int i=0;e!=null&&i<12&&!inside;i++){inside=Uia.Id(e)==id;e=uia.ControlViewWalker().Parent(e);}
        if(!inside)throw new Exception("I could not tell which chat is at that place. Nothing was sent.");
        Guard();if(Hands.Holding())throw new Exception("A key or mouse button is held down, so I stopped.");
        var old=System.Windows.Forms.Cursor.Position;System.Windows.Forms.Cursor.Position=new System.Drawing.Point(p.X,p.Y);
        Send(new List<Input>{new Input{Value=new Either{Mouse=new MouseIn{Flags=2}}},new Input{Value=new Either{Mouse=new MouseIn{Flags=4}}}});
        System.Windows.Forms.Cursor.Position=old;Thread.Sleep(40);hands.Mine();
        if(Until(()=>Same(Person(),title)?title:null,3500)==null)throw new Exception("The chat with "+title+" did not open. Nothing was sent.");
    }
    Reply Prepare(){
        if(Until(()=>Compose()??Finder(),18000)==null)
            throw new Exception("I cannot see the chats in this window. Make sure you are signed in and the app is in English.");
        string person=Person();bool sure=true;
        if(person==null||!Same(person,o.Who)&&ChatTask.Letters(person)!=ChatTask.Letters(o.Who)){
            var first=Settled();var c=ChatTask.Choose(first.Select(x=>x.Title),o.Who,false);
            if(c.Name==null&&!c.Twice){
                var offers=c.Close;
                var terms=new List<string>{o.Who};if(ChatTask.Indic(o.Who))terms.Add(ChatTask.Latin(o.Who));
                // Nothing with that spelling: look once for names that begin the same way. Those are only offered.
                string start=terms[terms.Count-1];if(offers.Count==0&&start.Length>=5)terms.Add(start.Substring(0,3));
                foreach(string term in terms){
                    if(Finder()==null)throw new Exception("I cannot find the search box, and "+o.Who+" is not in the visible chats.");
                    Type(Finder,term,true);
                    if(Until(()=>Same(Value(Finder()),term)?term:null,2000)==null)throw new Exception("The search box did not take the name. Nothing was sent.");
                    c=ChatTask.Choose(Settled().Select(x=>x.Title),o.Who,true);
                    if(offers.Count>0&&c.Name==null&&!c.Twice&&c.Close.Count==0)break;
                    if(c.Name!=null||c.Twice||c.Close.Count>0)break;
                }
                if(c.Name==null&&c.Close.Count==0)c.Close=offers;
            }
            if(c.Twice||c.Name==null)Clear();
            if(c.Twice)throw new Exception("Two chats are called "+o.Who+". Open the right one, then say it again.");
            if(c.Name==null)return new Reply{Names=c.Close.ToArray()};
            if(o.Exact&&!c.Sure)throw new Exception("“"+o.Who+"” is no longer in the list.");
            Open(c.Name);person=c.Name;sure=c.Sure;Clear();
        }
        if(String.IsNullOrEmpty(o.Words))return new Reply{Person=person,Sure=sure};
        string draft=Value(Compose());
        if(draft!=""&&!Same(draft,o.Words))throw new Exception("There are already unsent words in the chat with "+person+". I left them alone.");
        if(draft=="")Type(Compose,o.Words,false);
        if(Until(()=>Value(Compose())==Plain(o.Words)?"ok":null,2500)==null)throw new Exception("The words in the message box do not match, so I did not send them. Check the chat with "+person+".");
        if(!Same(Person(),person))throw new Exception("The open chat changed. Nothing was sent.");
        return new Reply{Person=person,Sure=sure};
    }
    IUiaElement SendButton(IUiaElement box){
        var at=box.Bounds();
        var all=root.FindAll(4,uia.AndCondition(uia.PropertyCondition(Uia.TypeId,Uia.Button),uia.PropertyConditionEx(Uia.NameId,"Send",1)));
        for(int i=0;i<Math.Min(all.Length(),200);i++){
            var e=all.Get(i);if(e.IsEnabled()==0||e.IsOffscreen()!=0)continue;
            var b=e.Bounds();if(b.B>=at.T-60&&b.T<=at.B+60&&b.L>=at.L)return e; // beside the message box, not some other Send
        }
        return null;
    }
    // Called once, after the notice. The person and the words are read from the app again first.
    Reply Finish(){
        var box=Compose();
        if(!Same(PersonOf(box),o.Who))throw new Exception("The open chat is not "+o.Who+" any more. Nothing was sent.");
        if(Value(box)!=Plain(o.Words))throw new Exception("The words in the message box changed. Nothing was sent.");
        var button=Until(()=>SendButton(Compose()),1500);
        Guard();
        if(!Same(Person(),o.Who)||Value(Compose())!=Plain(o.Words))throw new Exception("The chat changed. Nothing was sent.");
        var press=button==null?null:button.Pattern(Uia.InvokeId) as IUiaInvoke;
        if(press!=null)press.Invoke();else{Focus(Compose);Send(new List<Input>{Key(0x0D,'\0',false),Key(0x0D,'\0',true)});}
        // The app empties the box when it takes the message. Without that nothing is claimed, and nothing is sent twice.
        if(Until(()=>Same(Person(),o.Who)&&Value(Compose())==""?"gone":null,4000)==null)throw new Exception("I pressed Send, but the message box did not empty. Check the chat before you try again.");
        return new Reply{Person=o.Who,Sure=true};
    }
    internal static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!Executor.FromStudio())return 1;
            Desk.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string line=Console.ReadLine();if(line==null||line.Length>32000)return 1;
            var js=new JavaScriptSerializer();var o=js.Deserialize<Order>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
            if(o.Deadline>DateTime.UtcNow.AddSeconds(61).Ticks||String.IsNullOrWhiteSpace(o.Who)||o.Who.Length>120||o.Words!=null&&(o.Words.Length>500||o.Words.Any(Char.IsControl)))throw new Exception("Invalid request.");
            var page=new ChatPage(o);
            Reply r=o.Stage=="prepare"?page.Prepare():o.Stage=="send"&&!String.IsNullOrWhiteSpace(o.Words)?page.Finish():null;
            if(r==null)throw new Exception("Invalid request.");
            Console.WriteLine("OK "+js.Serialize(r));return 0;
        }catch(Exception e){Console.WriteLine("ERR "+(e is COMException?"The app stopped answering. Check it before you try again.":e.Message));return 0;}
    }
    internal static Reply Run(Target t,string stage,string who,string words,bool exact,CancellationToken ct){
        var js=new JavaScriptSerializer();int seconds=stage=="send"?14:55;
        var o=new Order{Window=t.H.ToInt64(),Pid=t.Pid,Birth=t.Birth,App=t.Name,Stage=stage,Who=who,Words=words,Exact=exact,Deadline=DateTime.UtcNow.AddSeconds(seconds).Ticks};
        string raw=Intelligence.Exchange(Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--chat-worker"),js.Serialize(o),(seconds+3)*1000,ct);
        ct.ThrowIfCancellationRequested();
        if(!raw.StartsWith("OK ",StringComparison.Ordinal))throw new Exception(raw.StartsWith("ERR ",StringComparison.Ordinal)?raw.Substring(4):"No answer from the app. Check it before you try again.");
        return js.Deserialize<Reply>(raw.Substring(3));
    }
}
}

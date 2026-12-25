using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;

namespace LocalPilot {
// A short list of app shortcuts, and one pointer action at a reviewed place. Every request is reviewed,
// then sent once by a disposable worker that rechecks the window, focus, input and the thing under the pointer.
internal static class ActionAgent {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal sealed class Keys {public string Name,Label;public ushort Key;public string Words;}
    internal static readonly Keys[] Shortcuts={
        new Keys{Name="copy",Label="Copy",Key=0x43,Words=@"copy (?:this|that|it|(?:the )?(?:selected|highlighted) (?:text|words|items?)|(?:the )?selection)|copy|(?:इसे |यह )?कॉपी (?:करो|करें|कर दो)|(?:આ |આને )?કોપી (?:કરો|કરી દો)"},
        new Keys{Name="cut",Label="Cut",Key=0x58,Words=@"cut (?:this|that|it|(?:the )?(?:selected|highlighted) (?:text|words)|(?:the )?selection)"},
        new Keys{Name="paste",Label="Paste",Key=0x56,Words=@"paste(?: (?:it|that|this))?(?: here)?|(?:यहाँ |यहां )?पेस्ट (?:करो|करें|कर दो)|(?:અહીં )?પેસ્ટ (?:કરો|કરી દો)"},
        new Keys{Name="undo",Label="Undo",Key=0x5A,Words=@"undo(?: (?:it|that|this|the last (?:change|step|action)))?|(?:इसे )?(?:अनडू|पूर्ववत) (?:करो|करें|कर दो)|(?:આ |આને )?(?:અનડુ|અનડૂ) (?:કરો|કરી દો)"},
        new Keys{Name="redo",Label="Redo",Key=0x59,Words=@"redo(?: (?:it|that|this|the last (?:change|step|action)))?"},
        new Keys{Name="select all",Label="Select all",Key=0x41,Words=@"select (?:all|everything|all (?:the )?(?:text|items))|(?:सब|सभी) चुनो|બધું પસંદ કરો"},
        new Keys{Name="save",Label="Save",Key=0x53,Words=@"save(?: (?:it|this|that|(?:this|the|my) (?:file|document|work|page|changes)))?|(?:इसे |फाइल |फ़ाइल )?(?:सेव|सहेज) (?:करो|करें|कर दो|दो)|(?:આ |ફાઇલ |ફાઈલ )?સેવ (?:કરો|કરી દો)"},
        new Keys{Name="find",Label="Find in page",Key=0x46,Words=@"(?:open|show) (?:the )?find (?:box|bar)|find in (?:this )?page"}
    };
    internal static Command Parse(string text){
        string s=Regex.Replace(text.Trim().TrimEnd('.','!','?','।'),@"\s+"," ");
        s=Regex.Replace(s,@",? please$","",Opt);
        var m=Regex.Match(s,@"^(?:press|hit|use) (?:ctrl|control) ?(?:\+|plus|and|-)? ?([a-z])$",Opt);
        foreach(var k in Shortcuts)
            if(m.Success?Char.ToUpperInvariant(m.Groups[1].Value[0])==(char)k.Key:Regex.IsMatch(s,"^(?:"+k.Words+")$",Opt))
                return new Command("Keys",k.Name,k.Label);
        if(m.Success||Regex.IsMatch(s,@"^(?:press|hit|use) (?:(?:ctrl|control|alt|shift|windows|win|escape|esc|enter|return|delete|tab|f[0-9]{1,2})\b)(?: ?[+-]? ?\w+)*$",Opt)&&
            !Regex.IsMatch(s,@" button$",Opt)&&Regex.IsMatch(s,@"\+|\b(?:ctrl|control|alt|shift|windows|win|esc|enter|f[0-9]{1,2})\b",Opt))
            return new Command("Help","Supported shortcuts: copy, cut, paste, undo, redo, select all, save and find.","Check shortcut",false);
        m=Regex.Match(s,@"^(?:close|quit|exit) (?:the )?(.+?)$",Opt);
        if(m.Success&&!Regex.IsMatch(m.Groups[1].Value,@"\b(?:and|then|all|every|everything|tabs?|not)\b",Opt)){
            string name=m.Groups[1].Value.ToLowerInvariant();
            name=Regex.IsMatch(name,@"^(?:(?:this|current|active|my) )?(?:window|app|program)$|^(?:this|it)$",Opt)?"":Regex.Replace(name,@" (?:window|app)$","",Opt);
            return new Command("Close",name,"Close window");
        }
        if(Regex.IsMatch(s,@"^(?:(?:यह |इस )?(?:विंडो|खिड़की)(?: को)? बंद (?:करो|करें|कर दो)|(?:આ )?(?:વિન્ડો|વિંડો) બંધ (?:કરો|કરી દો))$",Opt))return new Command("Close","","Close window");
        m=Regex.Match(s,@"^(double|right)[ -]?click (?:on )?(?:the )?(.+)$",Opt);
        if(m.Success&&Single(m.Groups[2].Value))return Point(m.Groups[1].Value.ToLowerInvariant(),m.Groups[2].Value);
        m=Regex.Match(s,@"^(?:drag|drag and drop) (?:the )?(.+?) (?:to|onto|into|on to|over to) (?:the )?(.+)$",Opt);
        if(m.Success&&Single(m.Groups[1].Value)&&Single(m.Groups[2].Value))return Point("drag",m.Groups[1].Value,m.Groups[2].Value);
        return null;
    }
    static bool Single(string name){return name.Length<=80&&!Regex.IsMatch(name,@"[|]|\b(?:and|then|not|never)\b",Opt);}
    internal static Command Point(string action,string from,string to=""){
        return new Command("Point",action+"|"+from.Replace("|"," ")+"|"+to.Replace("|"," "),
            action=="left"?"Click once":action=="double"?"Double-click":action=="right"?"Right-click":"Drag");
    }
    // Words on or near the reviewed place. Same rules as named buttons, plus icons with no label.
    internal static string Refuse(Target t,string words){
        string why=Desk.Block(t,new Item{Name=words??"",Kind="Button",State=""},"click");
        if(why!="")return why;
        return Regex.IsMatch(words??"",@"(?i)\b(?:trash|bin|recycle|rubbish|garbage|captcha|robot)\b")?"Review this sensitive control manually.":"";
    }

    public sealed class Order {
        public long Window,Birth,Deadline;public int Pid;public uint Stamp;
        public string Title,App,Action;public int X,Y,ToX,ToY;
    }
    [StructLayout(LayoutKind.Sequential)] struct Pt {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct MouseIn {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] struct KeyIn {public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Explicit)] struct Either {[FieldOffset(0)]public MouseIn Mouse;[FieldOffset(0)]public KeyIn Key;}
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint Type;public Either Value;}
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] list,int size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint kind);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    static void Send(params Input[] list){
        if(SendInput((uint)list.Length,list,Marshal.SizeOf(typeof(Input)))!=list.Length)throw new Exception("Windows blocked the input. Check the app.");
    }
    static Input Key(ushort key,bool up){return new Input{Type=1,Value=new Either{Key=new KeyIn{Key=key,Flags=up?2u:0u}}};}
    static Input Mouse(uint flags){return new Input{Type=0,Value=new Either{Mouse=new MouseIn{Flags=flags}}};}
    static void Guard(Target t,Order o){
        Desk.Check(t);
        if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus. Nothing sent.");
        Executor.Unchanged(o.Stamp);
        if(DateTime.UtcNow.Ticks>=o.Deadline)throw new Exception("Permission expired. Nothing sent.");
        foreach(int k in new[]{1,2,4,0x10,0x11,0x12,0x5B,0x5C})
            if((GetAsyncKeyState(k)&0x8000)!=0)throw new Exception("A key or mouse button is held down. Nothing sent.");
    }
    static void CheckPoint(Target t,int x,int y){
        if(GetAncestor(WindowFromPoint(new Pt{X=x,Y=y}),2)!=t.H)throw new Exception("Another window covers that place. Nothing sent.");
        var e=AutomationElement.FromPoint(new System.Windows.Point(x,y));
        for(int depth=0;e!=null&&depth<4;depth++){
            var a=e.Current;
            if(a.ProcessId!=t.Pid)throw new Exception("That place belongs to another app. Nothing sent.");
            if(a.IsPassword)throw new Exception("Password field. Use the app manually.");
            if(a.ControlType==ControlType.Window||a.NativeWindowHandle==t.H.ToInt32())break;
            string why=Refuse(t,a.Name??"");
            if(why!="")throw new Exception((a.Name??"")+" · "+why);
            e=TreeWalker.ControlViewWalker.GetParent(e);
        }
    }
    static string Execute(Order o){
        if(o==null||o.Deadline>DateTime.UtcNow.AddSeconds(6).Ticks)throw new Exception("Invalid request.");
        var t=new Target{H=new IntPtr(o.Window),Pid=o.Pid,Birth=o.Birth,Title=o.Title,Name=o.App};
        ScrollAgent.Restrict(t);Guard(t,o);
        var shortcut=Shortcuts.FirstOrDefault(k=>"keys "+k.Name==o.Action);
        if(shortcut!=null){
            var focus=AutomationElement.FocusedElement;
            if(focus==null||focus.Current.ProcessId!=t.Pid||focus.Current.IsPassword)throw new Exception("The focus is not in a usable part of this window. Nothing sent.");
            uint clip=GetClipboardSequenceNumber();
            Guard(t,o);
            try{Send(Key(0x11,false),Key(shortcut.Key,false),Key(shortcut.Key,true),Key(0x11,true));}
            catch{Send(Key(0x11,true));throw;}
            Thread.Sleep(260);
            if(shortcut.Name=="copy"||shortcut.Name=="cut")
                return GetClipboardSequenceNumber()!=clip?"Verified: the clipboard changed.":"Sent once, but the clipboard did not change. Select something first.";
            return shortcut.Label+" sent once. Check the app for the result.";
        }
        if(!new[]{"left","right","double","drag"}.Contains(o.Action))throw new Exception("Unsupported action.");
        CheckPoint(t,o.X,o.Y);
        if(o.Action=="drag")CheckPoint(t,o.ToX,o.ToY);
        Guard(t,o);
        if(!SetCursorPos(o.X,o.Y))throw new Exception("Windows blocked the pointer. Nothing sent.");
        Pt at;if(!GetCursorPos(out at)||Math.Abs(at.X-o.X)>2||Math.Abs(at.Y-o.Y)>2)throw new Exception("The pointer moved. Nothing sent.");
        if(o.Action=="right"){Send(Mouse(8),Mouse(16));return "Right-clicked once. Check the menu in the app.";}
        if(o.Action!="drag"){
            Send(Mouse(2),Mouse(4));
            if(o.Action=="double"){Thread.Sleep(60);Send(Mouse(2),Mouse(4));}
            return (o.Action=="double"?"Double-clicked":"Clicked")+" once. Check the app for the result.";
        }
        bool finished=false;
        Send(Mouse(2));
        try{
            const int parts=16;
            for(int i=1;i<=parts;i++){
                Thread.Sleep(22);
                int px=o.X+(o.ToX-o.X)*(i-1)/parts,py=o.Y+(o.ToY-o.Y)*(i-1)/parts;
                if(!GetCursorPos(out at)||Math.Abs(at.X-px)>4||Math.Abs(at.Y-py)>4)throw new Exception("You took control during the drag. Check the app.");
                if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Window lost focus during the drag. Check the app.");
                SetCursorPos(o.X+(o.ToX-o.X)*i/parts,o.Y+(o.ToY-o.Y)*i/parts);
                Send(Mouse(1)); // a zero-distance move so the app sees drag motion
            }
            Thread.Sleep(80);finished=true;
        }finally{
            // Escape cancels an unfinished drop where the app supports it. The button is always released.
            if(!finished)try{Send(Key(0x1B,false),Key(0x1B,true));}catch{}
            Send(Mouse(4));
        }
        return "Dragged once. Check the app for the result.";
    }
    internal static int Worker(){
        try{
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected||!Executor.FromStudio())return 1;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            string line=Console.ReadLine();
            if(line==null||line.Length>32000)return 1;
            var order=new JavaScriptSerializer().Deserialize<Order>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
            Console.WriteLine("OK "+Execute(order));return 0;
        }catch(Exception e){Console.WriteLine("ERR "+e.Message);return 0;}
    }
    internal static string Dispatch(Target t,string action,System.Drawing.Point from,System.Drawing.Point to,uint stamp,CancellationToken ct){
        ct.ThrowIfCancellationRequested();Executor.Unchanged(stamp);
        var o=new Order{Window=t.H.ToInt64(),Pid=t.Pid,Birth=t.Birth,Title=t.Title,App=t.Name,Action=action,Stamp=stamp,
            X=from.X,Y=from.Y,ToX=to.X,ToY=to.Y,Deadline=DateTime.UtcNow.AddSeconds(5).Ticks};
        // The worker always releases a held button itself. Its deadline is short, so Stop does not kill it mid-drag.
        string output=Intelligence.Exchange(Intelligence.Setup(Assembly.GetExecutingAssembly().Location,"--action-worker"),
            new JavaScriptSerializer().Serialize(o),7000,action=="drag"?CancellationToken.None:ct);
        if(output.StartsWith("OK "))return output.Substring(3);
        throw new Exception(output.StartsWith("ERR ")?output.Substring(4):"No readback. Check the window before retrying.");
    }
    // The same system command as the X button, so the app can ask about unsaved work.
    // A bare WM_CLOSE can look like a forced close to some apps. Never ends a process.
    internal static async Task<string> Close(Target t,uint stamp,CancellationToken ct){
        ct.ThrowIfCancellationRequested();ScrollAgent.Restrict(t);Executor.Unchanged(stamp);
        if(!PostMessage(t.H,0x112,new IntPtr(0xF060),IntPtr.Zero))throw new Exception("Windows blocked the request.");
        for(int i=0;i<25;i++){
            await Task.Delay(100,ct);
            if(!IsWindow(t.H))return "Verified: "+t.Name+" window closed.";
        }
        return "Close requested. The app is still open and may be asking about unsaved work.";
    }
    // The approved spot must still look the same just before input.
    internal static bool SameSpot(byte[] before,byte[] after,double x,double y){
        using(var a=new Bitmap(new MemoryStream(before)))using(var b=new Bitmap(new MemoryStream(after))){
            if(a.Size!=b.Size)return false;
            long total=0;int count=0;
            int cx=(int)(x*a.Width),cy=(int)(y*a.Height);
            for(int i=-24;i<=24;i+=2)for(int j=-24;j<=24;j+=2){
                int px=cx+i,py=cy+j;if(px<0||py<0||px>=a.Width||py>=a.Height)continue;
                Color p=a.GetPixel(px,py),q=b.GetPixel(px,py);
                total+=Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B);count+=3;
            }
            return count>0&&total/(double)count<14;
        }
    }
    internal static byte[] Preview(byte[] image,double x,double y,int half=110){
        using(var a=new Bitmap(new MemoryStream(image)))using(var c=new Bitmap(half*4,half*2))using(var s=new MemoryStream()){
            int cx=(int)(x*a.Width),cy=(int)(y*a.Height);
            using(var g=Graphics.FromImage(c)){
                g.Clear(Color.Gainsboro);
                g.DrawImage(a,new Rectangle(0,0,c.Width,c.Height),new Rectangle(cx-half*2,cy-half,c.Width,c.Height),GraphicsUnit.Pixel);
                using(var pen=new Pen(Color.FromArgb(240,90,20),3)){g.DrawEllipse(pen,half*2-15,half-15,30,30);g.DrawLine(pen,half*2-4,half,half*2+4,half);g.DrawLine(pen,half*2,half-4,half*2,half+4);}
            }
            c.Save(s,ImageFormat.Png);return s.ToArray();
        }
    }
}
internal static class FileOpener {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    // Documents and media only. Nothing that can run code when opened.
    static readonly string[] kinds=".txt .md .csv .log .pdf .docx .xlsx .pptx .odt .ods .odp .rtf .jpg .jpeg .png .gif .bmp .webp .tif .tiff .heic .mp3 .wav .m4a .flac .ogg .mp4 .mkv .mov .avi .wmv".Split(' ');
    internal static Command Parse(string s){
        s=s.Trim().TrimEnd('.','!','?');
        var m=Regex.Match(s,@"^(?:find|search for|look for|locate) (?:a |the |my )?(?:files? )?(?:called |named )?(.+?)(?: files?)? (?:and|then|and then) open (?:it|that|the file)$",Opt);
        if(!m.Success)m=Regex.Match(s,@"^open (?:a |the |my )?file (?:called |named )?(?!explorer$)(.+)$",Opt);
        if(!m.Success)m=Regex.Match(s,@"^open (?:the |my )?(.+) file$",Opt);
        if(!m.Success||m.Groups[1].Value.Length>120||Regex.IsMatch(m.Groups[1].Value.Trim(),"^(?:a|an|the|this|that|my|new|it)$",Opt)||Regex.IsMatch(m.Groups[1].Value,@"[\\/:|<>""*?]"))return null;
        return new Command("Files",m.Groups[1].Value.Trim(),"Open file");
    }
    internal static string Refuse(string path){
        if(!kinds.Contains(Path.GetExtension(path).ToLowerInvariant()))return "Only documents, pictures, audio and video can be opened by voice or text. Choose the card to show its folder.";
        if(path.StartsWith(@"\\",StringComparison.Ordinal)||path.Contains("\"")||!File.Exists(path))return "File moved or unavailable.";
        if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0)return "This file needs to be opened manually.";
        return "";
    }
}
internal sealed partial class Shell {
    async Task PressKeys(Command c,Target t,int v,CancellationToken ct){
        if(!registered||labTarget!=null||!Same(t,target))throw new Exception("Choose one window and make sure global Stop is available.");
        ScrollAgent.Restrict(t);
        string effect=c.Value=="paste"?"This inserts whatever is on the clipboard now.":c.Value=="save"?"This can overwrite the saved file, or open a Save window.":
            c.Value=="cut"?"This removes the selected content. Undo may bring it back.":"It applies to whatever is selected or focused in that window.";
        if(!Approve(t.Name+"  /  "+t.Title+"\n\nSend “"+c.Label+"” once?\n\n"+effect,"Review shortcut","Send once")||v!=rev){
            if(v==rev)Report("Cancelled","Nothing sent.");return;
        }
        uint stamp=await ReturnToTarget(t,ct);
        string result=await Task.Run(()=>ActionAgent.Dispatch(t,"keys "+c.Value,Point.Empty,Point.Empty,stamp,ct),ct);
        if(v==rev)Report(c.Label,result);
    }
    async Task CloseWindow(Command c,IntPtr origin,int v,CancellationToken ct){
        if(!registered||labTarget!=null)throw new Exception("Global Stop is unavailable.");
        var t=c.Value==""?ScreenTarget(origin):WindowAgent.Resolve(Desk.Windows(true),c.Value,null);
        ScrollAgent.Restrict(t);
        if(!Approve("Close this window?\n\n"+t.Name+"  /  "+t.Title+"\n\nThe app may ask about unsaved work. LocalPilot will not answer that for you.","Review close","Close window")||v!=rev){
            if(v==rev)Report("Cancelled","Nothing closed.");return;
        }
        string result=await ActionAgent.Close(t,acceptedInput,ct);
        if(v==rev)Report("Windows",result);
    }
    sealed class Spot {public string Name;public Item Control;public Point At;public double X,Y;}
    async Task<Spot> FindSpot(string name,Target t,Observation seen,CancellationToken ct){
        string why=ActionAgent.Refuse(t,name);if(why!="")throw new Exception(name+" · "+why);
        var hits=seen.Controls.Where(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(hits.Count>1)throw new Exception("Several controls match “"+name+"”. Say a more specific name.");
        var s=new Spot{Name=name};
        if(hits.Count==1){
            s.Control=hits[0];var a=hits[0].Area;s.At=new Point(a.Left+a.Width/2,a.Top+a.Height/2);
        }else{
            if(seen.Image==null)throw new Exception("No control named “"+name+"”. Click Screen off to allow a look at this window, then ask again.");
            Report("Looking for "+ShortWords(name,50),"The local model checks one picture of "+t.Name+".");
            var b=await Task.Run(()=>Thinker.Locate(seen.Image,name,ct),ct);
            if(b==null)throw new Exception("I cannot see “"+name+"” in this window.");
            s.At=new Point(seen.Frame.Left+(int)((b[0]+b[2])/2000*seen.Frame.Width),seen.Frame.Top+(int)((b[1]+b[3])/2000*seen.Frame.Height));
            var box=Rectangle.FromLTRB(seen.Frame.Left+(int)(b[0]/1000*seen.Frame.Width),seen.Frame.Top+(int)(b[1]/1000*seen.Frame.Height),
                seen.Frame.Left+(int)(b[2]/1000*seen.Frame.Width),seen.Frame.Top+(int)(b[3]/1000*seen.Frame.Height));
            foreach(var row in seen.Controls.Concat(seen.Text).Where(x=>x.Area.IntersectsWith(box))){
                why=ActionAgent.Refuse(t,row.Name);if(why!="")throw new Exception(row.Name+" · "+why);
            }
        }
        s.X=(s.At.X-seen.Frame.Left)/(double)seen.Frame.Width;s.Y=(s.At.Y-seen.Frame.Top)/(double)seen.Frame.Height;
        return s;
    }
    async Task PointAt(Command c,Target t,int v,CancellationToken ct){
        if(!registered||labTarget!=null||!Same(t,target))throw new Exception("Choose one window and make sure global Stop is available.");
        ScrollAgent.Restrict(t);
        var parts=c.Value.Split('|');bool visual=visualTarget!=null&&Thinker.Sees;
        var seen=await Observe(t,v,ct,false,visual);
        var spots=new List<Spot>{await FindSpot(parts[1],t,seen,ct)};
        if(parts[0]=="drag")spots.Add(await FindSpot(parts[2],t,seen,ct));
        if(v!=rev)return;
        System.Windows.FrameworkElement preview=null;
        if(seen.Image!=null){
            var stack=new System.Windows.Controls.StackPanel();
            foreach(var s in spots){
                var picture=new System.Windows.Media.Imaging.BitmapImage();
                picture.BeginInit();picture.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                picture.StreamSource=new MemoryStream(ActionAgent.Preview(seen.Image,s.X,s.Y,spots.Count==1?110:62));picture.EndInit();
                stack.Children.Add(new System.Windows.Controls.Image{Source=picture,Margin=new System.Windows.Thickness(0,10,0,0),Stretch=System.Windows.Media.Stretch.Uniform,MaxHeight=spots.Count==1?220:124});
            }
            preview=stack;
        }
        if(ring!=null)ring.Close();
        ring=new Ring(new Rectangle(spots[0].At.X-16,spots[0].At.Y-16,32,32));ring.Show();
        StepAside(spots.Select(s=>s.At),420);
        bool guessed=spots.Any(s=>s.Control==null);
        if(!Approve(t.Name+"  /  "+t.Title+"\n\n"+c.Label+" "+String.Join(" → ",spots.Select(s=>"“"+s.Name+"”"))+"?"+
            (guessed?"\n\nThe local model chose this place from a picture and can be wrong. Approve only if the orange mark is on the right thing.":""),
            "Review pointer action",c.Label,null,preview)||v!=rev){
            if(v==rev)Report("Cancelled","Nothing sent.");return;
        }
        uint stamp=await ReturnToTarget(t,ct);
        StepAside(spots.Select(s=>s.At));
        var now=await Observe(t,v,ct,false,seen.Image!=null);
        Executor.Unchanged(stamp);
        if(now.Frame!=seen.Frame)throw new Exception("The window moved. Nothing sent.");
        foreach(var s in spots){
            if(s.Control!=null)Desk.Fresh(now.Controls,s.Control);
            else if(!ActionAgent.SameSpot(seen.Image,now.Image,s.X,s.Y))throw new Exception("That part of the window changed after review. Nothing sent.");
        }
        string result=await Task.Run(()=>ActionAgent.Dispatch(t,parts[0],spots[0].At,spots.Last().At,stamp,ct),ct);
        if(v==rev)Report(c.Label,result);
    }
    void OpenFound(string path){
        try{
            string why=FileOpener.Refuse(path);if(why!="")throw new Exception(why);
            int v=rev;
            if(!Approve("Open this file in its default app?\n\n"+Path.GetFileName(path)+"\n"+Path.GetDirectoryName(path),"Review file","Open once")||v!=rev){
                if(v==rev)Report("Cancelled","Nothing opened.");return;
            }
            Executor.Unchanged(acceptedInput);
            why=FileOpener.Refuse(path);if(why!="")throw new Exception(why);
            openLocalFile(path,"");Report("Opening file",Path.GetFileName(path));
        }catch(Exception e){Report("Cannot open file",e.Message);}
    }
}
}

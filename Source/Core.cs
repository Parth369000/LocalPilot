using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Web.Script.Serialization;

namespace LocalPilot {
internal sealed class Target {
    public IntPtr H;
    public int Pid; public long Birth;
    public string Name, Title;
    public override string ToString() {return Name+"   /   "+Title;}
}
internal sealed class Item {
    public string Name,Kind,Key;
    public Rectangle Area;
    public AutomationElement Element;
    public string State;
    public string Caption {get{return Name;}}
    public string Detail {get{return Kind+(String.IsNullOrEmpty(State)?"":"   "+State);}}
    public override string ToString(){return Name+"   ·   "+Kind+(State==""?"":"   ·   "+State);}
}
internal sealed class Request {
    public string Verb,Label;
    public static Request Parse(string input) {
        string s=input.Trim().TrimEnd('.', '?', '!').Trim();
        if(s.Length<1||s.Length>240)throw new Exception("Use a request of 1 to 240 characters.");
        Match m=Regex.Match(s,@"^(?:please\s+)?(show me where|show me|where is|show|find|highlight|click|press|turn on|turn off|enable|disable|check|uncheck|select|choose|switch to|switch on|switch off|tick|untick|activate|deactivate)\s+(?:the\s+)?(.+)$",RegexOptions.IgnoreCase);
        string verb=m.Success?m.Groups[1].Value.ToLowerInvariant():"show";
        string name=m.Success?m.Groups[2].Value:s;
        if(verb=="enable"||verb=="check")verb="turn on";
        if(verb=="disable"||verb=="uncheck")verb="turn off";
        if(verb=="choose"||verb=="switch to")verb="select";
        if(verb=="switch on"||verb=="tick"||verb=="activate")verb="turn on";
        if(verb=="switch off"||verb=="untick"||verb=="deactivate")verb="turn off";
        if(verb=="press")verb="click";
        if(!new[]{"click","turn on","turn off","select"}.Contains(verb))verb="show";
        return new Request{Verb=verb,Label=name.Trim()};
    }
}
internal static class Desk {
    internal delegate bool Each(IntPtr h,IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f,IntPtr a);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int len);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int p);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int data,int size);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h,int id,int mod,int vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out Bounds b);
    [StructLayout(LayoutKind.Sequential)] internal struct Bounds{public int L,T,R,B;}
    internal static string Title(IntPtr h){StringBuilder s=new StringBuilder(512);GetWindowText(h,s,s.Capacity);return s.ToString();}
    internal static Target Current(IntPtr h){
        int pid;
        if(h==IntPtr.Zero||GetForegroundWindow()!=h||GetWindowThreadProcessId(h,out pid)==0||
           pid==0||pid==Process.GetCurrentProcess().Id)return null;
        string title=Title(h);
        if(String.IsNullOrWhiteSpace(title)||title=="Program Manager"||title.Length>=511)return null;
        using(var process=Process.GetProcessById(pid)){
            var t=new Target{H=h,Pid=pid,Title=title,Name=process.ProcessName,Birth=process.StartTime.ToUniversalTime().Ticks};
            Check(t);return t;
        }
    }
    public static List<Target> Windows(bool includeMinimized=false){
        int me=Process.GetCurrentProcess().Id;
        var result=new List<Target>();
        EnumWindows(delegate(IntPtr h,IntPtr arg){
            try{
                if(!IsWindowVisible(h)||(!includeMinimized&&IsIconic(h)))return true;
                int p,cloaked; GetWindowThreadProcessId(h,out p);
                if(p==me || p==0 || (DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0))return true;
                string title=Title(h);
                if(title.Trim()==""||title=="Program Manager")return true;
                using(Process pr=Process.GetProcessById(p))result.Add(new Target{H=h,Name=pr.ProcessName,Title=title,Pid=p,Birth=pr.StartTime.ToUniversalTime().Ticks});
            }catch{}
            return true;
        },IntPtr.Zero);
        return result;
    }
    public static void Check(Target t){
        int id;
        GetWindowThreadProcessId(t.H,out id);
        if(t.Birth!=0)using(var process=Process.GetProcessById(t.Pid))if(process.StartTime.ToUniversalTime().Ticks!=t.Birth)throw new Exception("Application restarted. Choose the window again.");
        if(id!=t.Pid||!IsWindowVisible(t.H)||IsIconic(t.H)||!IsWindowEnabled(t.H)||Title(t.H)!=t.Title)
            throw new Exception("Window changed, minimized or blocked. Refresh and choose it again.");
    }
    static Item Read(AutomationElement e,Rectangle box){
        var a=e.Current;
        if(a.IsPassword||a.IsOffscreen||!a.IsEnabled)return null;
        string name=a.Name.Trim();
        if(Regex.IsMatch(name,@"[\p{Cc}\p{Cf}]")||name.Length==0||name.Length>120||name.Contains("\n"))return null;
        var r=a.BoundingRectangle;
        if(r.IsEmpty||r.Width<3||r.Height<3)return null;
        Rectangle area=new Rectangle((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height);
        if(!box.Contains(area))return null;
        string kind=a.ControlType.ProgrammaticName.Replace("ControlType.","");
        string state="";
        object v;
        if(kind=="CheckBox"&&e.TryGetCurrentPattern(TogglePattern.Pattern,out v))state=((TogglePattern)v).Current.ToggleState.ToString();
        if((kind=="TabItem"||kind=="RadioButton")&&e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out v))state=((SelectionItemPattern)v).Current.IsSelected?"Selected":"Available";
        return new Item{Name=name,Kind=kind,Area=area,Element=e,State=state,
          Key=kind+"|"+a.AutomationId+"|"+name+"|"+string.Join(".",e.GetRuntimeId())};
    }
    public static List<Item> Scan(Target t,CancellationToken ct){
        Check(t);
        Bounds b;
        if(!GetWindowRect(t.H,out b))throw new Exception("Cannot read window bounds.");
        Rectangle rect=Rectangle.FromLTRB(b.L,b.T,b.R,b.B);
        var root=AutomationElement.FromHandle(t.H);
        var types=new[]{ControlType.Button,ControlType.CheckBox,ControlType.RadioButton,ControlType.TabItem,ControlType.MenuItem,ControlType.ComboBox,ControlType.Hyperlink,ControlType.Edit};
        var condition=new OrCondition(types.Select(k=>(Condition)new PropertyCondition(AutomationElement.ControlTypeProperty,k)).ToArray());
        var nodes=root.FindAll(TreeScope.Descendants,condition);
        var items=new List<Item>();
        for(int i=0;i<Math.Min(350,nodes.Count)&&items.Count<80;i++){
            ct.ThrowIfCancellationRequested();
            try{var a=Read(nodes[i],rect);if(a!=null)items.Add(a);}catch(ElementNotAvailableException){}catch(InvalidOperationException){}
        }
        Check(t);return items;
    }
    static string Norm(string s){return Regex.Replace(s.ToLowerInvariant().Replace("&",""),@"\s+"," ").Trim();}
    public static int Match(List<Item> all,string label){
        string q=Norm(label);
        if(q=="")return -1;
        int[] hits=Enumerable.Range(0,all.Count).Where(i=>Norm(all[i].Name)==q).ToArray();
        if(hits.Length==1)return hits[0];
        if(hits.Length>1)return -2;
        int[] loose=Enumerable.Range(0,all.Count).Where(i=>Norm(all[i].Name).Contains(q)).ToArray();
        if(loose.Length!=0)return loose.Length==1?loose[0]:-2;
        // Synonym matches can only highlight a control. They never authorize input.
        string[] groups={"increase|increment|plus|add one|raise the count|raise the number|count up","decrease|decrement|minus|subtract one|lower the count|count down","focus mode|focus|reduce distractions","settings|preferences|options","search|find|look up","refresh|reload","undo|go back one step","redo|repeat last action","play|resume","pause|suspend","mute|silence","copy|copy to clipboard","print|printer","next|forward","previous|back","expand|maximize","collapse|minimize","help|assistance"};
        string simple=Regex.Replace(q,@"^(?:i want to |how (?:do|can) i |can you |please )","").TrimEnd('?');
        foreach(var group in groups){
            string[] names=group.Split('|');
            if(!names.Contains(simple))continue;
            var ids=Enumerable.Range(0,all.Count).Where(i=>names.Contains(Norm(all[i].Name))).ToList();
            if(ids.Count>0)return ids.Count==1?ids[0]:-2;
        }
        return -1;
    }
    public static string Block(Target t,Item a,string verb){
        if(verb=="show")return "Guide only. No action requested.";
        if(Regex.IsMatch(a.Name,@"(?i)(?:पासवर्ड|गुप्त|भुगतान|भेजें|भेजो|हटाएं|हटाएँ|मिटाएं|खरीद|सबमिट|अनुमति|पुष्टि|सहेजें|डाउनलोड|अपलोड|इंस्टॉल|પાસવર્ડ|ગુપ્ત|ચુકવણી|મોકલો|કાઢી નાખો|કાઢો|ખરીદ|સબમિટ|મંજૂરી|પુષ્ટિ|સાચવો|ડાઉનલોડ|અપલોડ|ઇન્સ્ટોલ|\b(?:otp|passcode|approve|agree|subscribe|checkout|deposit|withdraw|unlock|verify)\b)"))
            return "Sensitive control. Use the app manually.";
        if(Regex.IsMatch(t.Name,@"(?i)^(cmd|powershell|pwsh|windowsterminal|regedit|taskmgr|consent|credentialuiBroker|mmc|securityhealthsystray|explorer|systemsettings|keepass.*|1password|bitwarden)$"))
            return "Guide only for this application.";
        if(Regex.IsMatch(a.Name,@"(?i)\b(send|submit|pay|buy|purchase|checkout|transfer|delete|remove|erase|format|sign|log in|login|password|install|publish|share|upload|download|confirm|allow|run|close|save|discard|reset|exit|order|ok|yes|accept|authorize|grant|unsubscribe|uninstall|shut down|restart)\b"))
            return "Review this sensitive control manually.";
        if(verb=="write"&&a.Kind=="Edit"&&!Regex.IsMatch(a.Name,@"(?i)pass|secret|pin\b|card|token|address|url|search|recipient|email|command|code|payment"))return "";
        if(verb=="select"&&(a.Kind=="TabItem"||a.Kind=="RadioButton")&&a.State=="Available")return "";
        if(verb=="click"&&a.Kind=="Button")return "";
        if((verb=="turn on"||verb=="turn off")&&a.Kind=="CheckBox"&&(a.State=="On"||a.State=="Off"))
          return (verb=="turn on")==(a.State=="On")?"Already in the requested state.":"";
        return "Guide only. Use click for buttons or turn on / off for checkboxes.";
    }
    public static Item Fresh(List<Item> list,Item old){
        var matches=list.Where(i=>i.Key==old.Key&&i.Area==old.Area&&i.State==old.State).ToList();
        if(matches.Count!=1)throw new Exception("Control moved or changed. Preview again.");
        return matches[0];
    }
    internal static Item FreshForAction(List<Item> list,Item old){
        var current=Fresh(list,old);
        if(String.IsNullOrEmpty(old.Key)||current.Kind!=old.Kind||current.Name!=old.Name||
           list.Count(x=>String.Equals(x.Name,old.Name,StringComparison.OrdinalIgnoreCase))!=1)
            throw new Exception("Control changed or became ambiguous. Review again.");
        return current;
    }
    public static string Act(Target t,Item old,string verb,CancellationToken ct,uint? stamp=null){
        var a=FreshForAction(Scan(t,ct),old);
        var block=Block(t,a,verb);if(block!="")throw new Exception(block);
        object pattern;
        if(!a.Element.TryGetCurrentPattern(verb=="click"?InvokePattern.Pattern:verb=="select"?SelectionItemPattern.Pattern:TogglePattern.Pattern,out pattern))
            throw new Exception("This app does not expose the required Windows control.");
        Check(t);
        if(GetForegroundWindow()!=t.H)throw new Exception("Focus changed. Nothing requested.");
        Executor.Unchanged(stamp);ct.ThrowIfCancellationRequested();
        if(verb=="select"){
            var choice=(SelectionItemPattern)pattern;
            choice.Select();Thread.Sleep(200);
            return choice.Current.IsSelected?"Verified selection of "+a.Name+".":"Selection unverified. Check the app.";
        }
        if(verb=="click"){
            ((InvokePattern)pattern).Invoke();
            return "Button invoked once. Check the target app for the result.";
        }
        ((TogglePattern)pattern).Toggle();
        Thread.Sleep(220);
        string want=verb=="turn on"?"On":"Off";
        return ((TogglePattern)pattern).Current.ToggleState.ToString()==want?
        "Verified "+a.Name+" is "+want+".":"State unverified. Check manually before retrying.";
    }
}
}

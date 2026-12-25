using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace LocalPilot {
// Apps the user can already start from the Start menu, found by the name Windows shows there.
// Spoken words never become a path: they can only pick an entry of this list.
internal static class InstalledApps {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal const string Prefix="shell:AppsFolder\\";
    internal sealed class Entry {internal string Name,Id;}
    static List<Entry> list;static bool set;static readonly object gate=new object();
    // Entries that remove, set up or script things, open a web page, or are a browser (offline mode keeps those closed).
    static readonly Regex Never=new Regex(@"\b(?:uninstall|remove|installer|setup|repair|recovery|command prompt|powershell|terminal|registry editor|cmd|bash|prompt for|run|credential|website|web site|online|help|manual|readme|release notes|documentation|faqs?|"+
        @"chrome|edge|firefox|brave|opera|vivaldi|chromium|tor browser|internet explorer)\b",Opt);
    internal static bool Allowed(string name,string id){
        return !String.IsNullOrWhiteSpace(name)&&!String.IsNullOrWhiteSpace(id)&&name.Length<=100&&id.Length<=400&&!Never.IsMatch(name)&&
            !Regex.IsMatch(id,@"_crx_|^(?:chrome|msedge|brave|opera|vivaldi)\b",Opt)&& // a website that a browser installed as an app
            !Regex.IsMatch(id,@"^[a-z][a-z0-9+.-]+:(?!\\)|[""\p{C}]|\.(?:url|html?|txt|pdf|chm|rtf|bat|cmd|ps1|vbs|js|msi|msc|reg)$",Opt);
    }
    static List<Entry> Read(){
        var found=new List<Entry>();
        var t=new Thread(()=>{
            try{
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach(dynamic item in shell.NameSpace("shell:AppsFolder").Items()){
                    string name=item.Name,id=item.Path;
                    if(Allowed(name,id))found.Add(new Entry{Name=name,Id=id});
                }
            }catch(Exception){}
        });
        t.IsBackground=true;t.SetApartmentState(ApartmentState.STA);t.Start();
        return t.Join(6000)?found:new List<Entry>();
    }
    internal static void Use(List<Entry> fixedList){lock(gate){list=fixedList;set=fixedList!=null;}}
    internal static void Refresh(){var fresh=Read();lock(gate)if(!set&&fresh.Count>0)list=fresh;}
    static List<Entry> All(){lock(gate){if(list==null)list=Read();return list;}}
    internal static string Letters(string s){return Regex.Replace((s??"").Normalize().ToLowerInvariant(),@"[^\p{L}\p{M}\p{N}]|[\ufe00-\ufe0f\u20d0-\u20ff]","");}
    static readonly Regex Chat=new Regex("^"+ChatTask.App+"$",Opt);
    static string Clean(string name){
        name=Regex.Replace(name.Trim().TrimEnd('.','!','?','।',','),@"^(?:the|my) |,? (?:please|for me)$","",Opt).Trim();
        name=Regex.Replace(name,@" (?:desktop )?(?:app|application|ऐप|एप|એપ)$","",Opt).Trim();
        return Chat.IsMatch(name)?"WhatsApp":name;
    }
    // One entry, or none. Several equally good names are returned in "close" so the user can say which.
    internal static Entry Find(string words,out List<string> close,bool exact=false){
        close=new List<string>();string name=Clean(words),key=Letters(name);
        if(key.Length<2||key.Length>60)return null;
        var all=All();
        var hits=all.Where(x=>Letters(x.Name)==key).ToList();
        if(hits.Count==0&&key.Length>=4&&!exact)hits=all.Where(x=>Regex.IsMatch(x.Name,@"(?:^|[^\p{L}\p{N}])"+Regex.Escape(name)+@"(?:$|[^\p{L}\p{N}])",Opt)).ToList();
        if(hits.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1)return hits[0];
        close=hits.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();return null;
    }
    internal static Command Open(string words,bool exact=false){
        List<string> close;var one=Find(words,out close,exact);
        if(one!=null)return new Command("App",Prefix+one.Id,one.Name);
        return close.Count==0?null:new Command("Help","Several apps match: "+String.Join(", ",close)+". Say the full name.","Which app?",false);
    }
    // Explorer opens the entry exactly as a click in the Start menu would.
    internal static bool Launch(string value){
        if(!value.StartsWith(Prefix,StringComparison.Ordinal))return false;
        string id=value.Substring(Prefix.Length);
        if(!All().Any(x=>x.Id==id))throw new Exception("That app is no longer in the Start menu.");
        using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+value+"\""){UseShellExecute=false})){}
        return true;
    }
}
}

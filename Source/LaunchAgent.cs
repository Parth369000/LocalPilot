using System;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
namespace LocalPilot {
internal static class LaunchAgent {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    const string Chrome=@"(?:(?:google |गूगल |ગૂગલ )?(?:chrome|क्रोम|ક્રોમ))";
    const string Edge=@"(?:(?:microsoft |माइक्रोसॉफ्ट |માઇક્રોસોફ્ટ )?(?:edge|एज|એજ))";
    const string Tube=@"(?:you ?tube|यू ?ट्यूब|યુટ્યુબ|યૂટ્યૂબ|યુટ્યૂબ|યુટયુબ)";
    const string Destination="(?:"+Chrome+"|"+Edge+"|"+Tube+"|google|गूगल|ગૂગલ)";
    const string GoogleUrl="https://www.google.com/search?q=";
    const string VideoUrl="https://www.youtube.com/results?search_query=";
    static string Exe(string app){
        string file=app=="Chrome"?@"Google\Chrome\Application\chrome.exe":
                    app=="Edge"?@"Microsoft\Edge\Application\msedge.exe":@"Microsoft VS Code\Code.exe";
        foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}){
            string root=Environment.GetFolderPath(folder);
            if(string.IsNullOrEmpty(root))continue;
            if(app=="VS Code"&&folder==Environment.SpecialFolder.LocalApplicationData)root=Path.Combine(root,"Programs");
            string path=Path.Combine(root,file);
            if(File.Exists(path))return path;
        }
        return null;
    }
    static Command App(string label){
        string path=Exe(label);
        return path==null?new Command("Help",label+" was not found in its usual installation folder.","App unavailable",false):new Command("App",path,label);
    }
    static Command Settings(string page,string label){return new Command("App","ms-settings:"+page,label);}
    internal static Command Parse(string text){
        string s=text.Trim().TrimEnd('.','!','?','।').Trim();
        var m=Regex.Match(s,@"^(?:open|start|launch|go to) (?:the )?(?<site>"+Destination+@")(?: browser)?,? (?:(?:and |and then |then )?(?:search(?: the web)?(?: for)?|look up|find)) (?<query>.+)$",Opt);
        if(!m.Success)m=Regex.Match(s,@"^(?:search(?: for)?|look up) (?<query>.+?) (?:in|on|using) (?<site>"+Destination+@")$",Opt);
        if(!m.Success)m=Regex.Match(s,@"^(?<site>"+Destination+@") (?:में|पर|में जाकर|खोलकर|खोलो और|ખોલીને|ખોલો અને|પર|માં) (?<query>.+?) (?:सर्च करो|सर्च करें|खोजो|खोजें|શોધો|શોધી આપો|સર્ચ કરો|સર્ચ કર)$",Opt);
        if(m.Success){
            string site=m.Groups["site"].Value,q=m.Groups["query"].Value.Trim();
            bool video=Regex.IsMatch(site,"^"+Tube+"$",Opt);
            if(Regex.IsMatch(q," on "+Tube+"$",Opt)){video=true;q=Regex.Replace(q," on "+Tube+"$","",Opt);}
            string url=(video?VideoUrl:GoogleUrl)+Uri.EscapeDataString(q);
            if(Regex.IsMatch(site,"^"+Chrome+"$",Opt))return new Command("Browser",url,"Chrome");
            if(Regex.IsMatch(site,"^"+Edge+"$",Opt))return new Command("Browser",url,"Edge");
            return new Command("Web",url,video?"YouTube":"Google");
        }
        m=Regex.Match(s,@"^(?:(?:open|launch|start|go to|show me|खोलो|खोलें|ખોલો) (?:the )?(?<app>.+)|(?<app>.+?) (?:खोलो|खोलें|खोल दो|चालू करो|ખોલો|ખોલી આપો|ચાલુ કરો))$",Opt);
        if(!m.Success)return null;
        string name=m.Groups["app"].Value.ToLowerInvariant();
        if(Regex.IsMatch(name,"^"+Chrome+"(?: browser)?$",Opt))return App("Chrome");
        if(Regex.IsMatch(name,"^"+Edge+"(?: browser)?$",Opt))return App("Edge");
        switch(name){
            case "visual studio code":case "vs code":case "vscode":case "v s code":case "वी एस कोड":case "વી એસ કોડ":return App("VS Code");
            case "settings":case "windows settings":case "system settings":case "सेटिंग्स":case "सेटिंग":case "સેટિંગ્સ":case "સેટિંગ":return Settings("","Settings");
            case "bluetooth":case "bluetooth settings":case "ब्लूटूथ":case "બ્લૂટૂથ":return Settings("bluetooth","Bluetooth");
            case "wifi":case "wi fi":case "wi-fi":case "wifi settings":case "wi-fi settings":case "वाईफाई":case "વાઇફાઇ":return Settings("network-wifi","Wi-Fi");
            case "microphone settings":case "microphone permissions":case "mic settings":case "माइक सेटिंग्स":case "માઇક સેટિંગ્સ":return Settings("privacy-microphone","Microphone");
            case "sound settings":case "audio settings":case "volume settings":case "साउंड सेटिंग्स":case "સાઉન્ડ સેટિંગ્સ":return Settings("sound","Sound");
            case "display settings":case "brightness settings":case "डिस्प्ले सेटिंग्स":case "ડિસ્પ્લે સેટિંગ્સ":return Settings("display","Display");
            case "maps":case "google maps":case "गूगल मैप्स":case "ગૂગલ મેપ્સ":return new Command("Web","https://www.google.com/maps/","Maps");
            case "google drive":case "गूगल ड्राइव":case "ગૂગલ ડ્રાઇવ":return new Command("Web","https://drive.google.com/","Drive");
            case "whatsapp web":return new Command("Web","https://web.whatsapp.com/","WhatsApp Web");
            case "whatsapp":case "what's app":case "what’s app":case "what's up":case "whats up":case "व्हाट्सएप":case "વોટ્સએપ":
                // The installed app first. The website only when there is no app.
                return InstalledApps.Open("WhatsApp")??new Command("Web","https://web.whatsapp.com/","WhatsApp Web");
            default:return null;
        }
    }
    internal static void Browser(Command c){
        if(c.Kind!="Browser"||(c.Label!="Chrome"&&c.Label!="Edge")||
          !(c.Value.StartsWith(GoogleUrl,StringComparison.Ordinal)||c.Value.StartsWith(VideoUrl,StringComparison.Ordinal))||
          Regex.IsMatch(c.Value,@"[\s""\\\p{C}]"))throw new InvalidOperationException("Invalid browser request.");
        string exe=Exe(c.Label);
        if(exe==null)throw new FileNotFoundException(c.Label+" was not found.");
        using(var p=Process.Start(new ProcessStartInfo(exe,"\""+c.Value+"\""){UseShellExecute=false})){}
    }
}
}

using System;
using System.Text.RegularExpressions;

namespace LocalPilot {
// Normalize complete requests only. A transcript never supplies a process name,
// executable path or URL. Existing agents resolve the fixed labels and review web requests.
internal static class NaturalSpeech {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Courtesy=new Regex(
        @"^(?:(?:(?:hey|hello|hi|ok|okay) )?(?:local ?pilot|pilot|लोकल पायलट|લોકલ પાયલટ)|"+
        @"(?:can|could|would|will) (?:you|u)|i (?:want|need|would like) you to|i'd like you to|"+
        @"please|kindly|कृपया|क्या आप|मेरे लिए|मुझे|जरा|ज़रा|કૃપા કરીને|કૃપા કરી|મહેરબાની કરીને|मेहरबानी करके|મારા માટે|મને|જરા|mere liye)[,:]? ",Opt);

    const string Open=@"(?:open(?: up)?|go ahead and open|bring up|pull up|start|launch|go to|take me to|खोलो|खोलें|ओपन करो|ખોલો|ઓપન કરો)";
    const string OpenEnding=@"(?:खोलो|खोलें|खोल दो|खोल दीजिए|खोल दीजिये|खोल देना|खोलकर दो|चालू करो|"+
        @"(?:ओपन|open) (?:करो|करें|कर दो|कर दीजिए)|ખોલો|ખોલી આપો|ખોલી આપ|ખોલી દો|ચાલુ કરો|"+
        @"(?:ઓપન|open) (?:કરો|કર|કરી આપો|કરી દો)|kholo|khol do|khol dijiye|kholi aapo|open karo|open kar do)";
    static readonly Regex OpenRequest=new Regex(
        @"^(?:"+Open+@" (?<name>.+)|(?<name>.+?) (?:को |ને |ko )?"+OpenEnding+@")$",Opt);
    static readonly Regex Tail=new Regex(@",? (?:please|for me|for me please|प्लीज़|प्लीज|પ્લીઝ)$",Opt);
    static readonly Regex Article=new Regex(@"^(?:a|the|my|मेरी|मेरा|મારું|મારી) ",Opt);
    static readonly Regex AppSuffix=new Regex(@" (?:app|application|ऐप|એપ)$",Opt);
    static readonly Regex WindowRequest=new Regex(
        @"^(?:(?<verb>maximi[sz]e|minimi[sz]e|restore|switch (?:back )?to|focus on) (?<name>.+?)|"+
        @"bring (?<name>.+?) to (?:the )?front)$",Opt);
    static readonly Regex Current=new Regex(@"^(?:(?:my |the )?(?:current|active)|this|my)? ?(?:window|app)$",Opt);

    const string Chrome=@"(?:(?:google |गूगल |गुगल |ગૂગલ |ગુગલ )?(?:chrome|crome|क्रोम|ક્રોમ))";
    const string Edge=@"(?:(?:microsoft |माइक्रोसॉफ्ट |માઇક્રોસોફ્ટ )?(?:edge|एज|એજ))";
    const string Video=@"(?:you ?tube|u tube|यू ?ट्यूब|यूट्यूब|यू ट्युब|યુટ્યુબ|યૂ ટ્યૂબ|યૂટ્યૂબ|યુટ્યૂબ|યુટયુબ)";
    const string Google=@"(?:google|गूगल|गुगल|ગૂગલ|ગુગલ)";
    const string Site=@"(?:(?<chrome>"+Chrome+@")(?: browser)?|(?<edge>"+Edge+@")(?: browser)?|(?<video>"+Video+@")|(?<google>"+Google+@"))";
    static readonly Regex SiteName=new Regex("^"+Site+"$",Opt);
    static string SiteLabel(Match m){
        if(m.Groups["chrome"].Success)return "Chrome";
        if(m.Groups["edge"].Success)return "Edge";
        return m.Groups["video"].Success?"YouTube":"Google";
    }

    // Only capture the service and the query. Do not replace words *inside* a query.
    const string SearchIn=@"(?:(?:search|look up) (?:on |in |using )?|find (?:on |in |using ))"+Site;
    const string SiteSearch=@"(?:(?:open(?: up)?|start|launch|go to) (?:the )?)?"+Site+
        @"(?:,? (?:and then|and|then|पर|पे|में|પર|માં|par|pe|mein|me|ma))? "+
        @"(?:search(?: the web)?|look up|सर्च करो|खोजो|સર્ચ કરો|શોધો)";
    static readonly Regex Missing=new Regex("^(?:"+SearchIn+"|"+SiteSearch+@")(?: for| about)?$",Opt);
    static readonly Regex[] Searches={
        new Regex("^(?:"+SearchIn+"|"+SiteSearch+@") (?:for |about )?(?<q>.+)$",Opt),
        new Regex(@"^(?:look for|find|show me|look up|search(?: for)?) (?<q>.+?) (?:on|in|using) "+Site+"$",Opt),
        new Regex("^"+Site+@" ?(?:पर|पे|में|खोलकर|खोलो और|પર|માં|ખોલીને|ખોલો અને|par|pe|mein|me|ma) (?<q>.+?) "+
            @"(?:सर्च करो|सर्च करें|सर्च कर दो|सर्च कीजिए|खोजो|खोजें|खोज कर दो|સર્ચ કરો|સર્ચ કર|સર્ચ કરી આપો|સર્ચ કરી દો|શોધો|શોધી આપો|search karo|search kar do|search કરો|search करो)$",Opt)
    };
    static readonly Regex FileRequest=new Regex(@"^(?:(?:find|search)(?: for)? (?:a )?)?(?:files?|फाइल|फ़ाइल|ફાઇલ|ફાઈલ)(?: |$)",Opt);
    static string KnownName(string name){
        name=Article.Replace(name.Normalize(),"");
        name=Regex.Replace(name,@" (?:फ\u093c?ोल्डर|ફોલ્ડર)$","");
        switch(name.ToLowerInvariant()){
            case "documents folder":case "documents":case "डॉक्यूमेंट्स":case "ડોક્યુમેન્ટ્સ":return "Documents";
            case "downloads folder":case "download folder":case "downloads":case "डाउनलोड":case "डाउनलोड्स":case "ડાઉનલોડ":case "ડાઉનલોડ્સ":return "Downloads";
            case "desktop":case "desktop folder":case "डेस्कटॉप":case "ડેસ્કટોપ":return "Desktop";
            case "pictures":case "pictures folder":return "Pictures";
        }
        name=AppSuffix.Replace(name,"");
        var site=SiteName.Match(name);
        if(site.Success)return SiteLabel(site);
        switch(name.ToLowerInvariant()){
            case "calculator":case "windows calculator":case "microsoft calculator":case "calc":
            case "कैलकुलेटर":case "कैलक्युलेटर":case "केलकुलेटर":case "કેલ્ક્યુલેટર":case "કેલક્યુલેટર":return "Calculator";
            case "notepad":case "note pad":case "windows notepad":case "microsoft notepad":
            case "नोटपैड":case "नोट पैड":case "નોટપેડ":case "નોટ પેડ":return "Notepad";
            case "microsoft paint":case "ms paint":case "paint":case "पेंट":case "પેઇન્ટ":return "Paint";
            case "windows explorer":case "file explorer":case "explorer":case "फाइल एक्सप्लोरर":case "ફાઇલ એક્સપ્લોરર":return "File Explorer";
            case "settings":case "windows settings":case "system settings":case "सेटिंग्स":case "સેટિંગ્સ":return "Settings";
            case "chat g p t":case "chatgpt":case "chat gpt":case "चैट जीपीटी":case "ચેટ જીપીટી":return "ChatGPT";
            case "git hub":case "github":return "GitHub";
            case "g mail":case "gmail":case "जीमेल":case "જીમેલ":return "Gmail";
            case "vs code":case "visual studio code":case "v s code":case "vscode":return "VS Code";
            case "whats app":case "whatsapp":case "what's app":return "WhatsApp";
            case "whatsapp web":return "WhatsApp Web";
            case "claude":return "Claude";
            default:return null;
        }
    }
    internal static string WithoutCourtesy(string text){
        for(int i=0;i<4;i++){
            var match=Courtesy.Match(text);
            if(!match.Success)break;
            text=text.Substring(match.Length);
        }
        return text;
    }
    internal static string Normalize(string text){
        if(String.IsNullOrWhiteSpace(text)||text.Length>500)return text;
        text=WithoutCourtesy(text);
        if(FileRequest.IsMatch(text))return text;
        string line=text.TrimEnd('.','!','?','।').Trim();
        var missing=Missing.Match(line);
        if(missing.Success)return "search "+SiteLabel(missing).ToLowerInvariant();
        foreach(var pattern in Searches){
            var search=pattern.Match(line);
            if(search.Success)return "open "+SiteLabel(search)+" and search for "+search.Groups["q"].Value;
        }
        // Suffix removal is limited to an exact known target. Preserve literal
        // text in notes, searches, questions, file names and named controls.
        line=Tail.Replace(line,"");
        var app=OpenRequest.Match(line);
        if(app.Success){
            string name=KnownName(app.Groups["name"].Value);
            if(name!=null)return "open "+name;
        }
        var window=WindowRequest.Match(line);
        if(window.Success){
            string raw=window.Groups["name"].Value;
            string name=Current.IsMatch(raw)?"this window":KnownName(raw);
            string verb=window.Groups["verb"].Value;
            if(verb==""||verb.Equals("switch back to",StringComparison.OrdinalIgnoreCase))verb="switch to";
            if(name!=null)return verb+" "+name;
        }
        return text;
    }
}
}

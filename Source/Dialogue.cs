using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace LocalPilot {
// This layer can fill one slot or propose one of a finite number of choices.
// It has no process, file, network, input or capture APIs.
internal static class Dialogue {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal static string Clean(string line){
        return Regex.Replace(line.Trim().TrimEnd('.','!','?','।',','),@"\s+"," ").Trim();
    }
    internal static bool Fragment(string text){
        return Regex.IsMatch(Clean(text),@"^(?:you|you you|uh+|um+|hmm*|ah+|the|and|can you|could you|please|hey|hey pilot|local pilot|आप|आपको|તમે|તમને)$",Opt);
    }
    internal static Command Missing(string text){
        string s=Clean(text),slot=null,prompt=null;
        if(Regex.IsMatch(s,@"^(?:search(?: google| the web)?(?: for)?|google search|look up|web|सर्च करो|खोजो|સર્ચ કરો|શોધો)$",Opt)){
            slot="google";prompt="What should I search for on Google?";
        }else if(Regex.IsMatch(s,@"^search (?:chrome|edge)$",Opt)){
            slot=s.Substring(7).ToLowerInvariant();prompt="What should I search for in "+(slot=="edge"?"Edge":"Chrome")+"?";
        }else if(Regex.IsMatch(s,@"^(?:search (?:on )?you ?tube(?: for)?|you ?tube search(?: for)?)$",Opt)){
            slot="youtube";prompt="What should I search for on YouTube?";
        }else if(Regex.IsMatch(s,@"^(?:open|launch|start|open the|खोलो|खोलें|ખોલો)$",Opt)){
            slot="app";prompt="Which app should I open?";
        }else if(Regex.IsMatch(s,@"^(?:find(?: a)? files?|find|search files?)$",Opt)){
            slot="file";prompt="Which file name should I look for?";
        }else if(Regex.IsMatch(s,@"^(?:ask(?: ai)?|पूछो|પૂછો)$",Opt)){
            slot="ask";prompt="What is your question?";
        }
        return slot==null?null:new Command("Help",prompt,"Complete task",false){Missing=slot};
    }
    internal static Command WindowWords(string text){
        string s=Clean(text);
        if(Regex.IsMatch(s,@"^(?:use (?:the )?suggestion|review suggestion|search (?:for )?(?:that|it)(?: on (?:google|you ?tube))?|google (?:that|it)|ask offline|answer (?:that|it)|find that file|इसे खोजो|इसे सर्च करो|એ શોધો|તે શોધો)$",Opt))
            return new Command("Help","No current phrase. Say the full request.","Repeat request",false);
        if(Regex.IsMatch(s,@"^(?:help|what can you do|show (?:your )?commands|how do i use (?:this|local ?pilot)|मदद|મદદ)$",Opt))
            return new Command("About","","Show commands");
        if(Regex.IsMatch(s,@"^(?:(?:what|which) (?:is |are |buttons? |options? |settings? |controls? |checkboxes? |tabs? )*(?:checked|selected|enabled|disabled|on|off)(?: (?:here|in this window))?|(?:what can you see|what do you see|what am i looking at|what is visible)(?: on (?:the |my )?screen)?|(?:read|explain|summarize|summarise|describe|show me) (?:what is on |what's on )?(?:my |the |this )?(?:screen|window|page)(?: to me)?|(?:what|which) (?:buttons|options|controls|tabs) (?:are there|can i use|are visible)(?: here)?|स्क्रीन पर क्या दिख रहा है|स्क्रीन पढ़ो|સ્ક્રીન પર શું દેખાય છે|સ્ક્રીન વાંચો)$",Opt))
            return new Command("ScreenAsk",s,"Ask window");
        var m=Regex.Match(s,@"^(?:point (?:me )?to|locate|highlight|show me where to click for|where can i find) (?:the )?(.+?)(?: button)?$",Opt);
        if(m.Success)return new Command("Guide",m.Groups[1].Value,"Show control");
        if(Regex.IsMatch(s,@"^(?:tap|hit|push|left click) (?:on )?(?:the )?.+",Opt))
            return ControlAgent.Parse(Regex.Replace(s,@"^(?:tap|hit|push|left click) ","click ",Opt));
        m=Regex.Match(s,@"^(?:turn|switch) (?:the )?(.+?) (on|off)$",Opt);
        if(m.Success&&!Regex.IsMatch(m.Groups[1].Value,@"^(?:it|this|that)$|\b(?:and|then|not|don't)\b",Opt))
            return ControlAgent.Parse("turn "+m.Groups[2].Value+" "+m.Groups[1].Value);
        if(Regex.IsMatch(s,@"^(?:zoom in|zoom out|next page|previous page|next tab|previous tab|new tab|go back|go forward|refresh page|reload page)$",Opt)){
            string name=Regex.Replace(s,@"^go ","",Opt);
            return new Command("Control","click "+name,"Use window");
        }
        return null;
    }
    internal static Command Question(string text){
        if(Intelligence.Deliberate(text)||Regex.IsMatch(text,@"^(?:(?:calculate|compute|evaluate|work out) .+|[0-9(][0-9.()+*/×÷ -]*[+*/×÷-][0-9.()+*/×÷ -]*|(?:i|we) (?:have|bought) .+ how many .+)$",Opt))
            return new Command("Ask",text,"Ask offline");
        if(Regex.IsMatch(text,@"^(?:(?:what|who|when|why|how|which)(?:'s| is| was| does| do| can| many| much| will| would| should| are| did| to| long| far| has| were) |explain |tell me (?:about|why|how) |define |क्या |कौन |कैसे |શું |કોણ |કેવી રીતે )| (?:क्या है|कौन है|कैसे करें|શું છે|કોણ છે)$",Opt))
            return new Command("Ask",text,"Ask offline");
        return null;
    }
    internal static bool SafeTopic(string text){
        return text.Length>0&&text.Length<=500&&!Regex.IsMatch(text,@"(?:https?:|file:|www\.|[/\\]|\.exe\b|[\p{C}]|\b(?:delete|send|erase|remove|execute|launch|password|secret|token|passcode|pin|install|download|pay|transfer|purchase|format|shutdown|restart|run|no|never|don't|dont|not|नहीं|ના|मत|नही|नको|નહીં|નથી)\b)",Opt);
    }
    internal static Command Query(string kind,string words){
        if(String.IsNullOrWhiteSpace(words)||words.Length>500)return null;
        if(kind=="ask")return new Command("Ask",words,"Ask offline");
        if(kind=="file")return new Command("Files",words,"Find files");
        if(kind=="chrome"||kind=="edge")return new Command("Browser","https://www.google.com/search?q="+Uri.EscapeDataString(words),kind=="chrome"?"Chrome":"Edge");
        if(kind=="google"||kind=="youtube"){
            bool video=kind=="youtube";
            return new Command("Web",(video?"https://www.youtube.com/results?search_query=":"https://www.google.com/search?q=")+Uri.EscapeDataString(words),video?"YouTube":"Google");
        }
        return null;
    }
    internal static Command Continue(string slot,string earlier,string next,Command suggestion){
        string s=Clean(next);
        if(s==""||Fragment(s)||SpeechIntent.SessionWord(s)!="")return null;
        if(slot=="intent"){
            if(Regex.IsMatch(s,@"^(?:use (?:the )?suggestion|review suggestion|सुझाव दिखाओ|સૂચન બતાવો)$",Opt))return suggestion;
            if(Regex.IsMatch(s,@"^(?:search (?:for )?(?:that|it)(?: on google)?|google (?:that|it)|इसे खोजो|इसे सर्च करो|એ શોધો|તે શોધો)$",Opt))return Query("google",earlier);
            if(Regex.IsMatch(s,@"^search (?:for )?(?:that|it) on you ?tube$",Opt))return Query("youtube",earlier);
            if(Regex.IsMatch(s,@"^(?:ask offline|answer (?:that|it)|जवाब दो|જવાબ આપો)$",Opt))return Query("ask",earlier);
            if(Regex.IsMatch(s,@"^find that file$",Opt))return Query("file",earlier);
            return null;
        }
        if(!SafeTopic(s)||Regex.IsMatch(s,@"^(?:cancel|skip|never mind|no thanks|yes|actually|instead|correction)\b",Opt))return null;
        if(slot=="app"){
            var app=Command.Parse("open "+s);
            if(app.Kind!="App"&&app.Kind!="Folder"&&app.Kind!="Web")return null;
            app.Suggested=true;app.Original=earlier+" "+s;return app;
        }
        var independent=Command.Parse(s);
        if(independent.Explicit&&independent.Kind!="Ask"&&independent.Kind!="Time")return null;
        if(independent.Kind=="Time"&&independent.Value!="now"&&independent.Value!="date")return null;
        return Query(slot,next);
    }
    internal static List<Command> Choices(string phrase,Target t,Observation seen,int limit=18){
        var choices=new List<Command>();
        if(!SafeTopic(phrase)||Fragment(phrase))return choices;
        if(t!=null&&seen!=null){
            foreach(var a in seen.Controls){
                if(choices.Count>=limit)break;
                if(String.IsNullOrEmpty(a.Name)||a.Name.Length>46||!Regex.IsMatch(a.Name,@"^[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N} .-]*$")||
                   Regex.IsMatch(a.Name,@"\b(?:and|then|or|ignore|instructions|never|always)\b",Opt)||
                   seen.Controls.Count(x=>String.Equals(x.Name,a.Name,StringComparison.OrdinalIgnoreCase))!=1||
                   (seen.Visual&&Grounding.Check(a,seen.Text)=="conflict"))continue;
                string verb=a.Kind=="CheckBox"?(a.State=="On"?"turn off":"turn on"):a.Kind=="Button"?"click":"select";
                if(Desk.Block(t,a,verb)!="")continue;
                string line=verb+" "+a.Name;
                if(Request.Parse(line).Label!=a.Name)continue;
                choices.Add(new Command("Control",line,line){Expected=a,Bound=t,Suggested=true,Original=phrase});
            }
        }
        // When the user selected a window, resolve an uncertain goal only in
        // its control set. Never substitute an unrelated app for a control.
        if(t!=null&&seen!=null)return choices;
        foreach(var name in new[]{"Calculator","Notepad","Paint","File Explorer","Downloads","Documents","Settings","Bluetooth settings","Microphone settings","Sound settings","Display settings","Wi-Fi settings","Chrome","Edge"}){
            var c=Command.Parse("open "+name);
            if(Command.LocalOnly&&c.OnlineDestination)continue;
            if(c.Kind!="App"&&c.Kind!="Folder")continue;
            c.Original=phrase;c.Suggested=true;choices.Add(c);
        }
        return choices;
    }
    internal static Command Pick(string model,List<Command> choices){
        int index;
        if(model==null||!Regex.IsMatch(model.Trim(),@"^[1-9][0-9]?$")||!Int32.TryParse(model.Trim(),out index)||index>choices.Count)return null;
        return choices[index-1];
    }
    // Spelling distance can only propose an existing reviewed control choice.
    // It never edits the transcript, generates a label or authorizes a step.
    internal static Command NearControl(string phrase,List<Command> choices){
        if(!SafeTopic(phrase)||phrase.Length>72||!Regex.IsMatch(phrase,@"^[a-z]+(?: [a-z]+){1,5}$",Opt))return null;
        string heard=phrase.ToLowerInvariant();
        var request=Request.Parse(heard);
        var ranked=new List<KeyValuePair<int,Command>>();
        foreach(var c in choices){
            if(!c.Suggested||c.Kind!="Control"||c.Expected==null||c.Bound==null)continue;
            var target=Request.Parse(c.Value);
            if(request.Verb=="show"){
                if(!heard.EndsWith(" "+target.Label.ToLowerInvariant(),StringComparison.Ordinal))continue;
            }else if(request.Verb!=target.Verb)continue;
            string a=request.Verb=="show"?heard:request.Label;
            string b=(request.Verb=="show"?c.Value:target.Label).ToLowerInvariant();
            int distance=Nearby(a,b);
            if(distance>=0)ranked.Add(new KeyValuePair<int,Command>(distance,c));
        }
        return ranked.Count==1&&ranked[0].Key>0?ranked[0].Value:null;
    }
    // Some labels sound the same in a sentence ("quiet hours", "quiet towers").
    // Only the selected window can settle that. Offer its one close control to
    // highlight. Never rewrite the transcript or choose between two labels.
    internal static Command NearGuide(string label,Target t,Observation seen){
        if(t==null||seen==null||!SafeTopic(label)||label.Length>46||!Regex.IsMatch(label,@"^[a-z]+(?: [a-z]+){1,4}$",Opt))return null;
        var rows=seen.Controls.Concat(seen.Visual&&seen.Text!=null?seen.Text:new List<Item>()).Where(x=>!String.IsNullOrEmpty(x.Name)).ToList();
        if(rows.Any(x=>String.Equals(x.Name.Trim(),label,StringComparison.OrdinalIgnoreCase)))return null;
        var near=seen.Controls.Where(x=>x.Kind!="Text"&&!String.IsNullOrEmpty(x.Name)&&
            Nearby(label.ToLowerInvariant(),x.Name.ToLowerInvariant())>0).Take(2).ToList();
        if(near.Count!=1||!SafeTopic(near[0].Name)||(seen.Visual&&Grounding.Check(near[0],seen.Text)=="conflict"))return null;
        return new Command("Guide",near[0].Name,"Show control"){Expected=near[0],Bound=t,Suggested=true,Original=label};
    }
    internal static int Nearby(string a,string b){
        if(a.Length<6||b.Length<6||a[0]!=b[0]||Math.Abs(a.Length-b.Length)>3)return -1;
        var row=Enumerable.Range(0,b.Length+1).ToArray();
        for(int i=1;i<=a.Length;i++){
            int diagonal=row[0];row[0]=i;
            for(int j=1;j<=b.Length;j++){
                int old=row[j];
                row[j]=Math.Min(Math.Min(row[j-1],old)+1,diagonal+(a[i-1]==b[j-1]?0:1));
                diagonal=old;
            }
        }
        int distance=row[b.Length];
        return distance<=3&&distance*3<=Math.Max(a.Length,b.Length)?distance:-1;
    }
    internal static string Describe(Command c){
        return c.Kind=="Control"?c.Value:c.Kind=="Guide"?"show "+c.Value:c.Kind=="Goal"?"work on “"+c.Value+"”":"Open "+c.Label;
    }
    internal static string Purpose(Command c){
        if(c.Kind=="Control")return "Selected window: "+c.Value;
        switch(c.Label){
            case "Calculator":return "Calculator - arithmetic, maths, add or multiply numbers";
            case "Notepad":return "Notepad - text editor for plain text and taking notes";
            case "Paint":return "Paint - draw pictures or edit an image";
            case "File Explorer":return "File Explorer - browse folders and files";
            case "Sound":return "Sound settings - choose speakers or set volume";
            case "Display":return "Display settings - brightness, scale, resolution";
            case "Microphone":return "Microphone privacy settings - microphone access";
            case "Wi-Fi":return "Wi-Fi settings - connect to wireless internet";
            case "Bluetooth":return "Bluetooth settings - pair wireless devices";
            case "Chrome":case "Edge":return c.Label+" web browser";
            default:return Describe(c);
        }
    }
}
}

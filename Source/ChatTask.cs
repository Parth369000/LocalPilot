using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalPilot {
// "Open WhatsApp, find the Krupa chat and send hi": who, and which words. Text rules only, no model and no input.
// Anything that leaves the person or the words open is marked, so it is asked or approved first instead of being guessed.
internal sealed class ChatTask {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal string Who,Words;
    internal bool OpenOnly;  // find the chat, send nothing
    internal bool Picked;    // the user chose this exact chat from the ones offered
    internal string Heard;   // the name as it was said, when "did you mean" had a single suggestion
    internal bool Ask;       // approve first: the app was not named, or the split into person and words is not certain

    internal const string App=@"(?:what['’]?s ?app|what['’]?s ?up|व्हाट्सएप|व्हाट्सऐप|व्हाट्सअप|वॉट्सऐप|वॉट्सएप|वाट्सएप|वाट्सऐप|व्हाट्स एप|વોટ્સએપ|વૉટ્સએપ|વોટ્સઍપ|વ્હોટ્સએપ|વોટ્સ એપ|વોટ્સઅપ|વૉટ્સઍપ)";
    const string And=@"(?:,? (?:and then|and|then|और फिर|और|फिर|aur phir|aur fir|aur|phir|fir|અને પછી|અને|પછી|ane pachi|ane),?|,)? ";
    static readonly Regex Lead=new Regex(@"^(?:(?:open(?: up)?|launch|start|go to|switch to|use|in|on|using|from) (?:the |my )?"+App+@"(?: app)?|"+App+
        @"(?: app)?(?: ?(?:खोलो|खोलकर|खोल कर|खोल के|ओपन करो|ओपन करके|पर|में|से|kholo|khol ke|kholke|khol kar|open karo|open karke|pe|par|me|mein|ખોલો|ખોલીને|ઓપન કરો|પર|માં|માંથી|ma|kholi ne|kholine)))"+And,Opt);
    static readonly Regex Trail=new Regex(@",? (?:on|in|using|via|through|with|from) (?:the |my )?"+App+@"(?: app)?$",Opt);
    static readonly Regex Middle=new Regex(@" (?:on|in|via|using|through) (?:the |my )?"+App+@"(?: app)?(?=,? (?:to|saying|that|and)\b|:)",Opt);
    // Here the app's name itself separates the person from the words.
    static readonly Regex Split=new Regex(@"^(?:(?:send|write|drop) (?:a |the )?"+Msg+@" to|message|msg|text) (?<who>.+?) (?:on|in|via|using|through) (?:the |my )?"+App+@"(?: app)?,? (?<msg>.+)$",Opt);
    static readonly Regex Kind=new Regex(@"^(send|write|drop)((?: \S+){0,4}?) (a |the )?"+App+@"(?= (?:message|msg|text)\b| to\b)",Opt);

    const string Msg=@"(?:message|msg|massage|text)";
    const string Say=@"(?:,? (?:saying|that says|which says|and say|that)|:|,) ";
    const string Them=@"(?:him|her|them|it)";
    static readonly Regex[] Both={
        // find the Krupa chat and send ...
        new Regex(@"^(?:find|open|search(?: for)?|look for|look up|go to|locate) (?:the |my )?(?<who>.+?)(?:['’]s)?(?: (?:chat|contact|conversation))?(?:,? (?:and then|and|then)|,) (?:send|write|type|say|message|text|tell) (?:"+Them+@" )?(?<tail>.+)$",Opt),
        new Regex(@"^(?:send|write|drop) (?:a |the )?"+Msg+@" to (?<who>.+?)"+Say+"(?<msg>.+)$",Opt),
        new Regex(@"^(?:send|write|drop) (?:a |the )?"+Msg+@" to (?<who>.+)$",Opt),
        new Regex(@"^(?:send|write|drop) (?<who>(?!(?:a|an|the|this|that) ).+?) (?:a |the )"+Msg+"(?:"+Say+"(?<msg>.+))?$",Opt),
        new Regex(@"^(?:send|write) (?<tail>.+) to (?<who>.+)$",Opt),
        new Regex(@"^(?:message|msg|text|ping|tell|"+App+@") (?<who>.+?)"+Say+"(?<msg>.+)$",Opt),
    };
    static readonly Regex Nobody=new Regex(@"^(?:send|write|drop) (?:a |the )?"+Msg+@"(?:"+Say+"(?<msg>.+))?$",Opt);
    static readonly Regex Look=new Regex(@"^(?:(?:find|search(?: for)?|look for|look up|locate) (?:the |my )?(?<who>.+?)(?:['’]s)?(?: (?:chat|contact|conversation))?|(?:open|go to|show(?: me)?) (?:the |my )?(?<who>.+?)(?:['’]s)? (?:chat|conversation))$",Opt);
    // Words with no marker between the person and the message.
    static readonly Regex Loose=new Regex(@"^(?:message|msg|text|send|tell|"+App+@") (?<who>\S+) (?<msg>.+)$",Opt);
    static readonly Regex Only=new Regex(@"^(?:message|msg|text) (?<who>.+)$",Opt);

    const string HSend=@"(?:भेजो|भेज दो|भेजें|भेज दीजिए|भेजना|भेज देना|लिखो|लिख दो|बोलो|बोल दो|bhejo|bhej do|bhejna|bhej dena|likho|likh do|bolo|bol do)";
    const string GSend=@"(?:મોકલો|મોકલી દો|મોકલી આપો|મોકલ|લખો|લખી દો|કહો|mokalo|moklo|mokli do|lakho|kaho)";
    const string HMsg=@"(?:मैसेज|मेसेज|मैसिज|संदेश|મેસેજ|મૅસેજ|સંદેશ|message|msg)";
    static readonly Regex[] Local={
        new Regex(@"^(?<who>.+?) ?(?:को|ko|ને|ne) (?:एक |ek |એક )?"+HMsg+@" (?:करो|कर दो|karo|kar do|કરો|કરી દો|"+HSend+"|"+GSend+@")(?: (?:कि|ki|કે|ke)|:|,) (?<msg>.+)$",Opt),
        new Regex(@"^(?<who>.+?) ?(?:को|ko|ને|ne) (?:एक |ek |એક )?"+HMsg+@" (?:करो|कर दो|karo|kar do|કરો|કરી દો|"+HSend+"|"+GSend+")$",Opt),
        new Regex(@"^(?<who>.+?) ?(?:को|ko|ને|ne) (?:बोलो|बताओ|कहो|bolo|batao|kaho|કહો) (?:कि|ki|કે|ke),? (?<msg>.+)$",Opt),
        new Regex(@"^(?<who>.+?) ?(?:की|का|ki|ka|ની|ના|ni|na)? (?:चैट|चॅट|chat|ચેટ) (?:खोलो|ढूंढो|ढूँढो|खोलकर|kholo|dhundo|open karo|ખોલો|શોધો|ખોલીને)(?:,? (?:और|aur|અને|ane),?|,)? (?:उसे |use |તેને |tene )?(?:एक |ek |એક )?(?<msg>.+?)(?: (?:का|ka|નો|no))?(?: "+HMsg+")? (?:"+HSend+"|"+GSend+")$",Opt),
        new Regex(@"^(?<who>.+?) ?(?:को|ko|ને|ne) (?:एक |ek |એક )?(?<msg>.+?)(?: (?:का|ka|નો|no))?(?: "+HMsg+")? (?:"+HSend+"|"+GSend+")$",Opt),
    };
    static readonly Regex LocalLook=new Regex(@"^(?<who>.+?) ?(?:की|का|ki|ka|ની|ના|ni|na)? (?:चैट|chat|ચેટ) (?:खोलो|ढूंढो|ढूँढो|kholo|dhundo|open karo|ખોલો|શોધો)$",Opt);

    // "A hi message" means the word hi. "A birthday message" could mean one that still has to be written, so it is shown first.
    static readonly Regex Greeting=new Regex(@"^(?:h+i+|hello+|hey+|bye|good ?bye|good (?:morning|afternoon|evening|night|day|luck)|gm|gn|thank you|thanks|ok(?:ay)?|yes|no|sorry|welcome|congrat(?:s|ulations)|happy birthday|namaste|नमस्ते|નમસ્તે|हाय|हेलो|हैलो|હાય|હેલો)$",Opt);
    static bool Tail(string tail,ChatTask t){
        var m=Regex.Match(tail,@"^(?:a |an |the |my )?"+Msg+"(?: to "+Them+")?(?:"+Say+"| )(?<msg>.+)$",Opt);
        if(m.Success){t.Words=m.Groups["msg"].Value;return true;}
        if(Regex.IsMatch(tail,@"^(?:a |the |my )?"+Msg+"(?: to "+Them+")?[.!?]?$",Opt))return true; // no words yet
        m=Regex.Match(tail,@"^(?<a>a |an |the )?(?<msg>.+?) "+Msg+"(?: to "+Them+")?[.!?]?$",Opt);
        if(m.Success){
            t.Words=m.Groups["msg"].Value;
            if(!Greeting.IsMatch(t.Words))t.Ask=true;
            return true;
        }
        t.Words=Regex.Replace(Regex.Replace(tail," to "+Them+"[.!?]?$","",Opt),@"^that ","",Opt);return true;
    }
    static string Name(string s){
        s=Regex.Replace(s.Trim().Trim('"','“','”','\'',',').TrimEnd('.','!','?','।').Trim(),@",? please$|^(?:the|my) ","",Opt).Trim();
        s=Regex.Replace(s,@"(?:['’]s)? (?:chat|contact|conversation)$","",Opt).Trim();
        return s==""||Regex.IsMatch(s,"^(?:"+Them+@"|me|you|us|someone|somebody|anyone|a (?:friend|person|contact)|उसे|उसको|તેને)$",Opt)?null:s;
    }
    static string Text(string s){
        s=s.Trim();
        var q=Regex.Match(s,"^[\"“](.+)[\"”][.!?]?$");if(q.Success)return q.Groups[1].Value.Trim();
        q=Regex.Match(s,"^['‘](.+)['’][.!?]?$");if(q.Success)return q.Groups[1].Value.Trim();
        // A closing full stop comes from the recognizer or the end of the request. Dots and other marks stay.
        return s.EndsWith("।",StringComparison.Ordinal)||s.EndsWith(".",StringComparison.Ordinal)&&!s.EndsWith("..",StringComparison.Ordinal)&&!s.Substring(0,s.Length-1).Contains(". ")?s.Substring(0,s.Length-1).Trim():s;
    }
    static ChatTask Finish(ChatTask t,bool named){
        if(t.Who!=null)t.Who=Name(t.Who);
        if(t.Words!=null){t.Words=Text(t.Words);if(t.Words=="")t.Words=null;}
        if(t.Who!=null&&t.Who.Length>70)return null;
        if(!named)t.Ask=true;
        return t;
    }
    internal static ChatTask Read(string text){
        if(String.IsNullOrWhiteSpace(text)||text.Length>700||text.Any(Char.IsControl))return null;
        string s=Regex.Replace(NaturalSpeech.WithoutCourtesy(Regex.Replace(text.Trim()," +"," ")),"^please ","",Opt).Trim();
        bool named=false;
        var lead=Lead.Match(s+" ");
        if(lead.Success){s=(s+" ").Substring(lead.Length).Trim();named=true;if(s.TrimEnd('.','!','?','।')=="")return null;}
        if(!named){
            string bare=s.TrimEnd('.','!','?','।',' ');
            if(Trail.IsMatch(bare)){s=Trail.Replace(bare,"");named=true;}
            else if(Middle.IsMatch(s)){s=Middle.Replace(s,"",1);named=true;}
            else if(Split.IsMatch(s)){var p=Split.Match(s);return Finish(new ChatTask{Who=p.Groups["who"].Value,Words=p.Groups["msg"].Value},true);}
            else if(Kind.IsMatch(s)){s=Regex.Replace(Kind.Replace(s,"$1$2 $3message",1),@"\bmessage message\b|\bmessage (?:msg|text)\b","message",Opt);named=true;}
            else if(Regex.IsMatch(s,"^"+App+" ",Opt))named=true;
        }
        s=Regex.Replace(s,"^please ","",Opt);
        if(Regex.IsMatch(s,@"^(?:do not|don['’]?t|never|मत|ન)\b",Opt))return null;
        // Without the app's name only the plainest message wording counts, and it is approved first.
        if(!named&&!Regex.IsMatch(s,@"^(?:(?:send|write|drop) (?:a |the )?(?:message|msg|text) to |(?:message|text|msg) .+?(?:,? saying|:) )",Opt))return null;
        for(int i=0;i<Both.Length;i++){
            var m=Both[i].Match(s);if(!m.Success)continue;
            var t=new ChatTask{Who=m.Groups["who"].Value};
            if(m.Groups["tail"].Success)Tail(m.Groups["tail"].Value.TrimEnd(' '),t);
            else if(m.Groups["msg"].Success)t.Words=m.Groups["msg"].Value;
            if(t.Words==null&&t.Who.Split(' ').Length>4){
                // "send a message to Krupa I will be late": no marker, so the first word is only a guess.
                int cut=t.Who.IndexOf(' ');t.Words=t.Who.Substring(cut+1);t.Who=t.Who.Substring(0,cut);t.Ask=true;
            }
            return Finish(t,named);
        }
        if(!named)return null;
        var none=Nobody.Match(s);
        if(none.Success)return Finish(new ChatTask{Words=none.Groups["msg"].Success?none.Groups["msg"].Value:null},true);
        foreach(var r in Local){
            var m=r.Match(s.TrimEnd('.','!','?','।',' '));
            if(m.Success)return Finish(new ChatTask{Who=m.Groups["who"].Value,Words=m.Groups["msg"].Success?m.Groups["msg"].Value:null},true);
        }
        var look=Look.Match(s.TrimEnd('.','!','?',' '));if(!look.Success)look=LocalLook.Match(s.TrimEnd('.','!','?','।',' '));
        if(look.Success){var t=Finish(new ChatTask{Who=look.Groups["who"].Value,OpenOnly=true},true);return t==null||t.Who==null?null:t;}
        var one=Regex.Match(s,@"^send (?<tail>(?:a |the )?.+? "+Msg+@")[.!?]?$",Opt);
        if(one.Success){var t=new ChatTask();Tail(one.Groups["tail"].Value,t);return Finish(t,true);}
        one=Regex.Match(s.TrimEnd('.','!','?',' '),@"^send (?<msg>\S+)$",Opt);
        if(one.Success)return Finish(new ChatTask{Words=one.Groups["msg"].Value,Ask=!Greeting.IsMatch(one.Groups["msg"].Value)},true);
        var loose=Loose.Match(s);
        if(loose.Success)return Finish(new ChatTask{Who=loose.Groups["who"].Value,Words=loose.Groups["msg"].Value,Ask=true},true);
        var who=Only.Match(s);
        return who.Success?Finish(new ChatTask{Who=who.Groups["who"].Value},true):null;
    }
    internal static Command Parse(string text){return Read(text)==null?null:new Command("Chat",text,"WhatsApp message");}

    internal string Question(){
        return Who==null&&Words==null?"Who is it for, and what should it say? For example: Krupa, hi":Who==null?"Who should get “"+Words+"”?":"What should it say to "+Who+"?";
    }
    // The answer to that question. Returns null when it does not fit.
    internal ChatTask Fill(string answer){
        string s=(answer??"").Trim();
        if(s==""||s.Length>500||s.Any(Char.IsControl)||Regex.IsMatch(s,@"^(?:cancel|never ?mind|forget it|stop|no|no thanks|nothing|रहने दो|રહેવા દો)[.!]?$",Opt))return null;
        var full=Read(s);
        if(full==null)full=Read("in whatsapp "+s);
        if(full!=null&&!full.OpenOnly&&full.Who!=null&&full.Words!=null&&Regex.IsMatch(s,@"^(?:send|message|text|write|tell)\b|\b(?:saying)\b|(?:को|ko|ને|ne) ",Opt))return full;
        if(Who==null&&Words==null){
            var m=Regex.Match(s,@"^(?:to )?(?<who>[^,:]{1,60})(?:,|:| -) ?(?<msg>.+)$",Opt);
            return m.Success?Finish(new ChatTask{Who=m.Groups["who"].Value,Words=m.Groups["msg"].Value},true):s.Split(' ').Length<=4?Finish(new ChatTask{Who=Regex.Replace(s,"^(?:to|for) ","",Opt)},true):null;
        }
        if(Who==null)return Finish(new ChatTask{Who=Regex.Replace(s,"^(?:to|for|send it to) ","",Opt),Words=Words,Ask=Ask},true);
        return Finish(new ChatTask{Who=Who,Words=Regex.Replace(s,@"^(?:say|write|tell (?:him|her|them)|just say) (?:that )?","",Opt),Ask=Ask},true);
    }

    // ---- Which chat is meant ----
    internal static string Letters(string s){return InstalledApps.Letters(s);}
    static readonly string[] Signs={"ka","kha","ga","gha","nga","cha","chha","ja","jha","nya","ta","tha","da","dha","na","ta","tha","da","dha","na","na","pa","pha","ba","bha","ma","ya","ra","ra","la","la","la","va","sha","sha","sa","ha"};
    static readonly string[] Vowels={"a","aa","i","i","u","u","ru","l","e","e","e","ai","o","o","o","au"};
    static readonly string[] Marks={"a","i","i","u","u","ru","ru","e","e","e","ai","o","o","o","au"};
    // A plain Latin spelling of a Hindi or Gujarati name, because contacts are often saved in Latin letters. Only used to look, then approved.
    internal static string Latin(string s){
        var b=new StringBuilder();
        foreach(char raw in s.Normalize(NormalizationForm.FormD)){
            char c=raw>='\u0a80'&&raw<='\u0aff'?(char)(raw-0x180):raw;
            if(c<'\u0900'||c>'\u097f'){if(b.Length>0&&c==' '&&b[b.Length-1]=='a'&&b.Length>2&&!Regex.IsMatch(b.ToString(),"aa$"))b.Length--;b.Append(Char.ToLowerInvariant(c));continue;}
            int at=c-'\u0915';
            if(at>=0&&at<Signs.Length){b.Append(Signs[at]);continue;}
            at=c-'\u0905';if(at>=0&&at<Vowels.Length){b.Append(Vowels[at]);continue;}
            at=c-'\u093e';
            if(at>=0&&at<Marks.Length){if(b.Length>0&&b[b.Length-1]=='a')b.Length--;b.Append(at==0?"aa":Marks[at]);continue;}
            if(c=='\u094d'){if(b.Length>0&&b[b.Length-1]=='a')b.Length--;continue;}
            if(c=='\u0902'||c=='\u0901')b.Append('n');
        }
        string all=b.ToString();
        if(Regex.IsMatch(all,"[^a]a$")&&!Regex.IsMatch(all,"aa$")&&all.Length>2)all=all.Substring(0,all.Length-1);
        return all.Replace("aa","a");
    }
    internal static bool Indic(string s){return Regex.IsMatch(s,"[\u0900-\u097f\u0a80-\u0aff]");}
    static int Apart(string a,string b){
        var row=Enumerable.Range(0,b.Length+1).ToArray();
        for(int i=1;i<=a.Length;i++){int d=row[0];row[0]=i;for(int j=1;j<=b.Length;j++){int old=row[j];row[j]=Math.Min(Math.Min(row[j-1],old)+1,d+(a[i-1]==b[j-1]?0:1));d=old;}}
        return row[b.Length];
    }
    // How a name sounds, roughly: "asher" and "Asha", "Krupah" and "Krupa". Speech often writes Indian names in an English way.
    internal static string Sound(string s){
        s=Letters(Indic(s)?Latin(s):s);
        foreach(var r in new[]{"ph=f","ck=k","sch=s","sh=s","ch=C","th=t","dh=d","bh=b","gh=g","kh=k","jh=j","ew=u","ou=u","oo=u","ee=i","ea=i","ie=i","ay=e","ai=e","ei=e","aa=a","c=k","q=k","w=v","z=s","y=i","x=ks"}){var p=r.Split('=');s=s.Replace(p[0],p[1]);}
        s=Regex.Replace(s,"(.)\\1+","$1");
        return Regex.Replace(s,"(?:er|ar|or|ah|uh|o)$","a");
    }
    static int Away(string title,string who){
        string said=Sound(who);int best=99;if(said.Length<3)return best;
        foreach(string one in new[]{title}.Concat(Regex.Split(title,@"\s+"))){
            string have=Sound(one);if(have.Length<3||have[0]!=said[0])continue;
            int d=Apart(have,said);if(d<=(Math.Min(have.Length,said.Length)>=6?2:1))best=Math.Min(best,d);
        }
        return best;
    }
    // The answer to "which chat?": yes, a number, or a name. Null when it is none of these.
    internal static string Pick(string answer,string[] names){
        string s=Regex.Replace((answer??"").Trim().ToLowerInvariant().TrimEnd('.','!','?','।'),@",? please$","");
        if(names.Length==1&&Regex.IsMatch(s,@"^(?:yes|yeah|yep|yes send it|yes that one|ok|okay|sure|correct|right|that one|send it|haan|han|ha|हाँ|हां|हा|जी|जी हाँ|હા|હા જી)$",Opt))return names[0];
        string[] order={"first|1st|one|1|पहला|पहले वाला|પહેલું|પહેલો","second|2nd|two|2|दूसरा|दूसरे वाला|બીજું|બીજો","third|3rd|three|3|तीसरा|ત્રીજું|ત્રીજો","fourth|4th|four|4","fifth|5th|five|5","sixth|6th|six|6"};
        for(int i=0;i<Math.Min(order.Length,names.Length);i++)if(Regex.IsMatch(s,"^(?:the )?(?:number )?(?:"+order[i]+")(?: one)?$",Opt))return names[i];
        var c=Choose(names,s,true);
        return c.Name??(c.Close.Count==1?c.Close[0]:null);
    }
    internal sealed class Choice {
        internal string Name;        // the one chat that is meant
        internal bool Sure;          // same letters as the name that was said
        internal bool Twice;         // two chats look exactly the same
        internal List<string> Close=new List<string>(); // to choose from, never used by itself
    }
    // "all" is true when the titles are the full search result, not just the visible part of the list.
    internal static Choice Choose(IEnumerable<string> titles,string who,bool all){
        var c=new Choice();var list=titles.Where(x=>!String.IsNullOrWhiteSpace(x)).ToList();string key=Letters(who);
        if(key=="")return c;
        var same=list.Where(x=>Letters(x)==key).ToList();
        if(same.Count==1){c.Name=same[0];c.Sure=true;return c;}
        if(same.Count>1){c.Twice=true;return c;}
        // Emoji and marks around a name do not matter, whole words do: "Krupa" fits "Krupa Patel", not "Krupalini".
        Func<string,string[]> split=x=>Regex.Split(Regex.Replace(x.ToLowerInvariant(),"[\ufe00-\ufe0f\u20d0-\u20ff]",""),@"[^\p{L}\p{M}\p{N}]+");
            var words=split(who).Where(x=>x!="").ToList();
        var part=list.Where(x=>{var have=split(x);return words.All(have.Contains);}).ToList();
        if(all&&part.Count==1){c.Name=part[0];return c;}
        c.Close=part.Distinct().ToList();
        if(c.Close.Count==0){
            // Speech can spell a name a little differently. These are only offered.
            c.Close=list.Distinct().Select(x=>new{x,d=Away(x,who)}).Where(x=>x.d<99).OrderBy(x=>x.d).Select(x=>x.x).ToList();
        }
        if(c.Close.Count>6)c.Close=c.Close.Take(6).ToList();
        return c;
    }
}
}

using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
namespace LocalPilot {
internal static class Phrases{
    static readonly string[][] labels={
        new[]{"Focus mode","फोकस मोड","फ़ोकस मोड","फोकस मोड़","फोकस","ફોકસ મોડ","ફોકસ મોડે","ફોકસ"},
        new[]{"Quiet hours","शांत समय","क्वाइट आवर्स","क्वाइट अवर्स","શાંત સમય","ક્વાયટ અવર્સ"},
        new[]{"Increase","बढ़ाएँ","बढ़ाओ","बढ़ाना","इंक्रीज","इंक्रीज़","बढाओ","बढ़ाओ","વધારો","વધારવું","ઇન્ક્રીસ","ઇનક્રીસ"},
        new[]{"Decrease","घटाओ","घटाएँ","कम करो","डिक्रीज","ઘટાડો","ઓછું કરો","ડિક્રીસ"},
        new[]{"Grid view","ग्रिड व्यू","ગ્રિડ વ્યૂ","ગ્રીડ વ્યુ","ગ્રીડ વ્યૂ"},
        new[]{"List view","सूची","लिस्ट व्यू","યાદી","લિસ્ટ વ્યૂ","લિસ્ટ વ્યુ"},
        new[]{"Draft","मसौदा","ड्राफ्ट","ડ્રાફ્ટ"},
        new[]{"Search","खोज","खोजें","सर्च","શોધ","શોધો","સર્ચ"},
        new[]{"Settings","सेटिंग्स","सेटिंग","सेटिंग्स खोलो","સેટિંગ્સ","સેટિંગ"},
        new[]{"Copy","कॉपी","નકલ","કૉપી","કોપી"},
        new[]{"Paste","पेस्ट","પેસ્ટ"},new[]{"Undo","पूर्ववत","અનડુ","अंडू"},
        new[]{"Next","अगला","આગળ","નેક્સ્ટ"},new[]{"Back","वापस","પાછળ","પાછા"},
        new[]{"Refresh","रिफ्रेश","રિફ્રેશ","તાજું કરો"},new[]{"Help","मदद","મદદ"},
        new[]{"Play","चलाओ","પ્લે","प्ले"},new[]{"Pause","पॉज","पॉज़","પોઝ"},
        new[]{"Volume","आवाज","आवाज़","વોલ્યુમ","અવાજ"},
        new[]{"Brightness","चमक","બ્રાઇટનેસ","ચમક"},new[]{"Bluetooth","ब्लूटूथ","બ્લૂટૂથ"}
    };
    static readonly string[][] verbs={
        new[]{"turn on","चालू करो","चालू करें","चालू कर दो","चालू कीजिए","ऑन करो","ऑन करें","ऑन कर दो","सक्रिय करो","ચાલુ કરો","ચાલુ કર","શરૂ કરો","ઓન કરો","ચાલુ કરી દો"},
        new[]{"turn off","बंद करो","बंद करें","बंद कर दो","ऑफ करो","ऑफ़ करें","ऑफ कर दो","बंद कीजिए","બંધ કરો","બંધ કર","ઓફ કરો","બંધ કરી દો"},
        new[]{"click","पर क्लिक करें","पर क्लिक करो","क्लिक करो","क्लिक करें","दबाओ","दबाएं","दबाएँ","दबा दो","दबा दीजिए","પર ક્લિક કરો","પર ક્લિક કર","ક્લિક કરો","ક્લિક કર","દબાવો","દબાવ","દબાવી દો","દબાવી આપો","ક્લિક","क्लिक"},
        new[]{"select","चुनो","चुनें","चुनिए","सिलेक्ट करो","પસંદ કરો","પસંદ કર","સિલેક્ટ કરો"},
        new[]{"show","कहाँ है","कहां है","दिखाओ","दिखाएँ","दिखाएं","दिखाइए","दिखा दो","दिखा दीजिए","बताओ","किधर है","ક્યાં છે","કયા છે","બતાવો","બતાવ","બતાવી દો","બતાવી આપો","શોધી આપો"}
    };
    public static bool StopWord(string s){
        return new[]{"stop","cancel","रुको","रुक जाओ","बस","रद्द करो","रद्द करें","રોકો","અટકો","બસ","રદ કરો","સ્ટોપ","स्टॉप"}.Contains(Clean(s).ToLowerInvariant());
    }
    static string Clean(string s){return Regex.Replace(s.Normalize().Trim().TrimEnd('।','?','!','.',',','।'),@"\s+"," ").Trim();}
    static string One(string value,List<Item> rows){
        var s=Clean(value);
        s=Regex.Replace(s,@"^(?:मुझे|कृपया|मेहरबानी करके|મને|કૃપા કરીને|મહેરબાની કરીને|જરા|जरा)\s+","");
        // Change only an explicit control verb's ending. Do not strip free
        // text from a label or infer a verb from a courtesy phrase alone.
        s=Regex.Replace(s,@" (चालू|बंद|क्लिक|ऑन|ऑफ़?) (?:कर दीजिए|कर दीजिये|कर सकते हैं|कीजिए)$"," $1 करो");
        s=Regex.Replace(s,@" चुन (?:लीजिए|दीजिए|सकते हैं)$"," चुनिए");
        if(Regex.IsMatch(s,@" (?:ચાલુ|બંધ|ક્લિક|પસંદ|ઓન|ઓફ) કરી (?:આપો|દો|શકશો|શકો છો)$")){
            s=Regex.Replace(s,@"^શું તમે ","");
            s=Regex.Replace(s,@" કરી (?:આપો|દો|શકશો|શકો છો)$"," કરો");
        }
        var cmd="";
        foreach(var group in verbs){
            foreach(var v in group.Skip(1)){
                if(s.EndsWith(" "+v,StringComparison.Ordinal)){s=s.Substring(0,s.Length-v.Length).Trim();cmd=group[0];break;}
                if(s.StartsWith(v+" ",StringComparison.Ordinal)){s=s.Substring(v.Length).Trim();cmd=group[0];break;}
            }
            if(cmd!="")break;
        }
        s=Regex.Replace(s,@"\s+(?:(?:वाले )?बटन|को|બટન|ને|પર|पर)$","").Trim();
        if(!rows.Any(x=>x.Name==s)){
            // Gujarati joins its object marker to the word. Remove it only
            // when the remaining words are a known control label.
            string stem=s.EndsWith("ને",StringComparison.Ordinal)?s.Substring(0,s.Length-2).Trim():s;
            if(labels.Any(g=>g.Skip(1).Any(a=>a.Normalize()==stem)))s=stem;
            foreach(var group in labels)if(group.Skip(1).Any(a=>a.Normalize()==s)){s=group[0];break;}
        }
        return (cmd==""?"":cmd+" ")+s;
    }
    public static string Translate(string s,List<Item> rows){
        if(!Regex.IsMatch(s,@"[\u0900-\u097f\u0a80-\u0aff]"))return s;
        var parts=Regex.Split(s,@"\s+(?:और फिर|फिर|उसके बाद|અને પછી|ત્યાર બાદ|પછી|then)\s+|[\r\n]+");
        if(parts.Length>1)parts[0]=Regex.Replace(parts[0],@"^(?:पहले|પહેલાં|પહેલા) ","");
        return string.Join(" then ",parts.Select(a=>One(a,rows)));
    }
}
}

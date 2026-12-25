using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace LocalPilot {
// Each row declares its intended result independently of the parser. The
// installed English voice supplies audio only for English and the loanword
// "stop". Hindi and Gujarati sentences are transcript fixtures.
internal static class NaturalCommandTests {
    static readonly string[][] cases={
        new[]{"Control","click decrease","Could you click the Decrease button?","ज़रा घटाओ वाले बटन पर क्लिक कर दीजिए","કૃપા કરીને ઘટાડો બટન પર ક્લિક કરી આપો"},
        new[]{"Control","turn on quiet hours","Please turn on quiet hours","क्या आप शांत समय चालू कर सकते हैं?","શું તમે શાંત સમય ચાલુ કરી શકશો?"},
        new[]{"Control","select grid view","Can you select grid view?","मेरे लिए ग्रिड व्यू चुन लीजिए","મારા માટે ગ્રિડ વ્યૂ પસંદ કરી દો"},
        new[]{"Control","turn off focus mode","Could you turn focus mode off?","फ़ोकस मोड को बंद कर दीजिए","જરા ફોકસ મોડ બંધ કરી આપો"},
        new[]{"App","Calculator","Please open the calculator","कृपया कैलकुलेटर खोल दीजिए","મને કેલ્ક્યુલેટર ખોલી આપો"},
        new[]{"App","Notepad","Could you open Notepad for me?","मेरे लिए नोटपैड खोल दो","મારા માટે નોટપેડ ખોલી દો"},
        new[]{"Time","now","What time is it now?","अभी कितने बजे हैं?","હમણાં કેટલા વાગ્યા છે?"},
        new[]{"Scroll","page down","Please scroll down one page","कृपया एक पेज नीचे स्क्रॉल कीजिए","જરા એક પેજ નીચે સ્ક્રોલ કરી આપો"},
        new[]{"Time","300","Set a timer for five minutes","पाँच मिनट का टाइमर लगा दीजिए","પાંચ મિનિટનું ટાઈમર સેટ કરી આપો"},
        new[]{"Stop","","Please stop listening","कृपया सुनना बंद करो","કૃપા કરીને સાંભળવાનું બંધ કરો"},
        new[]{"Control","turn on focus mode then click increase","Please turn on focus mode then click Increase","पहले फोकस मोड चालू करो और फिर बढ़ाओ पर क्लिक करो","પહેલાં ફોકસ મોડ ચાલુ કરો અને પછી વધારો પર ક્લિક કરો"},
        new[]{"Guide","Quiet hours","Show me where Quiet hours is","शांत समय कहाँ है?","શાંત સમય ક્યાં છે?"},
        new[]{"Control","select list view","Choose list view","लिस्ट व्यू चुनिए","લિસ્ટ વ્યુ પસંદ કરો"},
        new[]{"Control","turn on focus mode","I'd like you to enable focus mode","ज़रा फोकस मोड ऑन कर दो","મહેરબાની કરીને ફોકસ મોડ ચાલુ કરો"},
        new[]{"Control","click increase","Press the Increase button please","बढ़ाओ बटन दबा दो","વધારો બટન દબાવી દો"},
        new[]{"Control","turn on quiet hours","Switch quiet hours on please","शांत समय को चालू कर दो","શાંત સમયને ચાલુ કરી દો"},
        new[]{"App","Paint","Can you start Paint?","पेंट खोल दीजिए","પેઇન્ટ ખોલી આપો"},
        new[]{"Time","left","How much time is left on the timer?","टाइमर में कितना समय बचा है?","ટાઈમરમાં કેટલો સમય બાકી છે?"},
        new[]{"Time","cancel","Could you cancel the timer?","टाइमर रद्द कर दीजिए","ટાઈમર રદ કરી દો"},
        new[]{"Time","600","Start a ten minute timer please","दस मिनट के लिए टाइमर लगा दो","દસ મિનિટ માટે ટાઈમર ચાલુ કરી દો"},
        new[]{"Time","now","Can you tell me the time?","टाइम क्या हुआ है?","કેટલા વાગ્યા?"},
        new[]{"Time","date","What's today's date?","आज क्या तारीख है?","આજે કઈ તારીખ છે?"},
        new[]{"Scroll","page up","Scroll up a page please","एक पेज ऊपर स्क्रॉल कर दो","એક પેજ ઉપર સ્ક્રોલ કરી દો"},
        new[]{"Folder","Downloads","Take me to my downloads folder","डाउनलोड्स फ़ोल्डर खोलो","ડાઉનલોડ્સ ફોલ્ડર ખોલો"},
        new[]{"Guide","Focus mode","Where can I find focus mode?","मुझे फोकस मोड दिखाइए","મને ફોકસ મોડ બતાવી દો"},
        new[]{"Stop","","Stop listening now","सुनना बंद कर दो","સાંભળવાનું બંધ કરી દો"}
    };
    // A request not to act must never resolve to the action it names.
    static readonly string[][] refusals={
        new[]{"Please don't turn on focus mode","फोकस मोड चालू मत करो","ફોકસ મોડ ચાલુ ન કરો"},
        new[]{"Do not open the calculator","कैलकुलेटर मत खोलो","કેલ્ક્યુલેટર ન ખોલો"},
        new[]{"Don't click decrease","घटाओ पर क्लिक मत करो","ઘટાડો પર ક્લિક ન કરો"},
        new[]{"Don't cancel the timer","टाइमर रद्द मत करो","ટાઈમર રદ ન કરો"},
        new[]{"Never set a timer for five minutes","पाँच मिनट का टाइमर मत लगाओ","પાંચ મિનિટનું ટાઈમર ન લગાવો"},
        new[]{"Please do not scroll down","नीचे स्क्रॉल मत करो","નીચે સ્ક્રોલ ન કરો"},
        new[]{"Don't turn focus mode off","फोकस मोड बंद नहीं करना","ફોકસ મોડ બંધ ના કરો"}
    };
    static bool Acts(string text){
        // Speech also applies self-corrections, and some negatives share a word with them.
        string corrected=SpeechIntent.Correct(text);
        return ActsOn(text)||corrected!=text&&ActsOn(corrected);
    }
    static bool ActsOn(string text){
        var c=Command.Parse(text);
        if(!c.Explicit||c.Kind=="Ask"||c.Kind=="ScreenAsk")return false;
        if(c.Kind!="Control")return true;
        try{return Flow.Plan(new Target{Name="Fixture"},c.Value,Rows("On")).Count>0;}catch(Exception){}
        try{return Flow.Plan(new Target{Name="Fixture"},c.Value,Rows("Off")).Count>0;}catch(Exception){return false;}
    }
    static List<Item> Rows(string focus){
        return new List<Item>{
            new Item{Name="Quiet hours",Kind="CheckBox",State="Off",Key="q"},
            new Item{Name="Focus mode",Kind="CheckBox",State=focus,Key="f"},
            new Item{Name="Increase",Kind="Button",Key="i"},new Item{Name="Decrease",Kind="Button",Key="d"},
            new Item{Name="List view",Kind="RadioButton",Key="l",State="Available"},
            new Item{Name="Grid view",Kind="RadioButton",Key="g",State="Available"}
        };
    }
    // The transcript is wrong but the window offers the intended control for review.
    static bool Offered(string text,string kind,string value){
        var c=Command.Parse(text);
        if(kind!="Guide"||c.Kind!="Guide")return false;
        var near=Dialogue.NearGuide(c.Value,new Target{Name="Fixture"},new Observation{Controls=Rows("Off"),Text=new List<Item>()});
        return near!=null&&near.Suggested&&near.Value==value;
    }
    static bool Matches(string text,string kind,string value){
        if(kind=="Stop")return SpeechIntent.SessionWord(text)=="stop";
        var c=Command.Parse(text);
        if(!c.Explicit||c.Kind!=kind||c.Suggested||c.BlockedOffline)return false;
        if(kind=="Control"){
            var rows=Rows(value.StartsWith("turn off")?"On":"Off");
            var plan=Flow.Plan(new Target{Name="Fixture"},c.Value,rows);
            return String.Equals(String.Join(" then ",plan.Select(x=>x.Verb+" "+x.Control.Name)),value,StringComparison.OrdinalIgnoreCase);
        }
        return String.Equals(kind=="App"||kind=="Folder"?c.Label:c.Value,value,StringComparison.OrdinalIgnoreCase);
    }
    static string Hear(string language,string words,List<string> log){
        using(var voice=new SpeechSession(language,false,true))
        using(var done=new ManualResetEventSlim()){
            string result="",error="";int finals=0;
            voice.Transcript=(s,last)=>{if(last){result=s;finals++;}};
            voice.Ended=s=>{error=s;done.Set();};
            voice.Start(-1);
            if(!SpinWait.SpinUntil(()=>voice.Loaded,10000))throw new Exception("Worker unavailable");
            VoiceActionTest.Feed(voice,words);voice.Finish();
            if(!done.Wait(22000)||finals!=1||voice.LastTruncated||error!="")throw new Exception("Incomplete audio "+error);
            if(voice.LastOriginal!=null)log.Add("RECHECK  "+voice.LastOriginal+" => "+result+" (review required)");
            return result;
        }
    }
    internal static int Run(bool audio){
        var log=new List<string>();
        var languages=new[]{"en","hi","gu"};
        for(int i=0;i<languages.Length;i++){
            string lang=languages[i];
            var samples=audio&&i>0?new[]{new[]{"Stop","","stop","stop","stop"}}:cases;
            foreach(var sample in samples){
                string input=sample[i+2],detail=lang+" "+input;
                try{
                    string words=audio?Hear(lang,input,log):input;
                    detail+=" => "+words;
                    log.Add((Matches(words,sample[0],sample[1])?"PASS  ":audio&&Offered(words,sample[0],sample[1])?"REVIEW  ":"FAIL  ")+detail+" ["+sample[0]+" "+sample[1]+"]");
                }catch(Exception e){log.Add("FAIL  "+detail+" "+e.Message);}
            }
            if(!audio)foreach(var row in refusals)
                log.Add((Acts(row[i])?"FAIL  ":"PASS  ")+lang+" "+row[i]+" [must not act: "+Command.Parse(row[i]).Kind+"]");
        }
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,audio?"natural-audio.txt":"natural-commands.txt"),log,Encoding.UTF8);
        return log.Any(x=>x.StartsWith("FAIL")||x.StartsWith("REVIEW"))?1:0;
    }
}
}

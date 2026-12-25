using System;

namespace LocalPilot {
internal static class NaturalSpeechTests {
    static void Check(bool ok,string phrase){
        if(!ok)throw new Exception("Natural speech routing failed for "+phrase);
    }
    static void Search(string phrase,string kind,string label,string terms){
        var c=Command.Parse(phrase);
        string prefix=label=="YouTube"?"https://www.youtube.com/results?search_query=":"https://www.google.com/search?q=";
        Check(c.Kind==kind&&c.Label==label&&c.Value==prefix+Uri.EscapeDataString(terms)&&Shell.NeedsReview(c),phrase);
    }
    internal static void Run(){
        foreach(var phrase in new[]{"Hey LocalPilot, could you please open up the calculator app for me?",
                "कृपया कैलकुलेटर को खोल दीजिए","કેલક્યુલેટર ખોલી દો","calculator open karo"}){
            var c=Command.Parse(phrase);
            Check(c.Kind=="App"&&c.Label=="Calculator",phrase);
        }
        foreach(var phrase in new[]{"pull up Windows NotePad, please","मुझे नोट पैड खोल दो","મારા માટે નોટપેડ ઓપન કરો"}){
            var c=Command.Parse(phrase);
            Check(c.Kind=="App"&&c.Label=="Notepad",phrase);
        }
        Check(Command.Parse("please open my downloads folder").Kind=="Folder","folder");
        Check(Command.Parse("maximize my active window please").Value=="1|","active window");
        Check(Command.Parse("bring Notepad to the front").Value=="3|notepad","switch window");
        Check(NaturalSpeech.Normalize("open the Google Crome browser")=="open Chrome","ASR spelling");
        Search("search on YouTube for Tea & Coffee","Web","YouTube","Tea & Coffee");
        Search("look for Jazz on Google Chrome","Browser","Chrome","Jazz");
        Search("open edge and then search about Windows","Browser","Edge","Windows");
        Search("गूगल पे मौसम सर्च कर दो","Web","Google","मौसम");
        Search("યુટ્યુબ પર ગુજરાતી ગીતો શોધી આપો","Web","YouTube","ગુજરાતી ગીતો");
        Search("chrome par weather search karo","Browser","Chrome","weather");
        Search("search on Google for no actually open calculator","Web","Google","no actually open calculator");
        foreach(var s in new[]{"search youtube for","search on google","open edge and search for","search in chrome"})
            Check(!Command.Parse(s).Explicit,s);
        Check(Command.Parse("take a note open up my calculator please").Value=="open up my calculator please","literal note");
        Check(Command.Parse("find file invoice on Google").Kind=="Files","file stays local");
        foreach(var s in new[]{"please do not open notepad","open the calculator and delete files","launch arbitrary.exe",
                "open https://invalid.example","never open Chrome","કેલક્યુલેટર ન ખોલો","नोटपैड मत खोलो"})
            Check(!Command.Parse(s).Explicit,s);
    }
}
}

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace LocalPilot {
// A single local countdown. No scheduled operating-system tasks or background service.
internal static class TimeAgent {
    internal const int Limit=24*60*60;
    const string Amount=@"(?<number>[\p{L}\p{M}\d]+(?:[ -][a-z]+)?)[ -]?(?<unit>seconds?|secs?|minutes?|mins?|hours?|hrs?|सेकंड|सेकेंड|मिनट|घंटा|घंटे|સેકન્ડ|સેકંડ|મિનિટ|કલાક)";
    static readonly Regex Duration=new Regex(
        @"^(?:(?:(?:set|start) (?:a |the )?)?timer (?:for )?"+Amount+
        @"|(?:(?:set|start) (?:a |the )?)?"+Amount+@" timer"+
        @"|"+Amount+@"(?: का| के लिए| નું|નું| માટે| નો|નો)? (?:टाइमर|ટાઇમર|ટાઈમર)(?: लगाओ| लगा दो| लगा दीजिए| सेट कर दीजिए| सेट करो| शुरू करो| चालू करो| शुरू कर दो| चालू कर दो| સેટ કરો| સેટ કરી આપો| સેટ કરી દો| શરૂ કરો| ચાલુ કરો| શરૂ કરી દો| ચાલુ કરી દો| લગાવી દો| લગાવો)?)$");
    static readonly string[] Numbers={
        "","one एक એક","two दो બે","three तीन ત્રણ","four चार ચાર","five पाँच पांच પાંચ",
        "six छह छः છ","seven सात સાત","eight आठ આઠ","nine नौ નવ","ten दस દસ",
        "eleven ग्यारह અગિયાર","twelve बारह બાર","thirteen","fourteen","fifteen पंद्रह पन्द्रह પંદર",
        "sixteen","seventeen","eighteen","nineteen","twenty बीस વીસ","thirty तीस ત્રીસ",
        "forty चालीस ચાલીસ","fifty पचास પચાસ","sixty साठ સાઠ"
    };
    static int Number(string raw){
        string value=Regex.Replace(raw,@"[०-९૦-૯]",m=>Char.GetNumericValue(m.Value,0).ToString(CultureInfo.InvariantCulture));
        int n;
        if(int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n))return n;
        var parts=value.Split(' ','-');
        int index=Array.FindIndex(Numbers,z=>(" "+z+" ").Contains(" "+parts[0]+" "));
        if(index<1)return 0;
        int first=index<=20?index:(index-18)*10;
        if(parts.Length==1)return first;
        int units=Array.FindIndex(Numbers,z=>z.StartsWith(parts[1]+" ",StringComparison.Ordinal));
        return index>=20&&units>=1&&units<=9?first+units:0;
    }
    internal static Command Parse(string text){
        string s=Dialogue.Clean(text).ToLowerInvariant().Replace('’','\'');
        if(Regex.IsMatch(s,@"^(?:what time is it(?: now)?|what(?:'s| is) the (?:current )?time|(?:tell me )?(?:the )?(?:current |local )?time(?: now)?|(?:अभी )?कितने (?:बजे|बज रहे) हैं|(?:अभी )?(?:समय|टाइम) क्या (?:हुआ|हो रहा) है|समय बताओ|(?:હમણાં )?કેટલા વાગ્યા(?: છે)?|સમય બતાવો)$"))
            return new Command("Time","now","Local time");
        if(Regex.IsMatch(s,@"^(?:(?:what(?:'s| is) )?(?:today'?s date|the date(?: today)?)|what day is it(?: today)?|date|आज की तारीख(?: क्या है)?|आज (?:क्या|कौन सी) तारीख है|आज कौन सा दिन है|આજની તારીખ(?: શું છે)?|આજે (?:કઈ|શું) તારીખ છે|આજે કયો દિવસ છે)$"))
            return new Command("Time","date","Today's date");
        if(Regex.IsMatch(s,@"^(?:how (?:much time|long) (?:is )?(?:left|remaining)(?: on (?:my |the )?timer)?|(?:timer status|time left|time remaining)|(?:टाइमर (?:में|पर) )?कितना (?:समय|टाइम) (?:बचा|बाकी) है|(?:(?:ટાઇમર|ટાઈમર) ?(?:માં|પર) )?કેટલો સમય બાકી છે)$"))
            return new Command("Time","left","Check timer");
        if(Regex.IsMatch(s,@"^(?:(?:cancel|stop) (?:the |my )?timer|टाइमर (?:(?:बंद|रद्द) (?:करो|कर दो|कर दीजिए)|रोको|रोक दो)|(?:ટાઇમર|ટાઈમર) (?:(?:બંધ|રદ) (?:કરો|કરી દો|કરી આપો)|રોકો|રોકી દો))$"))
            return new Command("Time","cancel","Cancel timer");
        var m=Duration.Match(s);
        if(!m.Success&&!Regex.IsMatch(s,@"^(?:(?:set|start) (?:a |the )?)?timer(?: |$)|^(?:start|set) .* timer$"))return null;
        if(m.Success){
            string unit=m.Groups["unit"].Value;
            int scale=Regex.IsMatch(unit,"^(?:h|घ|ક)")?3600:Regex.IsMatch(unit,"^(?:m|म|મ)")?60:1;
            int n=Number(m.Groups["number"].Value);
            if(n>0&&n<=Limit/scale)return new Command("Time",(n*scale).ToString(CultureInfo.InvariantCulture),"Start timer");
        }
        return new Command("Time","invalid","Check duration");
    }
    internal static string Display(int seconds){
        return String.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60);
    }
    internal static void Tests(){
        Action<string,string> expect=(request,value)=>{
            var c=Parse(request);
            if(value==null?c!=null:c==null||c.Kind!="Time"||c.Value!=value)throw new Exception("Timer parsing failed for "+request);
        };
        expect("Set a timer for 5 minutes","300");expect("start a 30 second timer","30");
        expect("start a twenty-five minute timer","1500");expect("set a timer for fifty seconds","50");
        expect("पाँच मिनट का टाइमर लगाओ","300");expect("૩૦ સેકન્ડનું ટાઈમર સેટ કરો","30");
        expect("how much time is left?","left");expect("cancel timer","cancel");
        expect("What time is it?","now");expect("today's date","date");
        expect("set a timer for 0 seconds","invalid");expect("set a timer for 25 hours","invalid");
        expect("timer for 2147483647 minutes","invalid");expect("timer for 5 minutes and send mail","invalid");
        expect("search for timer",null);expect("do not cancel timer",null);
        if(Display(Limit)!="24:00:00"||Display(65)!="00:01:05")throw new Exception("Timer display failed.");
    }
}

internal sealed partial class Shell {
    // Elapsed time is monotonic. A delayed dispatcher tick cannot extend the timer.
    readonly Stopwatch elapsedClock=new Stopwatch();
    DispatcherTimer countdown;
    int timerLength;
    bool timerDone;
    int SecondsLeft(){return Math.Max(0,(int)Math.Ceiling(timerLength-elapsedClock.Elapsed.TotalSeconds));}
    string TimerSuffix(){
        return countdown!=null?"   ·   Timer "+TimeAgent.Display(SecondsLeft()):timerDone?"   ·   Timer finished":"";
    }
    void CancelClock(){
        if(countdown!=null){countdown.Stop();countdown.Tick-=ClockTick;countdown=null;}
        elapsedClock.Reset();timerLength=0;timerDone=false;
    }
    void ClockTick(object sender,EventArgs args){
        if(closing||countdown==null||sender!=countdown)return;
        if(SecondsLeft()>0){Footer();return;}
        CancelClock();timerDone=true;
        // Never replace a review, interrupt typing or steal focus from another app.
        if(!busy&&!review&&!dispatching&&!settingUp&&!reading&&!paused&&(mic==null||!mic.Speaking))
            Report("Timer finished","Time is up.");
        else Footer();
    }
    void RunTime(Command c){
        switch(c.Value){
            case "now":Report("Local time",DateTime.Now.ToString("T"));return;
            case "date":Report("Today's date",DateTime.Now.ToString("D"));return;
            case "left":
                Report("Timer",countdown!=null?TimeAgent.Display(SecondsLeft())+" left.":timerDone?"Time is up.":"No timer is running.");
                return;
            case "cancel":
                bool running=countdown!=null;
                CancelClock();Report("Timer",running?"Timer cancelled.":"No timer is running.");return;
        }
        int seconds;
        if(!int.TryParse(c.Value,NumberStyles.None,CultureInfo.InvariantCulture,out seconds)||seconds<1||seconds>TimeAgent.Limit){
            Report("Check duration","Use one duration from 1 second to 24 hours. Try “set a timer for five minutes”.");return;
        }
        if(countdown!=null){
            Report("Timer already running",TimeAgent.Display(SecondsLeft())+" left. Say “cancel timer” before starting another.");return;
        }
        timerDone=false;timerLength=seconds;
        countdown=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        countdown.Tick+=ClockTick;elapsedClock.Restart();countdown.Start();
        Report("Timer started",TimeAgent.Display(seconds)+" · Keep LocalPilot open. Stop cancels the timer.");
    }
}
}

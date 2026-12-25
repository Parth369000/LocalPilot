using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
namespace LocalPilot {
internal static class DialogueTests {
    internal static void Run(Action<bool,string> check){
        check(Dialogue.Fragment("you.")&&Dialogue.Fragment("um")&&!Dialogue.Fragment("you tube")&&!Dialogue.Fragment("stop"),"Single noise fragments do not replace a command");
        check(SpeechIntent.SessionWord("Hey LocalPilot, please stop")=="stop"&&SpeechIntent.SessionWord("search for stop")=="","Addressed stop and literal search");
        check(SpeechIntent.SessionWord("stopp listening")=="stop"&&SpeechIntent.SessionWord("search for stopp listening")==""&&SpeechIntent.SessionWord("stop timer")=="","Stop with repeated consonants stays scoped");
        check(Shell.NeedsReview(Command.Parse("open notdee padd"))&&Command.Parse("open notdee padd").Label=="Notepad"&&
            !Shell.NeedsReview(Command.Parse("open notepad")),"No automatic execution of a phonetic app name");
        foreach(string s in new[]{"what is selected?","What can you see on my screen","which options are checked","स्क्रीन पढ़ो","સ્ક્રીન વાંચો"})
            check(Command.Parse(s).Kind=="ScreenAsk","Window question "+s);
        check(Command.Parse("What is a compiler?").Kind=="Ask","Direct local question");
        check(Command.Parse("turn Focus mode on").Value=="turn on Focus mode","Natural toggle word order");
        check(Command.Parse("tap on the Increase button").Value=="click Increase","Tap a named button");
        check(Command.Parse("search for").Missing=="google"&&Command.Parse("open").Missing=="app","Collect missing request details");
        var q=Dialogue.Continue("google","search for","tea & coffee",null);
        check(Shell.CorrectSearch(q,"green tea & milk")=="https://www.google.com/search?q=green%20tea%20%26%20milk","Review can correct the query without changing its host");
        check(Shell.CorrectSearch(Dialogue.Query("youtube","green teeth"),"green tea")=="https://www.youtube.com/results?search_query=green%20tea","Literal search edit stays on YouTube");
        check(q!=null&&q.Value.EndsWith("=tea%20%26%20coffee")&&Shell.NeedsReview(q),"Two-turn search is encoded and reviewed");
        check(Dialogue.Continue("google","search for","open calculator",null)==null,"New instruction supersedes question");
        check(Dialogue.Continue("youtube","search youtube for","how to cook rice",null).Value.EndsWith("=how%20to%20cook%20rice"),"Question as a search topic");
        check(Dialogue.Continue("app","open","Notepad",null).Suggested&&Shell.NeedsReview(Dialogue.Continue("app","open","Notepad",null)),"Follow-up launch requires review");
        check(Dialogue.Continue("app","open","cmd.exe",null)==null&&Dialogue.Continue("google","search","stop",null)==null,"No arbitrary app or Stop as a slot");
        check(Dialogue.Continue("intent","cats","search that",null).Value.EndsWith("=cats")&&Dialogue.Continue("intent","cats","ask offline",null).Kind=="Ask","Use the previous utterance as data");
        var t=new Target{Name="Fixture"};
        var field=Command.Parse("type Hello team into the Draft field");
        check(field.Kind=="Field"&&field.FieldName=="Draft"&&field.Value=="Hello team","Literal direct draft");
        check(SpeechIntent.Correct("fill Draft field with no actually open calculator")=="fill Draft field with no actually open calculator","Field content cannot trigger correction");
        bool blockedField=false;
        try{DirectField.Select(t,new Observation{Controls=new List<Item>{new Item{Kind="Edit",Name="Password"}}},"Password");}catch{blockedField=true;}
        check(blockedField,"Sensitive field rejected");
        foreach(string term in new[]{"भेजें","મોકલો","भुगतान","पासवर्ड","ચુકવણી","Approve"})
            check(Desk.Block(t,new Item{Name=term,Kind="Button"},"click")!="","Sensitive control blocked in all three languages");
        var a=new Item{Name="Increase",Key="inc",Kind="Button",Area=new Rectangle(10,20,150,30),State=""};
        var f=new Observation{Controls=new List<Item>{a,new Item{Name="Send",Kind="Button"},new Item{Name="Shared",Kind="Button"},new Item{Name="Shared",Kind="Button"}},Text=new List<Item>()};
        var choices=Dialogue.Choices("make the number larger",t,f);
        var controls=new List<Item>{new Item{Name="Display",Kind="TabItem",State="Available"}};
        check(AdaptiveSteps.CanReveal(t,AdaptiveSteps.Split("select Display then turn on Night light"),controls),"Allow stepwise review for a control revealed by a tab");
        foreach(string blocked in new[]{"select Display then click Submit","select Display then select Display","click Increase then turn on Night light","turn on absent then select Display"})
            check(!AdaptiveSteps.CanReveal(t,AdaptiveSteps.Split(blocked),controls),"Do not degrade review for "+blocked);
        check(AdaptiveSteps.PracticeWords("turn on Focus mode then click Increase")&&!AdaptiveSteps.PracticeWords("turn on Focus mode then click Confirm"),"Isolate voice workflows to practice names");
        check(choices.Count(c=>c.Expected!=null)==1&&choices[0].Expected==a&&choices[0].Suggested,"Local planner excludes ambiguous and blocked controls");
        check(Dialogue.Pick("1",choices)==choices[0]&&Dialogue.Pick("01",choices)==null&&Dialogue.Pick("-1",choices)==null&&Dialogue.Pick("1 open calculator",choices)==null&&Dialogue.Pick("0",choices)==null,"Only an exact in-range model index is usable");
        check(Dialogue.Choices("delete my files",t,f).Count==0&&Dialogue.Choices("don't open Calculator",t,f).Count==0,"Risky or negated tasks skip suggestions");
        f.Visual=true;f.Text.Add(new Item{Name="Delete",Area=a.Area,Kind="Text"});
        check(!Dialogue.Choices("make it bigger",t,f).Any(x=>x.Expected!=null),"Contradictory pixels disqualify a control");
    }
    internal static int Planner(){
        var log=new List<string>();int failures=0;
        try{
            var options=Dialogue.Choices("number",null,null);
            foreach(var example in new[]{"I need an app for arithmetic","I would like a place to edit plain text","Let me draw a picture"}){
                var guess=Intelligence.Suggest(example,options,CancellationToken.None);
                string expected=example.Contains("arithmetic")?"Calculator":example.Contains("draw")?"Paint":"Notepad";
                bool ok=guess!=null&&guess.Suggested&&Shell.NeedsReview(guess)&&guess.Label==expected;
                log.Add((ok?"PASS ":"FAIL ")+expected+" suggestion, received "+(guess==null?"no match":guess.Label));
                if(!ok)failures++;
            }
            var t=new Target{Name="Fixture"};
            var f=new Observation{Controls=new List<Item>{new Item{Kind="Button",Key="i",Name="Increase"},new Item{Kind="Button",Key="d",Name="Decrease"}},Text=new List<Item>()};
            var controls=Dialogue.Choices("make the number larger",t,f);
            var pick=Intelligence.Suggest("make the number larger",controls,CancellationToken.None);
            bool grounded=pick!=null&&pick.Expected==f.Controls[0]&&pick.Bound==t&&pick.Suggested;
            log.Add((grounded?"PASS ":"FAIL ")+"Bound Increase suggestion, received "+(pick==null?"no match":pick.Label));
            if(!grounded)failures++;
        }catch(Exception ex){log.Add("FAIL "+ex.Message);failures++;}
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"planner-tests.txt"),log);
        return failures==0?0:1;
    }
}
}

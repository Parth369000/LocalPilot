using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
internal static class UpgradeTests {
    static bool Refused(Action work){
        try{work();return false;}catch(Exception){return true;}
    }
    static Item Row(string name,string kind,string state,int top){
        return new Item{Name=name,Kind=kind,Key=name,State=state,Area=new Rectangle(10,top,140,24)};
    }
    static Observation Frame(params Item[] items){
        return new Observation{Controls=new List<Item>(items),Text=new List<Item>()};
    }
    internal static void Run(Action<bool,string> check){
        check(Command.Parse("search for jazz").OnlineDestination&&
            Command.Parse("open Chrome and search for jazz").OnlineDestination&&
            Command.Parse("open Gmail").OnlineDestination&&new Command("App","app","Edge").OnlineDestination&&
            !Command.Parse("find file jazz on Google").OnlineDestination&&!Command.Parse("open calculator").OnlineDestination,
            "Offline boundary distinguishes local requests from sites, browser searches and launches");
        if(Command.LocalOnly)check(!Dialogue.Choices("browser",null,null).Exists(c=>c.OnlineDestination)&&
            Command.Parse("search for tea").BlockedOffline&&Command.Parse("search for").BlockedOffline&&Command.Parse("open Google").BlockedOffline&&
            Command.Parse("search for jazz in Chrome").BlockedOffline&&!Command.Parse("find file tea").BlockedOffline,
            "Offline build blocks online destinations and excludes browser suggestions");
        check(LocalReasoning.Solve("What is 17 times 6? Give only the number.")=="102"&&
            LocalReasoning.Solve("calculate (12 - 2) * 3 + 9 / 2")=="34.5"&&
            LocalReasoning.Solve("two plus three times four")=="14","Arithmetic precedence, brackets and spoken numbers");
        check(LocalReasoning.Solve("I have 3 boxes of 4 pens. I give away 5 pens. How many pens remain? Give only the number.")=="7"&&
            LocalReasoning.Solve("We bought five packs of ten cards. We sold 12 cards. We add 3 cards. How many cards are left?")=="41",
            "Multiple inventory changes with matching units");
        check(LocalReasoning.Solve("I have 3 boxes of 4 pens. I use 5 apples. How many pens remain?")==null&&
            LocalReasoning.Solve("What is 1/0?").Contains("undefined")&&LocalReasoning.Solve("5+2 and launch Paint")==null,
            "Incompatible units, zero division and trailing instructions");
        check(Command.Parse("Think through a difficult question").Kind=="Ask"&&Command.Parse("calculate 6 times 9").Kind=="Ask"&&
            Command.Parse("take a note think through 6 times 9").Kind=="Note","Reasoning is read only and respects literal notes");
        check(Intelligence.FinalAnswer("internal</think>\nanswer",true)=="answer"&&Refused(()=>Intelligence.FinalAnswer("unfinished",true)),
            "Only a completed answer can reach the editor");
        check(Refused(()=>Intelligence.Ask("2+2",null,new CancellationToken(true))),"Stop also cancels local calculations");
        check(SpeechSession.ResolveDirection("scraw down","scroll down")=="scroll down"&&
            SpeechSession.ResolveDirection("scraw down","scroll up")=="scraw down"&&
            SpeechSession.ResolveDirection("search down","scroll down")=="search down"&&
            SpeechSession.ResolveDirection("open notepad","scroll down")=="open notepad",
            "Second audio pass cannot change direction or replace a recognized command");
        var on=Row("Focus mode","CheckBox","On",10);
        var off=Row("Quiet hours","CheckBox","Off",50);
        var inc=Row("Increase","Button","",90);
        var tab=Row("Overview","TabItem","Selected",130);
        var screen=Frame(on,off,inc,tab);
        Func<string,string> ask=q=>ScreenAnswers.Answer(q,screen);
        check(Command.Parse("How many buttons are visible?").Kind=="ScreenAsk"&&
            ask("How many buttons are visible?")=="1 in this scan."&&ask("List the checkboxes").Contains("Quiet hours"),
            "Count and list only the requested control type");
        check(ask("what is checked?").Contains("Focus mode")&&!ask("what is checked?").Contains("Overview")&&
            ask("what is selected?").Contains("Overview")&&ask("which checkboxes are off?").Contains("Quiet hours")&&
            ask("is Focus mode on?").Contains("On"),"Separate checked, off and selected states");
        check(ask("which button is below Quiet hours?").StartsWith("Increase")&&
            Command.Parse("what is below Quiet hours").Kind=="ScreenAsk","Spatial questions use geometry without an action");
        check(ask("describe this window briefly").Contains("Increase")&&ask("is Unknown on?").Contains("could not"),
            "Summaries and missing controls stay grounded");
        screen.Text.Add(Row("Remove","Text","",90));
        check(!ask("describe this window").Contains("Remove"),"OCR ignored without a visual grant");
        screen.Visual=true;
        check(!ask("list buttons").Contains("Increase")&&ask("list buttons").Contains("Conflicting")&&
            ask("what is below Quiet hours").Contains("Several"),"Contradictory OCR cannot confirm a control");
        screen.Controls.Add(Row("Focus mode","CheckBox","Off",180));
        check(ask("is Focus mode on?").Contains("unique"),"Duplicate names cannot answer a specific state");
        check(Observation.Stable(Frame(on).Controls,Frame(on).Controls)&&
            !Observation.Stable(Frame(on).Controls,Frame(Row("Focus mode","CheckBox","Off",10)).Controls)&&
            !Observation.Stable(Frame(on).Controls,Frame(Row("Focus mode","CheckBox","On",11)).Controls),
            "State and geometry are checked across the OCR interval");

        var t=new Target{Name="Fixture"};
        var options=Frame(off,Row("Decrease","Button","",160),Row("Grid view","RadioButton","Available",200));
        foreach(string phrase in new[]{"turn on quiet tows","clink decrease","select great view"}){
            var near=Dialogue.NearControl(phrase,Dialogue.Choices(phrase,t,options));
            var expected=phrase.StartsWith("turn")?off:options.Controls[phrase.StartsWith("clink")?1:2];
            check(near!=null&&near.Bound==t&&near.Expected==expected&&near.Suggested&&near.Original==phrase,
                "Offer only a reviewed, bound suggestion for "+phrase);
        }
        var ambiguous=Frame(off,Row("Quiet town","CheckBox","Off",150));
        check(Dialogue.NearControl("turn on quiet tows",Dialogue.Choices("turn on quiet tows",t,ambiguous))==null&&
            Dialogue.NearControl("turn off quiet tows",Dialogue.Choices("turn off quiet tows",t,options))==null,
            "No spelling choice between labels or across opposite verbs");
        var guide=Dialogue.NearGuide("quiet towers",t,options);
        check(guide!=null&&guide.Kind=="Guide"&&guide.Suggested&&guide.Bound==t&&guide.Expected==off&&guide.Original=="quiet towers",
            "A close spoken label offers one bound control to highlight");
        check(Dialogue.NearGuide("quiet towers",t,ambiguous)==null&&
            Dialogue.NearGuide("quiet towers",t,Frame(off,Row("Quiet towers","CheckBox","Off",150)))==null&&
            Dialogue.NearGuide("quiet flowers",t,options)==null&&Dialogue.NearGuide("quiet hours",t,options)==null&&
            Dialogue.NearGuide("quiet towers",null,options)==null,
            "No highlight suggestion for exact, ambiguous, distant or unselected labels");
        var ordered=Command.Parse("First, turn on Quiet hours, then please turn off Focus mode, and finally click Increase");
        var plan=Flow.Plan(t,ordered.Value,Frame(on,off,inc).Controls);
        check(ordered.Kind=="Control"&&plan.Count==3&&plan[0].Control==off&&plan[1].Control==on&&plan[2].Control==inc,
            "Ordered natural instructions bind to exact controls");
        var start=Frame(on,off,inc);
        var afterFirst=Frame(on,Row("Quiet hours","CheckBox","On",50),inc);
        PlanChecks.ValidatePlan(plan,1,afterFirst,start);
        check(Refused(()=>PlanChecks.ValidatePlan(plan,1,Frame(on,off,inc),start))&&
            Refused(()=>PlanChecks.ValidatePlan(plan,0,Frame(on,off),start)),
            "Reverted effects and vanished later controls stop the whole reviewed plan");
        check(Refused(()=>Flow.Plan(t,"first turn on Quiet hours, then click Send",Frame(off,Row("Send","Button","",90)).Controls))&&
            Refused(()=>Flow.Plan(t,"first click Increase, then turn on Quiet hours",Frame(off,inc).Controls)),
            "Ordered instructions cannot bypass blocking or click ordering");
        var initial=Frame(on);
        var queue=new Queue<Observation>(new[]{Frame(on),Frame(on),Frame(on,off)});
        Func<int,CancellationToken,Task<Observation>> read=(ms,ct)=>Task.FromResult(queue.Dequeue());
        var seen=AdaptiveSteps.WaitForControl(off.Name,initial,read,CancellationToken.None).GetAwaiter().GetResult();
        check(seen.Controls.Count==2&&queue.Count==0,"Allow a delayed newly revealed control after two fresh scans");
        queue.Enqueue(Frame(off,off));queue.Enqueue(Frame(off));
        check(Refused(()=>AdaptiveSteps.WaitForControl(off.Name,initial,read,CancellationToken.None).GetAwaiter().GetResult())&&queue.Count==1,
            "Ambiguous controls stop immediately without a retry");
        check(Refused(()=>AdaptiveSteps.WaitForControl(off.Name,initial,read,new CancellationToken(true)).GetAwaiter().GetResult())&&queue.Count==1,
            "Stop prevents a pending reveal scan");
        queue.Clear();queue.Enqueue(Frame());queue.Enqueue(Frame(on));
        check(Refused(()=>AdaptiveSteps.WaitForControl(on.Name,initial,read,CancellationToken.None).GetAwaiter().GetResult())&&queue.Count==1,
            "An initially visible target cannot disappear and regain approval");
    }
}
}

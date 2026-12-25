using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace LocalPilot {
// Real local speech worker, synthetic audio, detached controls and scripted
// readbacks. The test has no window handles, dispatch or approval callback.
internal static class VoicePlanTests {
    static Observation Frame(bool focus,int count){
        var rows=new List<Item>();
        Action<string,string,string> add=(name,kind,state)=>rows.Add(new Item{
            Name=name,Kind=kind,Key="mock-"+name,State=state,Area=new Rectangle(10,10+40*rows.Count,140,30)});
        add("Focus mode","CheckBox",focus?"On":"Off");
        add("Quiet hours","CheckBox","Off");
        add("Grid view","RadioButton","Available");
        add("List view","RadioButton","Selected");
        add("Increase","Button","");
        add("Decrease","Button","");
        add("Send","Button","");
        return new Observation{Controls=rows,Text=new List<Item>(),Counter=count};
    }
    internal static int Run(){
        var log=new List<string>();
        Action<bool,string> check=(ok,label)=>{if(!ok)throw new Exception(label);log.Add("PASS  "+label);};
        try{
            var t=new Target{Name="Fixture"};
            var initial=Frame(false,0);
            string[] lines={"turn on focus mode then click increase","click decrease","turn on quiet hours","select grid view","what is checked","stop"};
            using(var voice=new SpeechSession("en",true,true))
            using(var final=new AutoResetEvent(false))
            using(var ended=new ManualResetEventSlim()){
                string received="",error="";
                int finals=0;
                voice.Transcript=(words,last)=>{if(last){received=words;Interlocked.Increment(ref finals);final.Set();}};
                voice.Ended=reason=>{error=reason;ended.Set();};
                voice.Start(-1);
                if(!SpinWait.SpinUntil(()=>voice.Loaded,10000))throw new Exception("Worker unavailable");
                for(int i=0;i<lines.Length;i++){
                    VoiceActionTest.Feed(voice,lines[i]);
                    if(!final.WaitOne(15000)||voice.LastTruncated||finals!=i+1)throw new Exception("Expected one complete phrase");
                    log.Add("HEARD  "+lines[i]+" => "+received);
                    var c=Command.Parse(received);
                    if(i==0){
                        var plan=ControlAgent.Plan(t,c.Value,initial.Controls);
                        check(c.Kind=="Control"&&plan.Count==2&&plan[0].Control.Name=="Focus mode"&&plan[1].Control.Name=="Increase","Spoken workflow resolved in order");
                        PlanChecks.ValidatePlan(plan,0,initial,initial);
                        var toggled=Frame(true,0);
                        check(PlanChecks.Verify(plan[0],initial,toggled,true).StartsWith("Verified"),"Mock checkbox change verified");
                        PlanChecks.ValidatePlan(plan,1,toggled,initial);
                        check(PlanChecks.Verify(plan[1],toggled,Frame(true,1),true).Contains("0 → 1"),"Mock counter delta verified");
                    }else if(i<=3){
                        var expected=Command.Parse(lines[i]);
                        if(c.Kind=="Control"&&c.Value==expected.Value){
                            check(ControlAgent.Plan(t,c.Value,initial.Controls).Count==1,"Exact control plan, no dispatch");
                            continue;
                        }
                        var choices=Dialogue.Choices(received,t,initial);
                        if(c.Kind=="Control"){
                            var r=Request.Parse(c.Value);
                            check(!initial.Controls.Any(x=>x.Name.Equals(r.Label,StringComparison.OrdinalIgnoreCase)),"No exact label silently replaced");
                            choices.RemoveAll(x=>!x.Value.StartsWith(r.Verb+" ",StringComparison.OrdinalIgnoreCase));
                        }else check(c.Kind=="Help"&&c.Missing=="intent","Unrecognized command stays pending");
                        var guess=Dialogue.NearControl(received,choices);
                        check(guess!=null&&guess.Suggested&&guess.Expected!=null&&guess.Bound==t&&guess.Original==received&&
                            guess.Value.Equals(expected.Value,StringComparison.OrdinalIgnoreCase),"Review suggestion only for "+lines[i]);
                    }else if(i==4){
                        check(c.Kind=="ScreenAsk"&&ScreenAnswers.Answer(c.Value,Frame(true,1)).Contains("Focus mode"),"Spoken question answered from changed fixture state");
                    }else check(SpeechIntent.SessionWord(received)=="stop","Spoken Stop recognized");
                }
                voice.Finish();
                check(ended.Wait(5000)&&error==""&&finals==lines.Length,"One complete transcript per phrase in one continuous session");
            }
            return 0;
        }catch(Exception e){log.Add("FAIL  "+e.Message);return 1;}
        finally{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-plan-tests.txt"),log);}
    }
}
}

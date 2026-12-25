using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace LocalPilot {
// No desktop access or actual delays. Each scripted frame is acquired only
// when the same verification loop used by the foreground workflow asks for it.
internal static class ReadbackTests {
    static void Check(bool ok,string message){
        if(!ok)throw new Exception("Readback test failed · "+message);
    }
    static Item Row(string name,string kind,string state){
        return new Item{Key="fixture-"+name,Name=name,Kind=kind,State=state,Area=new Rectangle(20,20,160,45)};
    }
    static Observation Frame(Item row,int? count=null){
        return new Observation{Controls=new List<Item>{row},Text=new List<Item>(),Counter=count};
    }
    static Observation Focus(string state){
        return Frame(Row("Focus mode","CheckBox",state));
    }
    static string Read(Step step,Observation before,bool practice,Queue<Observation> frames){
        return PlanChecks.WaitForEffect(step,before,practice,(delay,token)=>{
            token.ThrowIfCancellationRequested();
            Check(frames.Count!=0,"unexpected additional observation");
            return Task.FromResult(frames.Dequeue());
        },CancellationToken.None).GetAwaiter().GetResult();
    }
    static void Refused(Step step,Observation before,Observation bad,string reason){
        var frames=new Queue<Observation>(new[]{bad,Focus("On")});
        bool refused=false;
        try{Read(step,before,true,frames);}catch(Exception){refused=true;}
        Check(refused&&frames.Count==1,reason);
    }
    internal static void Run(){
        var before=Focus("Off");
        var toggle=new Step{Verb="turn on",Control=before.Controls[0]};
        var frames=new Queue<Observation>(new[]{Focus("Off"),Focus("On"),Focus("Off")});
        Check(Read(toggle,before,true,frames).StartsWith("Verified")&&frames.Count==1,"stop reading as soon as toggle changes");
        frames=new Queue<Observation>(new[]{Focus("Off"),Focus("Off"),Focus("Off"),Focus("On")});
        bool timedOut=false;
        try{Read(toggle,before,true,frames);}catch(Exception e){timedOut=e.Message.Contains("unverified");}
        Check(timedOut&&frames.Count==1,"bounded readback never continues indefinitely");
        Refused(toggle,before,before,"no reuse of the pre-action frame");
        Refused(toggle,before,Focus("Indeterminate"),"unknown checkbox state");
        var replaced=Focus("On");replaced.Controls[0].Key="other-control";
        Refused(toggle,before,replaced,"same name, new identity");
        var moved=Focus("On");moved.Controls[0].Area=new Rectangle(30,20,160,45);
        Refused(toggle,before,moved,"control changed position");
        var duplicate=Focus("On");duplicate.Controls.Add(Row("FOCUS MODE","CheckBox","On"));
        Refused(toggle,before,duplicate,"ambiguous label");
        var visual=Focus("Off");visual.Visual=true;
        visual.Text.Add(Row("Focus mode","Text",""));
        Refused(toggle,visual,Focus("On"),"screen permission changed");
        var wrong=Focus("On");wrong.Visual=true;
        Refused(toggle,visual,wrong,"corroborating visual label lost");
        wrong.Text.Add(Row("Other","Text",""));
        Refused(toggle,visual,wrong,"OCR conflict");

        var radio=Row("Grid view","RadioButton","Available");
        var select=new Step{Verb="select",Control=radio};
        frames=new Queue<Observation>(new[]{Frame(radio),Frame(Row("Grid view","RadioButton","Selected"))});
        Check(Read(select,Frame(radio),false,frames).StartsWith("Verified"),"delayed selection");
        var button=Row("Increase","Button","");
        var click=new Step{Verb="click",Control=button};
        frames=new Queue<Observation>(new[]{Frame(button,2),Frame(button,2),Frame(button,3)});
        Check(Read(click,Frame(button,2),true,frames).Contains("2 → 3"),"delayed practice counter");
        Refused(click,Frame(button,2),Frame(button,4),"counter jumped by two");
        Refused(click,Frame(button,2),Frame(button),"counter missing");
        frames=new Queue<Observation>(new[]{Frame(button,3),Frame(button,4)});
        Check(Read(click,Frame(button,2),false,frames).Contains("unverified")&&frames.Count==1,
              "generic button invocation never claims a successful outcome");

        using(var stop=new CancellationTokenSource()){
            int reads=0;
            Func<int,CancellationToken,Task<Observation>> read=(delay,token)=>{
                reads++;stop.Cancel();return Task.FromResult(Focus("On"));
            };
            for(int i=0;i<2;i++){
                bool cancelled=false;
                try{PlanChecks.WaitForEffect(toggle,before,true,read,stop.Token).GetAwaiter().GetResult();}
                catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&reads==1,"Stop invalidates an in-flight result and prevents a new read");
            }
        }
    }
}
}

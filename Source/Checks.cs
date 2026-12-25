using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Speech.Recognition;
using System.Speech.Synthesis;
namespace LocalPilot {
internal static class Checks {
    public static int Run(){
        var logs=new List<string>();
        var sw=Stopwatch.StartNew();int fail=0;
        Action<string,Func<bool>> test=(label,f)=>{
            sw.Restart();try{if(!f())throw new Exception("unexpected result");logs.Add("PASS   "+label+"   "+sw.ElapsedMilliseconds+" ms");}
            catch(Exception ex){logs.Add("FAIL   "+label+"   "+ex.Message);fail++;}
        };
        var ct=CancellationToken.None;
        var items=new[]{"Increase","Decrease","Focus mode","Quiet hours","Draft"}.Select((a,i)=>new Item{Kind=i<2?"Button":i<4?"CheckBox":"Edit",Name=a,State=i==2?"On":i==3?"Off":"",Key="demo-"+i}).ToList();
        test("Semantic selection",()=>Intelligence.Match("make the number larger",items,ct)==0);
        test("Decline unrelated phrase",()=>Intelligence.Match("watermelon smoothie",items,ct)<0);
        test("Ambiguous labels",()=>Intelligence.Match("Quiet hours",new List<Item>{items[3],items[3]},ct)==-2);
        test("Cancellation",()=>{try{Intelligence.Match("Focus mode",items,new CancellationToken(true));return false;}catch(OperationCanceledException){return true;}});
        test("Offline answer",()=>{var s=Intelligence.Ask("Which checkbox is On?",items,ct);logs.Add("REPLY  "+s);return s.ToLowerInvariant().Contains("focus");});
        test("Abort an active offline answer",()=>{
            using(var c=new CancellationTokenSource(180)){
                try{Intelligence.Ask("Explain all the controls in detail.",items,c.Token);return false;}
                catch{return c.IsCancellationRequested;}
            }
        });
        test("Deliberate local answer",()=>{
            var answer=Intelligence.Ask("Think through which is larger, 4 or 8? Give only the number.",null,ct);
            logs.Add("REPLY  "+answer);return answer.Trim().TrimEnd('.')=="8";
        });
        var target=new Target{Name="Example"};
        test("Read-only model cannot supply a verb",()=>{try{Flow.Plan(target,"Focus mode",items);return false;}catch{return true;}});
        test("Speech-friendly workflow",()=>Flow.Plan(target,"Could you disable focus mode and enable quiet hours then press Increase",items).Count==3);
        test("Coordinated checkboxes",()=>Flow.Plan(target,"turn on Focus mode and Quiet hours",items.Select(x=>new Item{Name=x.Name,Key=x.Key,Kind=x.Kind,State="Off"}).ToList()).Count==2);
        test("Stop on unsupported command",()=>{try{Flow.Plan(target,"Write a system command",items);return false;}catch{return true;}});
        test("Refuse more than six steps",()=>{try{Flow.Plan(target,string.Join(" then ",Enumerable.Repeat("click Increase",7)),items);return false;}catch{return true;}});
        test("Do not act on OCR",()=>{try{Flow.Plan(target,"click Increase",new List<Item>{new Item{Name="Increase",Kind="Text"}});return false;}catch{return true;}});
        test("English recognizer with synthetic audio",()=>{
            var r=SpeechRecognitionEngine.InstalledRecognizers().First(a=>a.Culture.TwoLetterISOLanguageName=="en");
            using(var wav=new MemoryStream())using(var voice=new SpeechSynthesizer())using(var e=new SpeechRecognitionEngine(r)){
                voice.SetOutputToWaveStream(wav);voice.Speak("turn on focus mode");voice.SetOutputToNull();
                wav.Position=0;e.SetInputToWaveStream(wav);
                var b=new GrammarBuilder{Culture=r.Culture};b.Append(new Choices("turn on focus mode","turn off quiet hours","click increase"));
                e.LoadGrammar(new Grammar(b));var heard=e.Recognize();return heard!=null&&heard.Text=="turn on focus mode";
            }
        });
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"offline-tests.txt"),logs);
        return fail==0?0:1;
    }
}
}

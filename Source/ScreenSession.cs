using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace LocalPilot {
internal sealed partial class Shell {
    readonly Stopwatch screenAge=new Stopwatch();
    readonly DispatcherTimer screenTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
    Target visualTarget;
    Window screenFlag;
    TextBlock flagText;
    ContextMenu picker;
    static bool Same(Target a,Target b){
        return a!=null&&b!=null&&a.H==b.H&&a.Pid==b.Pid&&a.Birth==b.Birth&&a.Title==b.Title&&a.Name==b.Name;
    }
    void ShowFlag(string text){
        if(screenFlag==null){
            var box=new StackPanel{Orientation=Orientation.Horizontal};
            flagText=new TextBlock{Foreground=Paint("White"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,10,0),MaxWidth=320,TextTrimming=TextTrimming.CharacterEllipsis};
            var stop=new Button{Style=(Style)w.FindResource(typeof(Button)),Content="Stop",Background=Paint("#FFCEBF"),Margin=new Thickness(0,5,6,5)};
            stop.Click+=(s,e)=>Stop();
            box.Children.Add(flagText);box.Children.Add(stop);
            screenFlag=new Window{Content=box,Title="LocalPilot screen access",Background=Paint("#133A41"),Height=48,Width=412,Left=Math.Max(0,SystemParameters.WorkArea.Right-430),Top=Math.Max(0,SystemParameters.WorkArea.Bottom-72),WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowActivated=false,ShowInTaskbar=false};
            screenFlag.Closed+=(s,e)=>{if(s==screenFlag){screenFlag=null;Stop();}};
            screenFlag.Show();
        }
        flagText.Text=text;
    }
    void HideFlag(){
        var old=screenFlag;screenFlag=null;if(old!=null)old.Close();
    }
    void RevokeScreen(){
        screenTimer.Stop();screenAge.Reset();visualTarget=null;
        B("Visual").Content="Screen off";B("Visual").Background=Paint("#DBEEE4");
        HideFlag();ClearContext();
    }
    void ScreenTick(){
        if(visualTarget==null)return;
        try{
            Desk.Check(visualTarget);
            int remain=60-(int)screenAge.Elapsed.TotalSeconds;
            if(remain<=0)throw new Exception("Permission expired.");
            B("Visual").Content="Screen "+remain+"s";
            ShowFlag("●  "+(reading?"Reading":"Screen allowed")+" · "+remain+"s · "+visualTarget.Name);
        }catch(Exception e){Stop();Status("Screen session ended",e.Message);}
    }
    void ToggleScreen(){
        if(visualTarget!=null||reading||live.IsChecked==true){Stop();return;}
        if(!registered){Status("Screen off","Global Stop is unavailable. Close other instances.");return;}
        if(target==null){Status("Select one window","Choose the window, then click Screen off again to allow local OCR.");Picker();return;}
        var t=target;watch.IsChecked=false;int v=Reset();
        if(!Approve("Allow snapshots of this window for 60 seconds?\n\n"+t.Name+"  /  "+t.Title+
            "\n\nFind, Ask, guidance and workflows may read the full window on demand, including before and after a step. Windows OCR runs locally. No images are saved. Avoid private content. Stop revokes access.","Allow screen text","Allow for 60s")||v!=rev)return;
        visualTarget=t;screenAge.Restart();screenTimer.Start();B("Visual").Background=Paint("#FFDBC9");
        Status("Screen text allowed","Only "+t.Name+" for 60 seconds. Stop ends access.");ScreenTick();
    }
    // Use a fresh snapshot for every question and every verification, never a cached OCR list.
    async Task<Observation> Observe(Target t,int v,CancellationToken ct,bool explicitFrame=false){
        if(v!=rev)throw new OperationCanceledException();
        ct.ThrowIfCancellationRequested();
        bool scoped=visualTarget!=null;
        if(scoped&&(!Same(t,visualTarget)||screenAge.Elapsed.TotalSeconds>=60))
            throw new Exception("Screen permission no longer covers this window. Select it again.");
        bool pixels=explicitFrame||scoped;
        if(pixels){
            if(!registered)throw new Exception("Screen capture needs global Stop.");
            reading=true;Footer();ShowFlag("●  Reading screen · "+t.Name);
        }
        try{
            var frame=await Task.Run(()=>Observation.Take(t,pixels,ct),ct);
            ct.ThrowIfCancellationRequested();
            if(v!=rev)throw new OperationCanceledException();
            if(scoped&&(!Same(t,visualTarget)||screenAge.Elapsed.TotalSeconds>=60))
                throw new Exception("Screen permission expired. Observation discarded.");
            return frame;
        }finally{
            if(v==rev&&pixels){
                reading=false;
                if(visualTarget!=null)ScreenTick();
                else if(live.IsChecked==true)ShowFlag("●  Live text · "+t.Name);
                else HideFlag();
                Footer();
            }
        }
    }
    static string Evidence(Observation frame,Item item){
        return frame.Visual?Grounding.Check(item,frame.Text):"off";
    }
    static string EvidenceSummary(Observation f){
        if(!f.Visual)return f.Controls.Count+" accessible controls · screen off";
        return f.Controls.Count+" controls · "+f.Text.Count+" OCR lines · "+f.Controls.Count(a=>Evidence(f,a)=="confirmed")+" matches";
    }
    internal static Command ScreenQuestion(string text){
        var match=Regex.Match(text,@"^(?:ask (?:this |the )?(?:window|screen)|about this window|स्क्रीन से पूछो|સ્ક્રીનને પૂછો)[: ]+(.+)$",RegexOptions.IgnoreCase);
        if(match.Success)return new Command("ScreenAsk",match.Groups[1].Value,"Ask window");
        if(Regex.IsMatch(text,@"^(?:what(?:'s| is) on (?:my |the |this )?screen|describe (?:the |this )?(?:window|screen)|स्क्रीन पर क्या है|સ્ક્રીન પર શું છે)[?।.]*$",RegexOptions.IgnoreCase))return new Command("ScreenAsk","Describe this window briefly.","Ask window");
        return null;
    }
    async Task AnswerWindow(Target t,string question,int v,CancellationToken ct){
        if(t==null)throw new Exception("Choose the window to describe first.");
        Report("Observing "+t.Name,"Reading controls"+(visualTarget!=null?" and permitted screen text.":". Screen text is off."));
        var frame=await Observe(t,v,ct);
        var info=Grounding.Describe(frame.Controls,frame.Visual?frame.Text:null);
        string summary=EvidenceSummary(frame);
        Report("Thinking locally",summary);
        string answer;
        if(Regex.IsMatch(question,@"^(?:which|what).*(?:\bon|checked|selected)\??$",RegexOptions.IgnoreCase)){
            var known=frame.Controls.Where(a=>a.Kind=="CheckBox"||a.Kind=="RadioButton"||a.Kind=="TabItem").ToList();
            var active=known.Where(a=>(a.State=="On"||a.State=="Selected")&&Evidence(frame,a)!="conflict").Select(a=>a.Name).ToList();
            answer=active.Count>0?"On or selected in this scan — "+String.Join(", ",active):"No checked or selected controls were confirmed in this scan.";
            if(known.Any(a=>Evidence(frame,a)=="conflict"))answer+=" Some visual labels disagreed. Check those controls manually.";
        }else{
            // Prioritize relevant labels, never turn model output into a plan.
            var words=Regex.Split(question.ToLowerInvariant(),@"[^\p{L}\p{N}\p{M}]+").Where(a=>a.Length>=3).Distinct().Take(16).ToArray();
            info=info.OrderByDescending(x=>words.Count(a=>x.Name.IndexOf(a,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            answer=await Task.Run(()=>Intelligence.Ask(question,info,ct),ct);
        }
        ct.ThrowIfCancellationRequested();if(rev!=v)return;Desk.Check(t);
        Report("Window snapshot",answer);
        if(mic==null)ShowAnswer(summary+"\n\n"+answer);
        else{
            var cards=C<StackPanel>("Cards");cards.Children.Clear();L("QuickTitle").Text="Window snapshot";
            cards.Children.Add(new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,Foreground=Paint("#106D60"),Margin=new Thickness(6)});
            cards.Children.Add(new TextBlock{Text=answer,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)});
            Card("Back to commands","Clear answer",Examples);
        }
    }
}
}

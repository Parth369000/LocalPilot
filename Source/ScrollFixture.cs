using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
namespace LocalPilot {
internal static class ScrollFixture {
    const string title="LocalPilot disposable scroll test";
    internal static int Show(){
        var app=new Application();
        var panel=new StackPanel();
        for(int i=0;i<80;i++)panel.Children.Add(new TextBlock{Text="Practice row "+i,Height=30});
        var viewer=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Visible};
        return app.Run(new Window{Title=title,Width=400,Height=360,Content=viewer});
    }
    internal static int Run(){
        var log=new List<string>();
        Process proc=null;
        try{
            proc=Process.Start(Assembly.GetExecutingAssembly().Location,"--scroll-fixture");
            proc.WaitForInputIdle(6000);
            Target t=null;
            for(int i=0;i<50&&t==null;i++){
                Thread.Sleep(100);t=Desk.Windows().SingleOrDefault(w=>w.Pid==proc.Id&&w.Title==title);
            }
            if(t==null)throw new Exception("Scroll fixture did not open");
            Desk.SetForegroundWindow(t.H);Thread.Sleep(250);
            if(Desk.GetForegroundWindow()!=t.H)throw new Exception("Scroll fixture needs focus");
            uint stamp=Executor.Stamp();
            Func<string,ScrollAgent.Snapshot,ScrollAgent.Snapshot> call=(s,expected)=>
                ScrollAgent.Request(t,s,expected,stamp,DateTime.UtcNow.AddSeconds(5).Ticks,CancellationToken.None);
            var initial=call("page down",null);
            var after=call("page down",initial);
            if(initial.Position>=after.Position)throw new Exception("Expected forward movement");
            log.Add("PASS  Scroll down one page, verified direction");
            bool stale=false;
            try{call("page down",initial);}catch(Exception e){stale=e.Message.Contains("position changed");}
            if(!stale||call("up",null).Position!=after.Position)throw new Exception("Stale scroll was not refused");
            log.Add("PASS  Old position refused without a second scroll");
            if(call("up",after).Position>=after.Position)throw new Exception("Expected backward movement");
            log.Add("PASS  Scroll up and verify");
            return 0;
        }catch(Exception e){log.Add("FAIL  "+e.Message);return 1;}
        finally{
            if(proc!=null){if(!proc.HasExited)proc.CloseMainWindow();proc.Dispose();}
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"scroll-tests.txt"),log);
        }
    }
}
}

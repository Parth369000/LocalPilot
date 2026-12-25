using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Speech.Recognition;
using System.Diagnostics;
namespace LocalPilot{
internal sealed partial class Shell{
    void ShowAnswer(string text){
        if(bar){BarAnswerCard(text);return;}
        var pane=new StackPanel{Margin=new Thickness(25)};
        var d=new Window{Owner=w,Title="LocalPilot  /  Offline answer",Background=Paint("#F3F5F4"),Width=510,SizeToContent=SizeToContent.Height,
           ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=w.FontFamily,Content=pane};
        pane.Children.Add(new TextBlock{Text="Offline answer",Foreground=Paint("#123D44"),FontSize=24,FontWeight=FontWeights.SemiBold});
        pane.Children.Add(new TextBlock{Text=(Thinker.Available?"QWEN3.5  ·  READ ONLY":"QWEN3  ·  READ ONLY"),Foreground=Paint("#106D60"),FontSize=12,Margin=new Thickness(0,3,0,16)});
        var body=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Text=text,FontSize=16,BorderThickness=new Thickness(0),
            Padding=new Thickness(14),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Min(300,SystemParameters.WorkArea.Height*.43),Foreground=Paint("#10343F")};
        pane.Children.Add(body);
        pane.Children.Add(new TextBlock{Text=mode=="Direct"?"Offline model. Check important details independently.":"Based on the control list or last text scan. Check the answer against the window before using it.",TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new Thickness(0,14,0,18),Foreground=Paint("#45666B")});
        var done=new Button{Content="Done",Style=(Style)w.FindResource(typeof(Button)),IsCancel=true,Background=Paint("#106D60"),Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Right,MinWidth=112};
        done.Click+=(s,e)=>d.Close();pane.Children.Add(done);d.ShowDialog();
    }
}
}

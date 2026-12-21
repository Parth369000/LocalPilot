using System;
using System.Windows.Forms;
using System.Drawing;
using System.Speech.Recognition;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;

namespace LocalPilot {
internal class Ring:Form{
    public Ring(Rectangle area){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        BackColor=Color.FromArgb(240,122,38);StartPosition=FormStartPosition.Manual;
        area.Inflate(5,5);Bounds=area;
        Region r=new Region(ClientRectangle);r.Exclude(Rectangle.Inflate(ClientRectangle,-4,-4));Region=r;
        var timer=new System.Windows.Forms.Timer{Interval=2300};
        timer.Tick+=(s,e)=>{timer.Stop();timer.Dispose();Close();};timer.Start();
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000020;return p;}}
}
}

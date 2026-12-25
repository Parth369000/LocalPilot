using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LocalPilot {
// What to draw: one note with an arrow for the step to do now, and small numbers for the steps after it.
internal sealed class Scene {
    internal Rectangle Screen,Bar;
    internal readonly List<Rectangle> Controls=new List<Rectangle>(); // everything the note should rather not hide
    internal readonly List<Rectangle> Later=new List<Rectangle>();
    internal readonly List<int> LaterNumbers=new List<int>();
    internal Rectangle Now;internal int Number=1;
    internal string Title="",Sub="";internal float Scale=1;
}
// A picture on top of the screen. Clicks and keys go straight through it to the app underneath, and it never takes focus.
internal sealed class Sketch:Form {
    [StructLayout(LayoutKind.Sequential)] struct P{public int X,Y;public P(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend{public byte Op,Flags,Alpha,Format;}
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr screen,ref P at,ref P size,IntPtr from,ref P zero,int key,ref Blend blend,int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    static readonly Color Ink=Color.FromArgb(26,35,40),Accent=Color.FromArgb(217,83,14),Soft=Color.FromArgb(74,91,98);

    internal Sketch(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(0,0,1,1);Text="LocalPilot notes";
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    // Layered, see-through to the mouse, never active, not in Alt+Tab, always on top.
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x080800A8;return p;}}

    internal void Draw(Scene s){
        Rectangle at;
        using(var b=Render(s,out at)){
            IntPtr screen=GetDC(IntPtr.Zero),dc=CreateCompatibleDC(screen),picture=IntPtr.Zero,old=IntPtr.Zero;
            try{
                picture=b.GetHbitmap(Color.FromArgb(0));old=SelectObject(dc,picture);
                var to=new P(at.X,at.Y);var size=new P(at.Width,at.Height);var zero=new P(0,0);
                var blend=new Blend{Op=0,Alpha=255,Format=1};
                if(!UpdateLayeredWindow(Handle,screen,ref to,ref size,dc,ref zero,0,ref blend,2))throw new Exception("Windows did not allow notes on the screen.");
            }finally{
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(picture!=IntPtr.Zero)DeleteObject(picture);
                DeleteDC(dc);ReleaseDC(IntPtr.Zero,screen);
            }
        }
    }
    static int Px(Scene s,double v){return Math.Max(1,(int)Math.Round(v*s.Scale));}
    static long Overlap(Rectangle a,Rectangle b){a.Intersect(b);return a.Width<=0||a.Height<=0?0:(long)a.Width*a.Height;}
    static Point Edge(Rectangle r,Point to){
        return new Point(Math.Max(r.Left,Math.Min(r.Right,to.X)),Math.Max(r.Top,Math.Min(r.Bottom,to.Y)));
    }
    static Point Mid(Rectangle r){return new Point(r.Left+r.Width/2,r.Top+r.Height/2);}
    // Finds the place for the note: on screen, off the marked control, and off other controls when there is room.
    internal static Rectangle Place(Scene s,Size note){
        var keep=Rectangle.Inflate(s.Now,Px(s,16),Px(s,16));var c=Mid(s.Now);
        var best=Rectangle.Empty;double low=double.MaxValue;
        foreach(int gap in new[]{46,90,150,230,330}){
            int g=Px(s,gap);
            int right=s.Now.Right+g,left=s.Now.Left-g-note.Width,over=s.Now.Top-g-note.Height,under=s.Now.Bottom+g,midX=c.X-note.Width/2,midY=c.Y-note.Height/2;
            foreach(var p in new[]{new Point(right,midY),new Point(left,midY),new Point(midX,under),new Point(midX,over),
                new Point(right,over),new Point(right,under),new Point(left,over),new Point(left,under)}){
                // Slide along the screen edge instead of giving up.
                var r=new Rectangle(new Point(Math.Max(s.Screen.Left+4,Math.Min(s.Screen.Right-4-note.Width,p.X)),Math.Max(s.Screen.Top+4,Math.Min(s.Screen.Bottom-4-note.Height,p.Y))),note);
                if(r.IntersectsWith(keep))continue;
                var a=Edge(r,c);double cost=Math.Sqrt(Math.Pow(a.X-c.X,2)+Math.Pow(a.Y-c.Y,2))/s.Scale;
                if(!s.Bar.IsEmpty&&Overlap(r,s.Bar)>0)cost+=9000;
                foreach(var x in s.Later)if(Overlap(r,x)>0)cost+=4000;
                foreach(var x in s.Controls)cost+=Math.Min(700,Overlap(r,x)/(12.0*s.Scale*s.Scale));
                if(cost<low){low=cost;best=r;}
            }
        }
        if(best.IsEmpty){
            // The control fills the screen. The corner of it is the least bad place.
            best=new Rectangle(new Point(Math.Max(s.Screen.Left+4,s.Screen.Right-note.Width-Px(s,24)),s.Screen.Top+Px(s,24)),note);
        }
        return best;
    }
    static GraphicsPath Round(RectangleF r,float d){
        var p=new GraphicsPath();d=Math.Max(1,Math.Min(d,Math.Min(r.Width,r.Height)));
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    static void Badge(Graphics g,Scene s,Point c,int number,bool now){
        float d=now?30*s.Scale:24*s.Scale;var r=new RectangleF(c.X-d/2,c.Y-d/2,d,d);
        using(var fill=new SolidBrush(now?Accent:Soft))using(var edge=new Pen(Color.White,2*s.Scale)){g.FillEllipse(fill,r);g.DrawEllipse(edge,r);}
        using(var f=new Font("Segoe UI",(now?15:12)*s.Scale,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var mid=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip})
            g.DrawString(number.ToString(),f,Brushes.White,new RectangleF(r.X-20,r.Y+.5f*s.Scale,r.Width+40,r.Height),mid);
    }
    internal static Bitmap Render(Scene s,out Rectangle at){Rectangle note;return Render(s,out at,out note);}
    internal static Bitmap Render(Scene s,out Rectangle at,out Rectangle note){
        using(var title=new Font("Segoe UI",17*s.Scale,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var sub=new Font("Segoe UI",14*s.Scale,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var plain=new StringFormat()){
            int pad=Px(s,13),lead=Px(s,41),wide=Px(s,270);Size a,b;
            using(var probe=new Bitmap(1,1))using(var g=Graphics.FromImage(probe)){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                a=Size.Ceiling(g.MeasureString(s.Title,title,wide,plain));b=s.Sub==""?Size.Empty:Size.Ceiling(g.MeasureString(s.Sub,sub,wide,plain));
            }
            int text=Math.Max(a.Width,b.Width)+2;
            note=Place(s,new Size(pad+lead+text+pad,Math.Max(Px(s,34),a.Height+b.Height)+pad*2-Px(s,4)));
            var mark=Rectangle.Inflate(s.Now,Px(s,2),Px(s,2));
            // Only as large as the drawing itself, so the rest of the screen is not covered at all.
            at=Rectangle.Union(note,mark);foreach(var r in s.Later)at=Rectangle.Union(at,r);
            at=Rectangle.Intersect(Rectangle.Inflate(at,Px(s,26),Px(s,26)),s.Screen);
            var picture=new Bitmap(Math.Max(1,at.Width),Math.Max(1,at.Height),PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(picture)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.TranslateTransform(-at.X,-at.Y);
                for(int i=0;i<s.Later.Count;i++){
                    using(var path=Round(Rectangle.Inflate(s.Later[i],Px(s,4),Px(s,4)),12*s.Scale))using(var pen=new Pen(Color.FromArgb(190,Soft),2*s.Scale){DashStyle=DashStyle.Dash})g.DrawPath(pen,path);
                }
                using(var path=Round(mark,14*s.Scale))using(var halo=new Pen(Color.FromArgb(120,Color.White),4.5f*s.Scale))using(var pen=new Pen(Accent,3*s.Scale)){g.DrawPath(halo,path);g.DrawPath(pen,path);}
                if(!note.IntersectsWith(mark))Arrow(g,s,note,mark);
                for(int i=0;i<s.Later.Count;i++)Badge(g,s,new Point(s.Later[i].Right,s.Later[i].Top),s.LaterNumbers[i],false);
                for(int i=3;i>0;i--)using(var path=Round(Rectangle.Inflate(note,Px(s,i),Px(s,i)),20*s.Scale))using(var shade=new SolidBrush(Color.FromArgb(22,0,0,0)))g.FillPath(shade,path);
                using(var path=Round(note,18*s.Scale))using(var pen=new Pen(Accent,2*s.Scale)){g.FillPath(Brushes.White,path);g.DrawPath(pen,path);}
                Badge(g,s,new Point(note.X+pad+Px(s,15),note.Y+pad+Px(s,13)),s.Number,true);
                using(var ink=new SolidBrush(Ink))using(var soft=new SolidBrush(Soft)){
                    int y=note.Y+(note.Height-a.Height-b.Height)/2;
                    g.DrawString(s.Title,title,ink,new RectangleF(note.X+pad+lead,y,wide+4,a.Height+4),plain);
                    if(s.Sub!="")g.DrawString(s.Sub,sub,soft,new RectangleF(note.X+pad+lead,y+a.Height,wide+4,b.Height+4),plain);
                }
            }
            return picture;
        }
    }
    static void Arrow(Graphics g,Scene s,Rectangle note,Rectangle mark){
        var from=Edge(note,Mid(mark));var to=Edge(mark,from);
        double dx=to.X-from.X,dy=to.Y-from.Y,len=Math.Sqrt(dx*dx+dy*dy);if(len<10*s.Scale)return;
        dx/=len;dy/=len;float stop=6*s.Scale;
        var tip=new PointF((float)(to.X-dx*stop),(float)(to.Y-dy*stop));
        double bend=Math.Min(34*s.Scale,len*.18);
        var c=new PointF((float)((from.X+tip.X)/2-dy*bend),(float)((from.Y+tip.Y)/2+dx*bend));
        double tx=tip.X-c.X,ty=tip.Y-c.Y,tl=Math.Max(1,Math.Sqrt(tx*tx+ty*ty));tx/=tl;ty/=tl;
        float h=15*s.Scale;var neck=new PointF((float)(tip.X-tx*h*.7),(float)(tip.Y-ty*h*.7));
        var head=new[]{tip,new PointF((float)(tip.X-tx*h-ty*h*.55),(float)(tip.Y-ty*h+tx*h*.55)),new PointF((float)(tip.X-tx*h+ty*h*.55),(float)(tip.Y-ty*h-tx*h*.55))};
        PointF c1=new PointF(from.X+(c.X-from.X)*2/3,from.Y+(c.Y-from.Y)*2/3),c2=new PointF(neck.X+(c.X-neck.X)*2/3,neck.Y+(c.Y-neck.Y)*2/3);
        using(var halo=new Pen(Color.FromArgb(230,Color.White),8.5f*s.Scale){StartCap=LineCap.Round,LineJoin=LineJoin.Round})using(var pen=new Pen(Accent,4*s.Scale){StartCap=LineCap.Round})
        using(var fill=new SolidBrush(Accent)){g.DrawBezier(halo,from,c1,c2,neck);using(var edge=new Pen(Color.FromArgb(230,Color.White),4.5f*s.Scale){LineJoin=LineJoin.Round})g.DrawPolygon(edge,head);g.DrawBezier(pen,from,c1,c2,neck);g.FillPolygon(fill,head);}
    }
}
}

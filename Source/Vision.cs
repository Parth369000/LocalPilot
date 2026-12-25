using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Automation;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
namespace LocalPilot {
internal static class Vision {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    static int busy;
    public static async Task<List<Item>> Read(Target t,CancellationToken ct,Action<byte[]> picture=null){
        if(Interlocked.Exchange(ref busy,1)!=0)throw new Exception("A window capture is already running.");
        try {
            Desk.Check(t);
            var r=AutomationElement.FromHandle(t.H);
            if(r.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.IsPasswordProperty,true))!=null)
              throw new Exception("Password control detected. Window reading is off.");
            var engine=OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null)throw new Exception("Install an OCR language pack in Windows language settings.");
            Desk.Bounds b;
            if(!Desk.GetWindowRect(t.H,out b))throw new Exception("Cannot read the selected window.");
            int w=b.R-b.L,h=b.B-b.T;
            if(w<10||h<10||w>5000||h>5000||w*h>11000000)throw new Exception("Resize this window before reading text.");
            int max=(int)Math.Min(1600,OcrEngine.MaxImageDimension);
            double scale=Math.Min(1.0,(double)max/Math.Max(w,h));
            int dw=(int)(w*scale),dh=(int)(h*scale);
            ct.ThrowIfCancellationRequested();
            using(var frame=new Bitmap(w,h,PixelFormat.Format32bppRgb))
            using(var small=new Bitmap(dw,dh,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(frame)){
                    ct.ThrowIfCancellationRequested();
                    var dc=g.GetHdc();
                    try{if(!PrintWindow(t.H,dc,2))throw new Exception("Window does not support capture.");}
                    finally{g.ReleaseHdc(dc);}
                }
                ct.ThrowIfCancellationRequested();
                // Only for a question or pointing request inside an active 60-second permission. Never saved.
                if(picture!=null){
                    double fit=Math.Min(1.0,1280.0/Math.Max(w,h));
                    using(var view=new Bitmap((int)(w*fit),(int)(h*fit),PixelFormat.Format24bppRgb))using(var memory=new System.IO.MemoryStream()){
                        using(var g=Graphics.FromImage(view)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(frame,0,0,view.Width,view.Height);}
                        var jpeg=ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==ImageFormat.Jpeg.Guid);
                        using(var set=new EncoderParameters(1)){set.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,90L);view.Save(memory,jpeg,set);}
                        picture(memory.ToArray());
                    }
                }
                using(var g=Graphics.FromImage(small))g.DrawImage(frame,0,0,dw,dh);
                var data=small.LockBits(new Rectangle(0,0,dw,dh),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                byte[] buffer=new byte[dw*dh*4];
                try{Marshal.Copy(data.Scan0,buffer,0,buffer.Length);}finally{small.UnlockBits(data);}
                using(var writer=new DataWriter()){
                    writer.WriteBytes(buffer);Array.Clear(buffer,0,buffer.Length);
                    using(var sb=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,dw,dh,BitmapAlphaMode.Ignore)){
                        var result=engine.RecognizeAsync(sb);
                        while(result.Status==Windows.Foundation.AsyncStatus.Started){
                            if(ct.IsCancellationRequested){result.Cancel();ct.ThrowIfCancellationRequested();}
                            await Task.Delay(25);
                        }
                        var o=result.GetResults();
                        Desk.Check(t); Desk.Bounds now;
                        if(!Desk.GetWindowRect(t.H,out now)||!b.Equals(now))throw new Exception("Window moved during capture. Read it again.");
                        var rows=new List<Item>();
                        foreach(var line in o.Lines){
                            if(line.Words.Count==0)continue;
                            var rects=line.Words.Select(a=>a.BoundingRect).ToList();
                            int x=b.L+(int)(rects.Min(a=>a.Left)/scale),y=b.T+(int)(rects.Min(a=>a.Top)/scale);
                            var area=Rectangle.FromLTRB(x,y,b.L+(int)(rects.Max(a=>a.Right)/scale),b.T+(int)(rects.Max(a=>a.Bottom)/scale));
                            rows.Add(new Item{Name=line.Text,Area=area,State="",Kind="Text",Key="ocr:"+line.Text});
                            if(rows.Count>=80)break;
                        }
                        return rows;
                    }
                }
            }
        }finally{Interlocked.Exchange(ref busy,0);}
    }
}
}

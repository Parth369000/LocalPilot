using System;
using System.Runtime.InteropServices;
namespace LocalPilot {
internal static class EndpointInfo{
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class Devices{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface Enumerator {
        void Skip();void GetDefaultAudioEndpoint(int flow,int role,out Device device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface Device {
        void Activate(ref Guid id,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface Volume {
        void Skip1();void Skip2();void Skip3();void Skip4();void Skip5();void Skip6();
        void GetMasterVolumeLevelScalar(out float value);
        void Skip8();void Skip9();void Skip10();void Skip11();void Skip12();
        void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
    internal static string Describe(int flow){
        string name=flow==1?"Default input":"Default output";
        try{
            var list=(Enumerator)new Devices();Device d;list.GetDefaultAudioEndpoint(flow,0,out d);
            var id=typeof(Volume).GUID;object o;d.Activate(ref id,23,IntPtr.Zero,out o);
            var v=(Volume)o;float level;bool muted;v.GetMasterVolumeLevelScalar(out level);v.GetMute(out muted);
            return name+" "+Math.Round(level*100)+"%"+(muted?" (muted)":"");
        }catch{return name+" level unavailable";}
    }
}
}

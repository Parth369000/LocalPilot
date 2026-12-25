using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace LocalPilot {
// The current Windows accessibility interface. The older .NET one cannot see web pages hosted inside a Windows app, such as WhatsApp.
// Only the calls that are used have names. The numbered ones keep the others in their place.
[ComImport,Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUia {
    void S0();
    void S1();
    void S2();
    IUiaElement ElementFromHandle(IntPtr h);
    IUiaElement ElementFromPoint(UiaPoint p);
    void S5();
    void S6();
    void S7();
    void S8();
    void S9();
    void S10();
    IUiaWalker ControlViewWalker();
    void S12();
    void S13();
    void S14();
    void S15();
    void S16();
    void S17();
    void S18();
    void S19();
    IUiaCondition PropertyCondition(int id,[MarshalAs(UnmanagedType.Struct)] object value);
    IUiaCondition PropertyConditionEx(int id,[MarshalAs(UnmanagedType.Struct)] object value,int flags);
    IUiaCondition AndCondition(IUiaCondition a,IUiaCondition b);
}
[ComImport,Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaElement {
    void SetFocus();
    [return:MarshalAs(UnmanagedType.SafeArray,SafeArraySubType=VarEnum.VT_I4)] int[] RuntimeId();
    IUiaElement FindFirst(int scope,IUiaCondition c);
    IUiaElements FindAll(int scope,IUiaCondition c);
    void S4();
    void S5();
    void S6();
    void S7();
    void S8();
    void S9();
    void S10();
    void S11();
    void S12();
    [return:MarshalAs(UnmanagedType.IUnknown)] object Pattern(int id);
    void S14();
    void S15();
    void S16();
    int ProcessId();
    int ControlType();
    void S19();
    [return:MarshalAs(UnmanagedType.BStr)] string Name();
    void S21();
    void S22();
    int HasKeyboardFocus();
    void S24();
    int IsEnabled();
    void S26();
    void S27();
    void S28();
    void S29();
    void S30();
    void S31();
    int IsPassword();
    void S33();
    void S34();
    int IsOffscreen();
    void S36();
    void S37();
    void S38();
    void S39();
    UiaRect Bounds();
}
[ComImport,Guid("14314595-b4bc-4055-95f2-58f2e42c9855"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaElements {
    int Length();
    IUiaElement Get(int i);
}
[ComImport,Guid("352ffba8-0973-437c-a61f-f64cafd81df9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaCondition {}
[ComImport,Guid("4042c624-389c-4afc-a630-9df854a541fc"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaWalker {
    IUiaElement Parent(IUiaElement e);
    IUiaElement FirstChild(IUiaElement e);
    void S2();
    IUiaElement NextSibling(IUiaElement e);
}
[ComImport,Guid("a94cd8b1-0844-4cd6-9d2d-640537ab39e9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaValue {
    void SetValue([MarshalAs(UnmanagedType.BStr)] string s);
    [return:MarshalAs(UnmanagedType.BStr)] string Value();
    int IsReadOnly();
}
[ComImport,Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaInvoke {
    void Invoke();
}
[ComImport,Guid("a8efa66a-0fda-421a-9194-38021f3578ea"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IUiaSelect {
    void Select();
}
[StructLayout(LayoutKind.Sequential)] internal struct UiaPoint {public int X,Y;}
[StructLayout(LayoutKind.Sequential)] internal struct UiaRect {public int L,T,R,B;}
internal static class Uia {
    internal const int Button=50000,Edit=50004,List=50008,Text=50020,DataGrid=50028,DataItem=50029;
    internal const int NameId=30005,TypeId=30003,ValueId=10002,InvokeId=10000,SelectId=10010;
    internal static IUia Start(){return (IUia)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("e22ad333-b25f-460c-83d0-0581107395c9"),true));}
    internal static string Id(IUiaElement e){return String.Join(".",e.RuntimeId());}
}
}

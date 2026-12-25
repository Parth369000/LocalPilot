using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LocalPilot {
// Wording, app names and chat choice. No window, no input, and a made-up list of apps.
internal static class ChatTests {
    static string Show(ChatTask t){
        return t==null?"none":t.OpenOnly?"open "+t.Who:(t.Ask?"ask ":"send ")+(t.Who??"?")+" | "+(t.Words??"?");
    }
    internal static void Run(Action<bool,string> check){
        var apps=new List<InstalledApps.Entry>();
        foreach(string n in new[]{"WhatsApp","WhatsApp Beta","Spotify","Zoom Workplace","Visual Studio Code","Notepad++","Claude","Microsoft Teams","Adobe Reader","Foxit Reader","Telegram Desktop","Google Drive","Google Play Games"})apps.Add(new InstalledApps.Entry{Name=n,Id="id."+InstalledApps.Letters(n)+"!App"});
        InstalledApps.Use(apps);
        try{
            var wrong=new List<string>(); // all of them are listed, then the test fails once
            foreach(var row in new[]{
                "open whatsapp and find the Krupa chat and send a hi message=send Krupa | hi",
                "Open WhatsApp and find the Krupa chat and send a hi message.=send Krupa | hi",
                "open WhatsApp, find Krupa and send hi=send Krupa | hi",
                "can you open whatsapp and send hi to Krupa=send Krupa | hi",
                "open whatsapp and then search for Krupa Patel then send her a message saying I will be late=send Krupa Patel | I will be late",
                "send hi to Krupa on WhatsApp=send Krupa | hi",
                "send a message to Krupa on WhatsApp saying call me at 5=send Krupa | call me at 5",
                "send a WhatsApp message to Krupa saying see you soon=send Krupa | see you soon",
                "send Krupa a message on WhatsApp saying good night=send Krupa | good night",
                "send Krupa a WhatsApp message saying good night=send Krupa | good night",
                "message Krupa on WhatsApp saying are you free?=send Krupa | are you free?",
                "whatsapp Krupa saying hello=send Krupa | hello",
                "in WhatsApp tell Krupa that I am on my way=send Krupa | I am on my way",
                "open what's up and send hello to Krupa please=send Krupa | hello",
                "open whatsapp and open Krupa's chat and write good morning=send Krupa | good morning",
                "open whatsapp and send \"meet at 5 and bring the plan\" to Krupa=send Krupa | meet at 5 and bring the plan",
                "open whatsapp and send what's up to Krupa=send Krupa | what's up",
                "open whatsapp and send I am going to school to Krupa=send Krupa | I am going to school",
                "open whatsapp and find the Family Group chat and send hi=send Family Group | hi",
                "whatsapp kholo aur krupa ko hi bhejo=send krupa | hi",
                "whatsapp pe krupa ko message karo ki main late hoon=send krupa | main late hoon",
                "व्हाट्सएप खोलो और कृपा को हाय भेजो=send कृपा | हाय",
                "व्हाट्सएप खोलो और कृपा की चैट खोलो और हाय का मैसेज भेजो=send कृपा | हाय",
                "વોટ્સએપ ખોલો અને કૃપાને હાય મોકલો=send કૃપા | હાય",
                "વોટ્સએપ ખોલો અને કૃપાની ચેટ શોધો અને હાય મેસેજ મોકલો=send કૃપા | હાય",
                // approved first: the message is a description, the split is a guess, or the app was not named
                "open whatsapp and send a birthday message to Krupa=ask Krupa | birthday",
                "open whatsapp and send Krupa hello there=ask Krupa | hello there",
                "send a message to Krupa saying hi=ask Krupa | hi",
                "send a message to Krupa on whatsapp I will be a bit late today=send Krupa | I will be a bit late today",
                // something is missing, so it is asked
                "open whatsapp and send a message=send ? | ?",
                "open whatsapp and send a message to Krupa=send Krupa | ?",
                "open whatsapp and message Krupa=send Krupa | ?",
                "open whatsapp and send hi=send ? | hi",
                "whatsapp kholo aur krupa ko message bhejo=send krupa | ?",
                // open only
                "open whatsapp and find Krupa=open Krupa",
                "open whatsapp and open the Krupa chat=open Krupa",
                "કંઈક=none","open whatsapp=none","whatsapp=none",
                // never a message
                "open whatsapp and do not send hi to Krupa=none","don't send hi to Krupa on whatsapp=none","in WhatsApp click New chat=none","open whatsapp and maximize it=none",
                "send the file to the printer=none","send hi to Krupa=none","how do I send a message on WhatsApp=none","take a note send hi to Krupa on WhatsApp=none","show me how to send a message in WhatsApp=none"}){
                int at=row.LastIndexOf('=');string said=row.Substring(0,at),want=row.Substring(at+1);
                var c=Command.Parse(said);string got=c.Kind=="Chat"?Show(ChatTask.Read(c.Value)):"none";
                if(got==want)check(true,"WhatsApp wording: “"+said+"”");else wrong.Add("“"+said+"” gave "+got+", not "+want);
            }
            check(wrong.Count==0,wrong.Count==0?"WhatsApp wording, all of the above":"WhatsApp wording: "+String.Join("; ",wrong));
            check(new ChatTask().Question().Contains("Who")&&new ChatTask{Who="Krupa"}.Question().Contains("to Krupa"),"Asks for what is missing");
            foreach(var row in new[]{"||Krupa, hi=send Krupa | hi","||Krupa=send Krupa | ?","||send hi to Krupa=send Krupa | hi","Krupa||I will be late, sorry=send Krupa | I will be late, sorry","Krupa||say happy new year=send Krupa | happy new year","|hi|to Krupa Patel=send Krupa Patel | hi","Krupa||never mind=none","||cancel=none"}){
                int at=row.LastIndexOf('=');var p=row.Substring(0,at).Split('|');string want=row.Substring(at+1),got=Show(new ChatTask{Who=p[0]==""?null:p[0],Words=p[1]==""?null:p[1]}.Fill(p[2]));
                check(got==want,"Answer to a question: “"+p[2]+"”"+(got==want?"":" (got "+got+")"));
            }
            check(new ChatTask{Words="hi",Ask=true}.Fill("Krupa").Ask,"An answer keeps the approval that was needed");
            Func<string,bool,string[],string> pick=(who,all,names)=>{var c=ChatTask.Choose(names,who,all);return c.Twice?"twice":c.Name!=null?(c.Sure?"= ":"~ ")+c.Name:"offer "+String.Join(",",c.Close);};
            check(pick("Krupa",false,new[]{"Asha","Krupa","Krupa Patel"})=="= Krupa","The exact chat name wins");
            check(pick("krupa",false,new[]{"Asha","Krupa ❤️"})=="= Krupa ❤️","Capitals and emoji in a chat name do not matter");
            check(pick("Krupa",false,new[]{"Asha","Krupa Patel"})=="offer Krupa Patel"&&pick("Krupa",true,new[]{"Krupa Patel"})=="~ Krupa Patel","A longer name counts only when it is the single search result");
            check(pick("Krupa",true,new[]{"Krupa Patel","Krupa Shah"})=="offer Krupa Patel,Krupa Shah","Two people with that name: the user chooses");
            check(pick("Krupa",true,new[]{"Krupa","Asha","Krupa"})=="twice","Two identical chat names: stops");
            check(pick("Krupa",true,new[]{"Krupalini","Asha"})=="offer "&&pick("Krupah",true,new[]{"Krupa","Asha"})=="offer Krupa"&&pick("Asha",true,new[]{"Usha","Isha"})=="offer ","A similar name is only offered, never used");
            check(pick("Krupa",true,new string[0])=="offer "&&pick("",true,new[]{"Asha"})=="offer ","No chat with that name");
            foreach(var row in new[]{"asher=Asha","Krupah=Krupa","crew pa=Krupa","crupa=Krupa","kruper=Krupa","kripa=Krupa","nisher=Nisha Mehta","meara=Meera Joshi","rahool=Rahul"}){
                int at=row.LastIndexOf('=');string got=pick(row.Substring(0,at),true,new[]{"Office","Asha","Krupa","Nisha Mehta","Meera Joshi","Rahul","Family Group"});
                check(got=="offer "+row.Substring(at+1),"A name that only sounds alike is offered: “"+row.Substring(0,at)+"”"+(got=="offer "+row.Substring(at+1)?"":" (got "+got+")"));
            }
            check(pick("Bhavna",true,new[]{"Asha","Krupa","Ravi Patel"})=="offer "&&pick("Jay",true,new[]{"Ajay","Vijay","Jaya Shah"})!="= Ajay","Other names are not offered");
            var two2=new[]{"Ravi Patel","Ravi Shah"};
            check(ChatTask.Pick("yes",new[]{"Asha"})=="Asha"&&ChatTask.Pick("हाँ",new[]{"Asha"})=="Asha"&&ChatTask.Pick("yes",two2)==null&&ChatTask.Pick("the second one",two2)=="Ravi Shah"&&ChatTask.Pick("Ravi Shah.",two2)=="Ravi Shah"&&
                ChatTask.Pick("patel",two2)=="Ravi Patel"&&ChatTask.Pick("ravi",two2)==null&&ChatTask.Pick("no",new[]{"Asha"})==null&&ChatTask.Pick("open notepad",new[]{"Asha"})==null&&ChatTask.Pick("third",two2)==null,"Answers to “which chat?”");
            check(ChatTask.Latin("कृपा")=="krupa"&&ChatTask.Latin("કૃપા")=="krupa"&&ChatTask.Latin("आशा")=="asha"&&ChatTask.Latin("રાહુલ")=="rahul"&&pick("कृपा",true,new[]{"Krupa","Asha"})=="offer Krupa","A Hindi or Gujarati name finds a Latin contact, and is offered");
            foreach(var row in new[]{"open whatsapp=WhatsApp","open WhatsApp app=WhatsApp","open what's up=WhatsApp","व्हाट्सएप खोलो=WhatsApp","વોટ્સએપ ખોલો=WhatsApp","open spotify=Spotify","please open Spotify=Spotify","launch zoom=Zoom Workplace","open telegram=Telegram Desktop","open claude=Claude","open notepad=Notepad","open calculator=Calculator"}){
                int at=row.LastIndexOf('=');var c=Command.Parse(row.Substring(0,at));
                check(c.Kind=="App"&&c.Label==row.Substring(at+1)&&!Shell.NeedsReview(c),"Opens an installed app: “"+row.Substring(0,at)+"”"+(c.Label==row.Substring(at+1)?"":" (got "+c.Kind+" "+c.Label+")"));
            }
            check(Command.Parse("open whatsapp").Value=="shell:AppsFolder\\id.whatsapp!App"&&Command.Parse("open whatsapp web").Kind=="Web","WhatsApp is the app, WhatsApp Web is the site");
            var two=Command.Parse("open reader");check(two.Kind=="Help"&&two.Value.Contains("Adobe Reader")&&two.Value.Contains("Foxit Reader"),"Two apps with that name: asks");
            foreach(string no in new[]{"open cmd.exe","open powershell","open C:\\test.exe","open shell:startup","open chrome","open google","open youtube","open something else"}){
                var c=Command.Parse(no);check(c.Kind!="App"||c.OnlineDestination,"Not opened: "+no);
            }
            foreach(string no in new[]{"Uninstall Spotify","Windows PowerShell","Command Prompt","Registry Editor","Google Chrome","Mozilla Firefox","Spotify Website","Git Bash","Run"})check(!InstalledApps.Allowed(no,"x!App"),"Never listed: "+no);
            foreach(string no in new[]{"https://example.com","C:\\a\\readme.txt","C:\\a\\help.chm","a\"b","{1AC1}\\tool.bat"})check(!InstalledApps.Allowed("Tool",no),"Never listed: "+no);
            check(!InstalledApps.Allowed("YouTube","Chrome._crx_agimnkijcaahngcdmfeangaknmldooml")&&!InstalledApps.Allowed("Gmail","MSEdge._pwa_x"),"A website installed by a browser is not an app");
            check(InstalledApps.Allowed("WhatsApp","5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App")&&InstalledApps.Allowed("Notepad++","{6D809377-6AF0-444B-8957-A3773F02200E}\\Notepad++\\notepad++.exe"),"Ordinary apps are listed");
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+"\\";
            check(Shell.TrustedChat(root+"5319275A.WhatsAppDesktop_2.2649.103.0_x64__cv1g1gvanyjgm\\WhatsApp.Root.exe")&&!Shell.TrustedChat("C:\\Temp\\WhatsApp.Root.exe")&&
                !Shell.TrustedChat(root+"Evil.WhatsAppDesktop_1.0_x64__aaaaaaaaaaaaa\\WhatsApp.Root.exe")&&!Shell.TrustedChat(null),"Only the installed WhatsApp gets a message");
            var t=new Target{Name="WhatsApp.Root"};
            check(Desk.Block(t,new Item{Name="Send",Kind="Button"},"click")!=""&&ActionAgent.Refuse(t,"Send")!="","The general block on Send buttons is unchanged");
        }finally{InstalledApps.Use(null);}
    }
}
}

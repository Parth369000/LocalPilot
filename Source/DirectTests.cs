using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
namespace LocalPilot {
internal static class DirectTests {
    public static int Run(){
        var log=new List<string>();
        Action<bool,string> test=(ok,name)=>{if(!ok)throw new Exception(name);log.Add("PASS  "+name);};
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try{
            test(Command.Parse("today weather").Explicit==false,"Unmarked speech stays for review");
            test(Command.Parse("search for tea & coffee").Value=="https://www.google.com/search?q=tea%20%26%20coffee","Google query encoding");
            test(Command.Parse("search youtube for jazz").Value=="https://www.youtube.com/results?search_query=jazz","YouTube search");
            test(Command.Parse("search jazz on youtube").Value.EndsWith("=jazz"),"YouTube suffix");
            test(Command.Parse("open calculator").Kind=="App","Calculator");
            test(Command.Parse("open downloads").Kind=="Folder","Downloads");
            test(Command.Parse("open cmd.exe").Kind=="Help","Unknown program refused");
            test(Command.Parse("open https://example.com").Kind=="Help","Unknown site refused");
            test(Command.Parse("नोटपैड खोलो").Label=="Notepad","Hindi app");
            test(Command.Parse("નોટપેડ ખોલો").Label=="Notepad","Gujarati app");
            test(Uri.UnescapeDataString(Command.Parse("गूगल पर मौसम खोजो").Value).EndsWith("=मौसम"),"Hindi web");
            test(Uri.UnescapeDataString(Command.Parse("ગૂગલ પર હવામાન શોધો").Value).EndsWith("=હવામાન"),"Gujarati web");
            test(Command.Parse("ફાઇલ હિસાબ શોધો").Value=="હિસાબ","Gujarati file");
            test(Command.Parse("रिपोर्ट फाइल खोजो").Value=="रिपोर्ट","Hindi file");
            test(Command.Parse("find file Invoice").Value=="Invoice","English file");
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,"invoice.TXT");File.WriteAllText(file,"fixture");
            bool partial;
            test(Command.Files("INVOICE",new[]{root},CancellationToken.None,out partial).Count==1&&!partial,"Local name lookup");
            try{Command.Files("x",new[]{root},new CancellationToken(true),out partial);throw new Exception("Cancellation");}catch(OperationCanceledException){log.Add("PASS  Cancellation");}
            File.Delete(file);Directory.Delete(root);
            var ask=Command.Parse("ask What is two plus two?");
            test(ask.Kind=="Ask"&&Intelligence.Ask(ask.Value,null,CancellationToken.None).Length>0,"Offline answer without a selected window");
            return 0;
        }catch(Exception e){log.Add("FAIL  "+e);return 1;}
        finally{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"direct-tests.txt"),log);}
    }
}
}

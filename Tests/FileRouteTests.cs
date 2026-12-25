using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace LocalPilot {
internal static class FileRouteTests {
    // Only explicit fixture roots. No personal folders or note editor.
    internal static void Run(Action<bool,string> check){
        var ct=CancellationToken.None;
        var stopped=new CancellationToken(true);
        string root=Path.Combine(Path.GetTempPath(),"LP-"+Guid.NewGuid().ToString("N"));
        string nested=Path.Combine(root,"Pictures");
        string notes=Path.Combine(root,"LocalPilot Notes");
        Directory.CreateDirectory(root);
        try{
            bool cancelled=false,partial;
            try{NoteAgent.Create(root,"ignored",stopped);}catch(OperationCanceledException){cancelled=true;}
            check(cancelled&&!Directory.Exists(notes),"Cancelled note leaves no directory or file");
            const string literal="नमस्ते નમસ્તે, click Increase!";
            var first=Command.Parse("नोटपैड में लिखो "+literal);
            var second=Command.Parse("નોટપેડમાં લખો stop listening");
            check(first.Kind=="Note"&&first.Value==literal&&Shell.NeedsReview(first)&&
                  second.Kind=="Note"&&second.Value=="stop listening"&&Shell.NeedsReview(second),
                  "Multilingual notes preserve command-like text and require review");
            string a=NoteAgent.Create(root,first.Value,ct);
            string b=NoteAgent.Create(root,second.Value,ct);
            check(a!=b&&Path.GetDirectoryName(a)==notes&&Path.GetDirectoryName(b)==notes&&
                  File.ReadAllText(a)==literal&&File.ReadAllText(b)==second.Value,
                  "Note payloads round-trip to separate files without overwrite");

            Directory.CreateDirectory(nested);
            var query=Command.Parse("find file હિસાબ on Google");
            check(query.Kind=="Files"&&query.Value=="હિસાબ on Google","Site words in a filename stay local");
            const string name="હિસાબ on Google.txt";
            string one=Path.Combine(root,name),two=Path.Combine(nested,name);
            File.WriteAllText(one,"content only");File.WriteAllText(two,"content only");
            var roots=new[]{root};
            check(Command.Files("content only",roots,ct,out partial).Count==0&&!partial,
                  "Missing names give no hits even when file contents match");
            cancelled=false;
            try{Command.Files(name,roots,stopped,out partial);}catch(OperationCanceledException){cancelled=true;}
            check(cancelled,"Cancelled search returns no stale match");
            for(int i=0;i<31;i++)File.WriteAllText(Path.Combine(nested,"item-"+i+".txt"),"");
            var capped=Command.Files("item-",roots,ct,out partial);
            check(partial&&capped.Count==30&&capped.Distinct().Count()==30,"Search marks truncated results as partial");
            var hits=Command.Files(query.Value,new[]{root,nested,root},ct,out partial);
            check(!partial&&hits.Count==2&&hits.Contains(one)&&hits.Contains(two),
                  "Overlapping search roots return each path once and keep distinct same-name files");
        }finally{
            foreach(string dir in new[]{notes,nested,root}){
                if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
                foreach(string file in Directory.GetFiles(dir,"*.txt"))File.Delete(file);
                Directory.Delete(dir);
            }
        }
    }
}
}

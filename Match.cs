// Independent, one-request embedding process. No network, filesystem history or desktop API.
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
class Matcher{
    static Dictionary<string,int> dict=new Dictionary<string,int>();
    static int[] Tokens(string input){
        var ids=new List<int>{101};
        string norm=Regex.Replace(input.ToLowerInvariant().Normalize(NormalizationForm.FormD),@"\p{Mn}","");
        foreach(Match m in Regex.Matches(norm,@"[\p{L}\p{N}]+|[^\s]")){
            string word=m.Value; int at=0;
            var parts=new List<int>();
            while(at<word.Length){
                int end=word.Length,k=0;
                while(end>at&&!dict.TryGetValue((at==0?"":"##")+word.Substring(at,end-at),out k))end--;
                if(end<=at){parts.Clear();parts.Add(100);break;}
                parts.Add(k);at=end;
            }
            ids.AddRange(parts);if(ids.Count>=47)break;
        }
        if(ids.Count>47)ids.RemoveRange(47,ids.Count-47); ids.Add(102);return ids.ToArray();
    }
    static int Main(){
        try{
            var ser=new JavaScriptSerializer();
            var text=ser.Deserialize<string[]>(Encoding.UTF8.GetString(Convert.FromBase64String(Console.ReadLine())));
            if(text.Length<2||text.Length>100||text.Any(x=>x==null||x.Length>500))return 2;
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            int j=0;foreach(string s in File.ReadAllLines(Path.Combine(dir,"vocab.txt")))dict[s]=j++;
            var ids=text.Select(Tokens).ToArray();int n=ids.Length,size=ids.Max(x=>x.Length);
            var shape=new int[]{n,size};
            var words=new DenseTensor<long>(shape);var mask=new DenseTensor<long>(shape);
            for(int i=0;i<n;i++)for(int k=0;k<ids[i].Length;k++){words[i,k]=ids[i][k];mask[i,k]=1;}
            using(var options=new SessionOptions{IntraOpNumThreads=3,InterOpNumThreads=1})
            using(var model=new InferenceSession(Path.Combine(dir,"model.onnx"),options))
            using(var output=model.Run(new[]{NamedOnnxValue.CreateFromTensor("input_ids",words),
                NamedOnnxValue.CreateFromTensor("attention_mask",mask),
                NamedOnnxValue.CreateFromTensor("token_type_ids",new DenseTensor<long>(shape))})){
                var data=output.First().AsTensor<float>().ToArray();
                int dim=data.Length/(n*size);
                var rows=new List<double[]>();
                for(int i=0;i<n;i++){
                    var v=new double[dim];
                    for(int k=0;k<ids[i].Length;k++)for(int d=0;d<dim;d++)v[d]+=data[(i*size+k)*dim+d];
                    double norm=Math.Sqrt(v.Sum(x=>x*x));if(!(norm>0))return 3;
                    rows.Add(v.Select(x=>x/norm).ToArray());
                }
                Console.WriteLine(ser.Serialize(rows.Skip(1).Select(v=>v.Zip(rows[0],(x,y)=>x*y).Sum()).ToArray()));
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);return 1;}
    }
}

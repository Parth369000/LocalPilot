using System;
using System.IO;
using System.Text;
using System.Linq;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Collections.Generic;

// Local language worker. One base64 PCM utterance per line, no microphone or network access.
internal class Voice {
    static int Main(string[] args){
        if(args.Length!=1||!new[]{"en","hi","gu"}.Contains(args[0]))return 2;
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Models");
            var map=new Dictionary<int,string>();
            foreach(string line in File.ReadAllLines(Path.Combine(dir,args[0],"vocab.txt"))){
                int index=line.LastIndexOf(' ');if(index<0)continue;
                map[int.Parse(line.Substring(index+1))]=line.Substring(0,index);
            }
            using(var opt=new SessionOptions{IntraOpNumThreads=3,InterOpNumThreads=1,EnableCpuMemArena=false,EnableMemoryPattern=false})
            using(var pre=new InferenceSession(Path.Combine(dir,"nemo80.onnx"),opt))
            using(var net=new InferenceSession(Path.Combine(dir,args[0],"model.int8.onnx"),opt)){
                Console.WriteLine("READY");
                string line;
                while((line=Console.ReadLine())!=null){
                    if(line.Length>900000)return 3;
                    var b=Convert.FromBase64String(line);
                    int n=b.Length/2;
                    if(n<3200){Console.WriteLine("TEXT ");continue;}
                    var x=new float[n];double peak=0;
                    for(int i=0;i<n;i++){x[i]=(short)(b[2*i]|b[2*i+1]<<8)/32768f;peak=Math.Max(peak,Math.Abs(x[i]));}
                    if(peak<.0015){Console.WriteLine("TEXT ");continue;}
                    var amp=(float)Math.Min(14,.9/peak);
                    for(int i=0;i<n;i++)x[i]*=amp;
                    var samples=new DenseTensor<float>(x,new int[]{1,n});
                    var len=new DenseTensor<long>(new long[]{n},new int[]{1});
                    using(var f=pre.Run(new[]{NamedOnnxValue.CreateFromTensor("waveforms",samples),NamedOnnxValue.CreateFromTensor("waveforms_lens",len)})){
                        var features=f.First().AsTensor<float>();
                        var lengths=f.Last().AsTensor<long>();
                        var ins=new List<NamedOnnxValue>{NamedOnnxValue.CreateFromTensor("audio_signal",features)};
                        if(net.InputMetadata.ContainsKey("length"))ins.Add(NamedOnnxValue.CreateFromTensor("length",lengths));
                        using(var res=net.Run(ins)){
                            var tensor=res.First().AsTensor<float>();var y=tensor.ToArray();
                            int k=map.Count,steps=Math.Min(y.Length/k,(int)(lengths[0]+3)/4);
                            var text=new StringBuilder();int prev=-1;
                            for(int t=0;t<steps;t++){
                                int best=0;for(int i=1;i<k;i++)if(y[t*k+i]>y[t*k+best])best=i;
                                string token;
                                if(prev!=best&&map.TryGetValue(best,out token)&&!token.StartsWith("<"))text.Append(token);
                                prev=best;
                            }
                            Console.WriteLine("TEXT "+text.ToString().Replace('▁',' ').Replace('\r',' ').Replace('\n',' ').Trim());
                        }
                    }
                }
            }return 0;
        }catch(Exception ex){Console.WriteLine("ERROR "+ex.Message.Split('\n')[0]);return 1;}
    }
}



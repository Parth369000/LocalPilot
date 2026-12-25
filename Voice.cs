using System;
using System.IO;
using System.Text;
using System.Linq;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Collections.Generic;

// Local language worker. One base64 PCM utterance per line, no microphone or network access.
internal class Voice {
    // One 50 ms block of leading silence gives the CTC model left context
    // before the first consonant. Measured on 30 synthetic degraded clips:
    // exact transcripts rose 10 -> 14 with 4 exact gains and 0 exact losses.
    const int LeadSilence=1600;
    static bool TooShort(byte[] b){return b.Length<6400;} // preserve the original 200 ms raw PCM floor
    // Small deterministic dither for English log-mel features. Keep the
    // energy gate on the original PCM so silence never becomes an utterance.
    static byte[] Condition(byte[] pcm){
        int peak=0;
        for(int i=0;i+1<pcm.Length;i+=2)
            peak=Math.Max(peak,Math.Abs((int)(short)(pcm[i]|pcm[i+1]<<8)));
        if(peak<50)return pcm;
        const int pad=640; // 20 ms additional left context
        var result=new byte[pcm.Length+pad];
        var rng=new Random(73);
        int floor=Math.Min(10,peak/512);
        for(int i=0;i+1<result.Length;i+=2){
            int v=i<pad?0:(short)(pcm[i-pad]|pcm[i-pad+1]<<8);
            v=Math.Max(-32768,Math.Min(32767,v+rng.Next(-floor,floor+1)));
            result[i]=(byte)v;result[i+1]=(byte)(v>>8);
        }
        return result;
    }
    static float[] Samples(byte[] b,out int n){
        n=b.Length/2+LeadSilence/2;
        var x=new float[n];double peak=0;
        int offset=LeadSilence/2;
        for(int i=0;i<b.Length/2;i++){
            x[i+offset]=(short)(b[2*i]|b[2*i+1]<<8)/32768f;
            peak=Math.Max(peak,Math.Abs(x[i+offset]));
        }
        if(peak<.0015)return null;
        float amp=(float)Math.Min(14,.9/peak);
        for(int i=0;i<n;i++)x[i]*=amp;
        return x;
    }
    const double NegInf=-1e30;
    static double LogAdd(double a,double b){
        if(a<=NegInf/2)return b;
        if(b<=NegInf/2)return a;
        if(a<b){double t=a;a=b;b=t;}
        return a+Math.Log(1.0+Math.Exp(b-a));
    }
    sealed class PrefixState {
        public string Ids;
        public int LastToken;
        public double Pb,Pnb;
        public double Total{get{return LogAdd(Pb,Pnb);}}
    }
    // Standard CTC prefix beam search (width 5) tracking separate blank-ending (Pb)
    // and non-blank-ending (Pnb) log-probabilities plus the last token ID so
    // blank-separated repeats stay distinct and multi-character tokens do not collide.
    static string Decode(float[] y,Dictionary<int,string> map,int k,int steps){
        int blank=k-1;
        // Each character stores a token ID, not a character of output text.
        // Different subword histories may spell the same text.
        if(k>65536||steps<0||steps>y.Length/k)throw new InvalidDataException("Bad speech tensor.");
        var beam=new Dictionary<string,PrefixState>{
            {"",new PrefixState{Ids="",LastToken=-1,Pb=0.0,Pnb=NegInf}}
        };
        var possible=new List<int>();
        for(int t=0;t<steps;t++){
            int row=t*k;
            double peak=y[row+blank];
            for(int i=0;i<blank;i++)peak=Math.Max(peak,y[row+i]);
            possible.Clear();
            for(int i=0;i<blank;i++){
                string tok;
                if(y[row+i]>=peak-16&&map.TryGetValue(i,out tok)&&!tok.StartsWith("<",StringComparison.Ordinal))
                    possible.Add(i);
            }
            var next=new Dictionary<string,PrefixState>();
            Action<string,int,double,bool> add=(key,last,lp,isBlank)=>{
                if(lp<=NegInf/2)return;
                PrefixState st;
                if(!next.TryGetValue(key,out st)){
                    st=new PrefixState{Ids=key,LastToken=last,Pb=NegInf,Pnb=NegInf};
                    next[key]=st;
                }
                if(isBlank)st.Pb=LogAdd(st.Pb,lp);
                else st.Pnb=LogAdd(st.Pnb,lp);
            };
            double pBlank=y[row+blank];
            foreach(var st in beam.Values){
                double total=st.Total;
                add(st.Ids,st.LastToken,total+pBlank,true);
                foreach(int i in possible){
                    double lp=y[row+i];
                    if(i==st.LastToken){
                        // Same token without blank collapses into the existing prefix.
                        add(st.Ids,i,st.Pnb+lp,false);
                        // Same token after a blank appends a second copy.
                        add(st.Ids+(char)i,i,st.Pb+lp,false);
                    }else{
                        add(st.Ids+(char)i,i,total+lp,false);
                    }
                }
            }
            beam=next.OrderByDescending(kv=>kv.Value.Total).Take(5).ToDictionary(kv=>kv.Key,kv=>kv.Value);
        }
        var best=beam.Values.OrderByDescending(st=>st.Total).FirstOrDefault();
        return (best==null?"":String.Concat(best.Ids.Select(id=>map[id]))).Replace('▁',' ').Replace('\r',' ').Replace('\n',' ').Trim();
    }
    static int DecodeTest(){
        Console.OutputEncoding=new UTF8Encoding(false);
        int fail=0;
        Action<bool,string> check=(ok,name)=>{Console.WriteLine((ok?"PASS  ":"FAIL  ")+name);if(!ok)fail++;};
        var map=new Dictionary<int,string>{{0,"a"},{1,"▁b"},{2,"c"},{3,"<blk>"}};
        Func<int[],float[],string> run=(idx,vals)=>{
            var y=new float[idx.Length*4];
            for(int i=0;i<y.Length;i++)y[i]=-20f;
            for(int t=0;t<idx.Length;t++)y[t*4+idx[t]]=vals[t];
            return Decode(y,map,4,idx.Length);
        };
        check(run(new[]{3,3,3},new[]{-.01f,-.01f,-.01f})=="","Blank-only frames emit no text");
        check(run(new[]{0,0,0},new[]{-.01f,-.01f,-.01f})=="a","Repeated token collapses once");
        check(run(new[]{0,3,0},new[]{-.01f,-.01f,-.01f})=="aa","Blank separates identical adjacent tokens");
        check(run(new[]{0,3,1,3,2},new[]{-.01f,-.01f,-.01f,-.01f,-.01f})=="a bc","Word boundary and literal tokens preserved");
        check(run(new[]{0,3,2,3,2},new[]{-.01f,-.01f,-.01f,-.01f,-.01f})=="acc","Non-repeated tokens are not merged");
        var ySpike=new float[4*4];
        for(int i=0;i<ySpike.Length;i++)ySpike[i]=-20f;
        ySpike[0*4+0]=-0.01f;
        ySpike[1*4+3]=-0.01f;
        ySpike[2*4+0]=-0.01f;
        ySpike[3*4+3]=-0.05f;
        ySpike[3*4+1]=-2.0f;
        check(Decode(ySpike,map,4,4)=="aa","Low-probability spike does not override a strong prefix");
        map[2]="ba";
        check(run(new[]{2,0,0},new[]{-.01f,-.01f,-.01f})=="baa","Shared text suffix is not a repeated token");
        check(run(new[]{1,3,1},new[]{-.01f,-.01f,-.01f})=="b b","Repeated words retain explicit word boundaries");
        return fail==0?0:1;
    }
    static int PreprocessTest(){
        Console.OutputEncoding=new UTF8Encoding(false);
        int fail=0;
        Action<bool,string> check=(ok,name)=>{Console.WriteLine((ok?"PASS  ":"FAIL  ")+name);if(!ok)fail++;};
        var pcm=new byte[3200];
        for(int i=0;i+1<pcm.Length;i+=2){
            short v=(short)(Math.Cos(2*Math.PI*220*(i/2)/16000.0)*8000);
            pcm[i]=(byte)(v&0xff);pcm[i+1]=(byte)(v>>8);
        }
        int n;var x=Samples(pcm,out n);
        check(n==2400,"Leading 50 ms silence added to every clip");
        check(x!=null&&x[0]==0f&&x[799]==0f&&x[800]!=0f,"Voiced samples start after the leading silence");
        check(x!=null&&Enumerable.Range(0,800).All(i=>x[i]==0f),"Leading silence contains no residual energy");
        check(x!=null&&Math.Abs(x[800])>0.01f,"Speech amplitude preserved after normalization");
        check(x!=null&&Math.Abs(x[2399])>0.01f,"Trailing voiced sample preserved");
        check(Samples(new byte[3200],out n)==null,"Silent PCM still rejected");
        check(Samples(new byte[200],out n)==null,"Very short silent PCM still rejected");
        check(TooShort(new byte[6000])&&!TooShort(new byte[6400]),
            "Original 200 ms raw clip floor preserved with leading silence");
        check(Samples(Condition(new byte[16000]),out n)==null,"Conditioning never creates speech from silence");
        var copy=(byte[])pcm.Clone();
        var filtered=Condition(pcm);
        check(filtered.SequenceEqual(Condition(pcm))&&pcm.SequenceEqual(copy)&&filtered.Length==pcm.Length+640,
            "Repeatable English conditioning leaves raw audio intact");
        return fail==0?0:1;
    }
    // Larger English model: Parakeet TDT 0.6b v2 with greedy transducer decoding.
    // Same line protocol. Commands use lowercase words without punctuation.
    static string Plain(string text){
        text=System.Text.RegularExpressions.Regex.Replace(text,@"[.,!?;:]+(?=\s|$)","");
        return System.Text.RegularExpressions.Regex.Replace(text,@"\s+"," ").Trim().ToLowerInvariant();
    }
    static int ArgMax(float[] y,int from,int to){int best=from;for(int i=from+1;i<to;i++)if(y[i]>y[best])best=i;return best;}
    static int English(string dir){
        var map=new Dictionary<int,string>();
        foreach(string line in File.ReadAllLines(Path.Combine(dir,"vocab.txt"))){
            int index=line.LastIndexOf(' ');if(index<0)continue;
            map[int.Parse(line.Substring(index+1))]=line.Substring(0,index);
        }
        int blank=map.First(x=>x.Value=="<blk>").Key,count=map.Count;
        using(var opt=new SessionOptions{IntraOpNumThreads=4,InterOpNumThreads=1})
        using(var pre=new InferenceSession(Path.Combine(dir,"nemo128.onnx"),opt))
        using(var enc=new InferenceSession(Path.Combine(dir,"encoder-model.int8.onnx"),opt))
        using(var dec=new InferenceSession(Path.Combine(dir,"decoder_joint-model.int8.onnx"),opt)){
            Console.WriteLine("READY");
            string line;
            while((line=Console.ReadLine())!=null){
                if(line.Length>900000)return 3;
                var b=Convert.FromBase64String(line.StartsWith("RAW ",StringComparison.Ordinal)?line.Substring(4):line);
                if(TooShort(b)){Console.WriteLine("TEXT ");continue;}
                int n;var x=Samples(b,out n);
                if(x==null){Console.WriteLine("TEXT ");continue;}
                using(var f=pre.Run(new[]{NamedOnnxValue.CreateFromTensor("waveforms",new DenseTensor<float>(x,new[]{1,n})),
                    NamedOnnxValue.CreateFromTensor("waveforms_lens",new DenseTensor<long>(new long[]{n},new[]{1}))}))
                using(var e=enc.Run(new[]{NamedOnnxValue.CreateFromTensor("audio_signal",f.First().AsTensor<float>()),
                    NamedOnnxValue.CreateFromTensor("length",f.Last().AsTensor<long>())})){
                    var tensor=e.First().AsTensor<float>();
                    var shape=tensor.Dimensions.ToArray();int width=shape[1],frames=shape[2],length=(int)e.Last().AsTensor<long>()[0];
                    var all=tensor.ToArray();
                    var s1=dec.InputMetadata["input_states_1"].Dimensions;
                    int size=s1[0]*s1[2];
                    float[] h=new float[size],c=new float[size];
                    var ids=new List<int>();int t=0,emitted=0,last=blank;
                    while(t<Math.Min(length,frames)){
                        var frame=new float[width];
                        for(int i=0;i<width;i++)frame[i]=all[i*frames+t];
                        using(var r=dec.Run(new[]{
                            NamedOnnxValue.CreateFromTensor("encoder_outputs",new DenseTensor<float>(frame,new[]{1,width,1})),
                            NamedOnnxValue.CreateFromTensor("targets",new DenseTensor<int>(new[]{last},new[]{1,1})),
                            NamedOnnxValue.CreateFromTensor("target_length",new DenseTensor<int>(new[]{1},new[]{1})),
                            NamedOnnxValue.CreateFromTensor("input_states_1",new DenseTensor<float>(h,new[]{s1[0],1,s1[2]})),
                            NamedOnnxValue.CreateFromTensor("input_states_2",new DenseTensor<float>(c,new[]{s1[0],1,s1[2]}))})){
                            var y=r.First(v=>v.Name=="outputs").AsTensor<float>().ToArray();
                            int token=ArgMax(y,0,count),step=ArgMax(y,count,y.Length)-count;
                            if(token!=blank){
                                ids.Add(token);last=token;emitted++;
                                h=r.First(v=>v.Name=="output_states_1").AsTensor<float>().ToArray();
                                c=r.First(v=>v.Name=="output_states_2").AsTensor<float>().ToArray();
                            }
                            if(step>0){t+=step;emitted=0;}
                            else if(token==blank||emitted>=10){t++;emitted=0;}
                        }
                    }
                    Console.WriteLine("TEXT "+Plain(String.Concat(ids.Select(i=>map[i])).Replace('▁',' ')));
                }
            }
        }
        return 0;
    }
    static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        if(args.Length==1&&args[0]=="--decode-test")return DecodeTest();
        if(args.Length==1&&args[0]=="--preprocess-test")return PreprocessTest();
        if(args.Length!=1||!new[]{"en","hi","gu"}.Contains(args[0]))return 2;
        try{
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Models");
            if(args[0]=="en"&&Directory.Exists(Path.Combine(dir,"en-next")))return English(Path.Combine(dir,"en-next"));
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
                    bool original=line.StartsWith("RAW ",StringComparison.Ordinal);
                    var b=Convert.FromBase64String(original?line.Substring(4):line);
                    if(TooShort(b)){Console.WriteLine("TEXT ");continue;}
                    if(args[0]=="en"&&!original)b=Condition(b);
                    int n=b.Length/2+LeadSilence/2;
                    var x=Samples(b,out n);
                    if(x==null){Console.WriteLine("TEXT ");continue;}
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
                            Console.WriteLine("TEXT "+Decode(y,map,k,steps));
                        }
                    }
                }
            }return 0;
        }catch(Exception ex){Console.WriteLine("ERROR "+ex.Message.Split('\n')[0]);return 1;}
    }
}



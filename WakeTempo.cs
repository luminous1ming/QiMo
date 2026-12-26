using System.Text.RegularExpressions;
namespace QiMo;

static class WakeTempo {
    // A near match can request another acoustic pass. It cannot wake the app on its own.
    const string Gap=@"[\s，,。.!！?？、：:]*";
    static readonly Regex Candidate=new(@"\A\s*你\s*好"+Gap+
        @"[栖棲七期齐奇骑琪祺其启棋琦旗西希亲清轻青切辛新心信金吉寂鸡仙]"+Gap+
        @"(?<last>[模摩魔磨莫墨默膜沫我木博伯波])"+Gap);
    static readonly Regex RetryName=new(@"\A\s*你\s*好"+Gap+@"[亲清轻青切]\s*[模摩魔磨莫墨默膜沫]"+Gap);
    static readonly Regex ShortName=new(@"\A\s*你\s*好"+Gap+@"心\s*[魔摩模]"+Gap+@"\z");
    static string Body(string s)=>s.Trim().TrimEnd('。','！','!','？','?','.',',','，').Trim();

    public static string Recover(string text,float[] samples,Func<float[],string> recognize){
        if(samples.Length<4800 || samples.Length>40000 || WakePhrase.Split(text,out _))return text;
        var first=Candidate.Match(text);
        if(!first.Success)return text;
        string original=text[first.Length..];
        bool standalone=original.Length==0;
        if(standalone && samples.Length>19200)return text;
        bool heardName=false;
        string Check(string retry){
            if(!WakePhrase.Split(retry,out var tail)){
                var near=RetryName.Match(retry);
                if(!near.Success)return null;
                tail=retry[near.Length..];
            }
            heardName=true;
            // Never promote a different action (or drop a negation) from a slower pass.
            return Body(original)==Body(tail)?"你好栖模，"+original:null;
        }
        // First try a mild slowdown. For very short utterances stretch the same
        // samples once more without lowering their pitch any further.
        var slower=new float[samples.Length*5/4];
        try{
            for(int i=0;i<slower.Length;i++){
                double x=i/1.25;int k=(int)x;
                slower[i]=samples[k]+(samples[Math.Min(k+1,samples.Length-1)]-samples[k])*(float)(x-k);
            }
            var accepted=Check(recognize(slower));
            if(accepted!=null)return accepted;
            if(samples.Length<=23200){
                var stretched=Stretch(slower,1.75);
                try{
                    var slow=recognize(stretched);
                    accepted=Check(slow);
                    if(accepted!=null)return accepted;
                    // Standalone fast "qi mo" may shift from a -bo to a -mo reading.
                    // Only accept the pair on very short clips, never with an action.
                    if(standalone && samples.Length<=13600 && first.Groups["last"].Value is "博" or "伯" &&
                        ShortName.IsMatch(slow))return "你好栖模";
                }finally{Array.Clear(stretched);}
            }
            return heardName?"你好栖模":text;
        }finally{Array.Clear(slower);}
    }
    // Waveform-similarity overlap-add. Advance by a smaller input hop while
    // aligning adjacent voiced cycles, so the pitch stays close to the original.
    static float[] Stretch(float[] input,double scale){
        const int hop=320,overlap=320,search=128; // 20 ms output hops at 16 kHz
        int length=(int)Math.Round(input.Length*scale);
        var output=new float[length];
        Array.Copy(input,output,Math.Min(input.Length,hop+overlap));
        for(int pos=hop;pos+hop+overlap<=length;pos+=hop){
            int center=Math.Min((int)Math.Round(pos/scale),input.Length-hop-overlap);
            int index=center;
            double reference=0;
            for(int i=0;i<overlap;i+=2)reference+=output[pos+i]*output[pos+i];
            if(reference>1e-5){
                double best=double.NegativeInfinity;
                int last=Math.Min(input.Length-hop-overlap,center+search);
                for(int c=Math.Max(0,center-search);c<=last;c++){
                    double energy=1e-12,cross=0;
                    for(int i=0;i<overlap;i+=2){
                        double s=input[c+i];
                        cross+=s*output[pos+i];energy+=s*s;
                    }
                    double score=cross/Math.Sqrt(reference*energy)-0.04*Math.Abs(center-c)/search;
                    if(score>best){index=c;best=score;}
                }
            }
            for(int i=0;i<overlap;i++)output[pos+i]+=(input[index+i]-output[pos+i])*i/overlap;
            Array.Copy(input,index+overlap,output,pos+overlap,hop);
        }
        return output;
    }
}

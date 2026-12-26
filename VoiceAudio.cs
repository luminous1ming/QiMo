using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using SherpaOnnx;
namespace QiMo;

// One bounded push-to-talk buffer, or a queue of short PCM blocks for local wake detection.
sealed class Recorder : IDisposable {
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format {
        public ushort Tag,Channels;
        public uint Rate,Bytes;
        public ushort Align,Bits,Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public IntPtr Data;
        public uint Size,Recorded;
        public UIntPtr User;
        public uint Flags,Loops;
        public IntPtr Next,Reserved;
    }
    [DllImport("winmm.dll")]static extern uint waveInOpen(out IntPtr h,uint device,ref Format format,IntPtr cb,IntPtr state,uint flags);
    [DllImport("winmm.dll")]static extern uint waveInPrepareHeader(IntPtr h,IntPtr header,int size);
    [DllImport("winmm.dll")]static extern uint waveInAddBuffer(IntPtr h,IntPtr header,int size);
    [DllImport("winmm.dll")]static extern uint waveInStart(IntPtr h);
    [DllImport("winmm.dll")]static extern uint waveInReset(IntPtr h);
    [DllImport("winmm.dll")]static extern uint waveInUnprepareHeader(IntPtr h,IntPtr header,int size);
    [DllImport("winmm.dll")]static extern uint waveInClose(IntPtr h);
    const int Capacity=20*32000;
    static readonly int Size=Marshal.SizeOf<Header>();
    static readonly int FlagOffset=(int)Marshal.OffsetOf<Header>(nameof(Header.Flags));
    readonly IntPtr[] headers;
    readonly int bytes;
    IntPtr device;
    int prepared,index;
    static void Check(uint status){
        if(status!=0)throw new IOException("无法录音，请检查默认麦克风、权限或设备占用情况。系统代码 "+status);
    }
    public Recorder(bool continuous=false){
        headers=new IntPtr[continuous?40:1];
        bytes=continuous?SpeechSegment.FrameBytes:Capacity;
        var f=new Format{Tag=1,Channels=1,Rate=16000,Bytes=32000,Align=2,Bits=16};
        try{
            Check(waveInOpen(out device,uint.MaxValue,ref f,IntPtr.Zero,IntPtr.Zero,0));
            for(int i=0;i<headers.Length;i++){
                var p=headers[i]=Marshal.AllocHGlobal(Size+bytes);
                Marshal.StructureToPtr(new Header{Data=p+Size,Size=(uint)bytes},p,false);
                Check(waveInPrepareHeader(device,p,Size));prepared++;
                Check(waveInAddBuffer(device,p,Size));
            }
            Check(waveInStart(device));
        }catch{Dispose();throw;}
    }
    public bool ReadFrame(byte[] frame){
        if(headers.Length==1 || frame.Length!=bytes)throw new InvalidOperationException();
        var p=headers[index];
        if((Marshal.ReadInt32(p,FlagOffset)&1)==0)return false; // WHDR_DONE
        if(Marshal.PtrToStructure<Header>(p).Recorded!=bytes)throw new IOException("录音设备已断开，请检查麦克风。");
        Marshal.Copy(p+Size,frame,0,bytes);
        Check(waveInAddBuffer(device,p,Size));
        index=(index+1)%headers.Length;
        return true;
    }
    public byte[] Finish(){
        if(headers.Length!=1)throw new InvalidOperationException();
        try{
            Check(waveInReset(device));
            int n=(int)Math.Min(Capacity,Marshal.PtrToStructure<Header>(headers[0]).Recorded)&~1;
            if(n<6400)throw new IOException("录音太短，请按住再说一句。");
            var pcm=new byte[n];Marshal.Copy(headers[0]+Size,pcm,0,n);return pcm;
        }finally{Dispose();}
    }
    public void Dispose(){
        if(device!=IntPtr.Zero){
            waveInReset(device);
            while(prepared>0){
                if(waveInUnprepareHeader(device,headers[prepared-1],Size)!=0)return;
                prepared--;
            }
            waveInClose(device);device=IntPtr.Zero;
        }
        var empty=new byte[bytes];
        for(int i=0;i<headers.Length;i++){
            if(headers[i]==IntPtr.Zero)continue;
            Marshal.Copy(empty,0,headers[i]+Size,bytes);
            Marshal.FreeHGlobal(headers[i]);headers[i]=IntPtr.Zero;
        }
    }
}

sealed class VoiceDecoder : IDisposable {
    readonly object gate=new();
    OfflineRecognizer recognizer;
    string loaded;
    bool disposed;
    public static string Clean(string value)=>System.Text.RegularExpressions.Regex.Replace(value??"",@"<\|[^|]{1,40}\|>","").Trim();
    public void Prepare(string dir,CancellationToken ct){
        lock(gate){
            ct.ThrowIfCancellationRequested();
            if(disposed)throw new OperationCanceledException();
            if(recognizer!=null && loaded==dir)return;
            if(!VoicePack.Ready(dir))throw new IOException("请先下载 SenseVoice，或切换到 Windows 离线识别。");
            foreach(var part in VoicePack.Files)Direct.Verify(part,Path.Combine(dir,part.File),ct).GetAwaiter().GetResult();
            var config=new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate=16000;config.FeatConfig.FeatureDim=80;
            config.ModelConfig.SenseVoice.Model=Path.Combine(dir,"model.int8.onnx");
            config.ModelConfig.SenseVoice.Language="auto";
            config.ModelConfig.SenseVoice.UseInverseTextNormalization=1;
            config.ModelConfig.Tokens=Path.Combine(dir,"tokens.txt");
            config.ModelConfig.NumThreads=Math.Clamp(Environment.ProcessorCount/3,1,4);
            config.ModelConfig.Provider="cpu";config.ModelConfig.Debug=0;
            recognizer?.Dispose();recognizer=null;
            recognizer=new OfflineRecognizer(config);loaded=dir;
        }
    }
    public string Decode(byte[] pcm,string dir,bool system,CancellationToken ct,bool standby=false) {
        var samples=new float[pcm.Length/2];
        try{
            ct.ThrowIfCancellationRequested();
            double energy=0;
            for(int i=0;i<samples.Length;i++){
                float s=BitConverter.ToInt16(pcm,i*2)/32768f;
                samples[i]=s;energy+=s*s;
            }
            if(samples.Length<3200 || energy/samples.Length<0.000001)throw new IOException("没有听到清晰的声音，请检查麦克风。");
            lock(gate){
                ct.ThrowIfCancellationRequested();
                if(disposed)throw new OperationCanceledException();
                if(system)return WindowsText(pcm);
                Prepare(dir,ct);
                ct.ThrowIfCancellationRequested();
                string Recognize(float[] audio){
                    ct.ThrowIfCancellationRequested();
                    using var stream=recognizer.CreateStream();
                    stream.AcceptWaveform(16000,audio);
                    recognizer.Decode(stream);
                    ct.ThrowIfCancellationRequested();
                    return Clean(stream.Result.Text);
                }
                var text=Recognize(samples);
                if(!standby)return text;
                return WakeTempo.Recover(text,samples,audio=>{
                    // Use the same signed 16-bit resolution as microphone input.
                    for(int i=0;i<audio.Length;i++)audio[i]=(int)(audio[i]*32768f)/32768f;
                    return Recognize(audio);
                });
            }
        }finally{Array.Clear(samples);CryptographicOperations.ZeroMemory(pcm);}
    }
    static string WindowsText(byte[] pcm) {
        var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.Name=="zh-CN");
        if(info==null)throw new IOException("未找到 Windows 简体中文离线语音识别器，请使用 SenseVoice。");
        using var rec=new SpeechRecognitionEngine(info);
        using var data=new MemoryStream(pcm);
        rec.LoadGrammar(new DictationGrammar());
        rec.SetInputToAudioStream(data,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
        var r=rec.Recognize(TimeSpan.FromSeconds(8));
        return r!=null && r.Confidence>=0.28 ? r.Text.Trim():"";
    }
    public void Dispose(){lock(gate){disposed=true;recognizer?.Dispose();recognizer=null;}}
}

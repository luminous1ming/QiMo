using System.IO.Compression;
using System.Text.RegularExpressions;
namespace QiMo;

record MediaJob(MediaPack Pack,string Folder,string Destination,string Prompt,int W,int H,int Frames,int Steps,int Seed,bool Cpu,int Threads);
static class MediaEngine {
    const string Digest="fe1de19e516005743af2af8f085bed9ca44eac6dad8f4f2d7f24abe8493ea8d5";
    public const string Example="A wooden cabin beside a quiet mountain lake at sunset, pine forest, snow capped mountains, golden light reflected in the water, detailed landscape painting";
    public const string Motion="A red sailboat slowly glides across a calm lake, soft ripples, pine forest, golden evening light, wide shot, fixed camera";
    static string Ensure(){
        string root=AppContext.BaseDirectory;
        using var archive=File.OpenRead(Path.Combine(root,"sd.zip"));
        if(!Convert.ToHexString(SHA256.HashData(archive)).Equals(Digest,StringComparison.OrdinalIgnoreCase))
            throw new IOException("内置引擎校验失败。请重新打开栖模。");
        archive.Position=0;
        using var zip=new ZipArchive(archive,ZipArchiveMode.Read);
        string dir=Path.Combine(root,"sd-4aaf34b");
        Directory.CreateDirectory(dir);
        foreach(var item in zip.Entries){
            string name=item.Name;
            if(name!="sd-cli.exe" && !name.EndsWith(".dll") && !name.EndsWith(".txt"))continue;
            string file=Path.Combine(dir,name);
            using var input=item.Open();
            using var bytes=new MemoryStream();input.CopyTo(bytes);
            var buffer=bytes.ToArray();
            if(File.Exists(file)){
                using var old=File.OpenRead(file);
                if(old.Length==buffer.Length && SHA256.HashData(old).SequenceEqual(SHA256.HashData(buffer)))continue;
            }
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(temp,buffer);
            File.Move(temp,file,true);
        }
        return Path.Combine(dir,"sd-cli.exe");
    }
    internal static ProcessStartInfo Command(MediaJob job,string output){
        var si=new ProcessStartInfo(Ensure()){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,
            RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        si.WorkingDirectory=Path.GetDirectoryName(si.FileName);
        void Add(params object[] args){foreach(var arg in args)si.ArgumentList.Add(arg.ToString());}
        var pack=job.Pack;
        string Local(int i)=>Path.Combine(job.Folder,pack.Files[i].File);
        // Never use DGL or its download options. Both generation modes take local files.
        Add("-M",pack.Video?"vid_gen":"img_gen","--disable-image-metadata","-t",job.Threads);
        if(job.Cpu)Add("--backend","cpu");
        if(pack.Files.Length==1)Add("-m",Local(0));
        else Add("--diffusion-model",Local(0),pack.Video?"--t5xxl":"--llm",Local(1),"--vae",Local(2));
        if(pack.Video)Add("--video-frames",job.Frames,"--fps",16,"--flow-shift",3);
        Add("-W",job.W,"-H",job.H,"--steps",job.Steps,"--cfg-scale",pack.Cfg,
            "--sampling-method",pack.Files.Length==1?"euler_a":"euler","-s",job.Seed,"-p",job.Prompt);
        if(pack.Cfg>1)Add("-n","text, watermark, blurry, low quality, distorted");
        Add("-o",output);
        return si;
    }
    public static async Task<string> Generate(MediaJob job,IProgress<string> stage,CancellationToken ct){
        if(!Machine.IsLocal(job.Folder)||!Machine.IsLocal(job.Destination))throw new IOException("仅支持本地磁盘。");
        if(string.IsNullOrWhiteSpace(job.Prompt))throw new IOException("请先填写画面描述。");
        foreach(var m in job.Pack.Files){
            stage.Report("校验本地文件   ·   "+m.File);
            try{await Direct.Verify(m,Path.Combine(job.Folder,m.File),ct).ConfigureAwait(false);}
            catch(InvalidDataException){throw new IOException(m.File+" 校验失败，请移走该文件后重新下载。");}
        }
        stage.Report("正在准备本地引擎…");
        Directory.CreateDirectory(job.Destination);
        string id=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6];
        string suffix=job.Pack.Video?".avi":".png";
        string temp=Path.Combine(job.Destination,"working-"+id+suffix);
        string done=Path.Combine(job.Destination,"QiMo-"+id+suffix);
        var si=await Task.Run(()=>Command(job,temp),ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        using var p=new Process{StartInfo=si};
        string detail="";var gate=new object();
        void Line(object sender,DataReceivedEventArgs args){
            string line=args.Data?.Trim();
            if(string.IsNullOrWhiteSpace(line))return;
            lock(gate){
                var step=Regex.Match(line,@"(\d+)\s*/\s*(\d+)\s*(?:[-|]|$)");
                if(step.Success && step.Groups[2].Value==job.Steps.ToString())
                    stage.Report(step.Groups[1].Value==step.Groups[2].Value?"正在解码画面…":"采样进度    "+step.Groups[1].Value+" / "+step.Groups[2].Value);
                if(line.StartsWith("[E]")||line.Contains("failed",StringComparison.OrdinalIgnoreCase))
                    detail=line.Length>200?line[..200]:line;
            }
        }
        p.OutputDataReceived+=Line;p.ErrorDataReceived+=Line;
        try{
            stage.Report("正在加载模型，首次运行需要一些时间…");
            p.Start();
            using var reg=ct.Register(()=>{try{if(!p.HasExited)p.Kill(true);}catch{}});
            p.BeginOutputReadLine();p.BeginErrorReadLine();
            await p.WaitForExitAsync().ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if(p.ExitCode!=0 || !File.Exists(temp) || new FileInfo(temp).Length<128)
                throw new IOException($"生成失败（{p.ExitCode}）。请释放内存、降低分辨率，或改用 CPU。\n"+detail);
            using(var stream=File.OpenRead(temp)){
                var header=new byte[12];stream.ReadExactly(header);
                if(job.Pack.Video?Encoding.ASCII.GetString(header,8,4)!="AVI ":BitConverter.ToUInt32(header)!=0x474E5089)
                    throw new IOException("输出格式不正确。");
            }
            File.Move(temp,done);return done;
        }finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
    }
}

using System.Net.Http.Headers;
using System.Runtime.InteropServices;
namespace QiMo;

record Turn(string role,string content);
sealed partial class Engine : IDisposable {
    Process child;
    IntPtr job;
    HttpClient api;
    string key="";
    string log="";
    readonly object gate=new();
    public string Device="",FileName="",Status="",BaseUrl="";
    public bool Ready=>child!=null && !child.HasExited && Status=="已就绪";
    public string Name=>Model.All.FirstOrDefault(m=>m.File.Equals(Path.GetFileName(FileName),StringComparison.OrdinalIgnoreCase))?.Name ?? Path.GetFileNameWithoutExtension(FileName);
    public string ApiKey=>key;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr a,string n);
    [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr j,int c,IntPtr b,uint l);
    [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr j,IntPtr p);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    void Track() {
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, x64. Kill the server if the UI is closed forcibly.
        var buf=Marshal.AllocHGlobal(144);
        try{
            Marshal.Copy(new byte[144],0,buf,144);Marshal.WriteInt32(buf,16,0x2000);
            job=CreateJobObject(IntPtr.Zero,null);
            if(job!=IntPtr.Zero && SetInformationJobObject(job,9,buf,144))AssignProcessToJobObject(job,child.Handle);
        } finally { Marshal.FreeHGlobal(buf); }
    }
    static int Port() {
        var l=new TcpListener(IPAddress.Loopback,0);l.Start();
        try {return ((IPEndPoint)l.LocalEndpoint).Port;} finally {l.Stop();}
    }
    public static void Header(string path) {
        using var f=File.OpenRead(path);var head=new byte[8];f.ReadExactly(head);
        if(!path.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase) || Encoding.ASCII.GetString(head,0,4)!="GGUF" ||
           BitConverter.ToUInt32(head,4) is not (2 or 3))throw new IOException("请选择有效的 GGUF v2 或 v3 模型文件。");
    }
    public async Task Start(string file,Settings s,Machine hw,Action<string> stage,CancellationToken ct,bool vision=false) {
        if(!Machine.IsLocal(file))throw new IOException("请选择本地磁盘上的 GGUF 文件。");
        Header(file);
        var spec=s.Catalog().FirstOrDefault(x=>x.File.Equals(Path.GetFileName(file),StringComparison.OrdinalIgnoreCase));
        string projector=null;
        if(vision){
            var folder=VisionPack.Folder(s);
            if(file!=Path.Combine(folder,VisionPack.Main.File))throw new IOException("视觉模型路径无效。");
            stage("校验本地视觉模型");
            await VisionPack.Ensure(s,null,null,ct);
            projector=Path.Combine(folder,VisionPack.Projector.File);
        }else if(spec!=null) {
            stage("核对模型 SHA-256");
            await Direct.Verify(spec,file,ct);
        }
        ct.ThrowIfCancellationRequested();
        Dispose();
        var app=s.FindEngine(s.Mode=="CPU");
        // Newer LM Studio Vulkan packages can also run CPU-only with zero offloaded layers.
        if(s.Mode=="CPU" && s.Engine=="" && (vision || Path.GetFileName(file).StartsWith("Nanbeige",StringComparison.OrdinalIgnoreCase)))
            app=s.FindEngine(false);
        if(app=="")throw new IOException("未找到 llama-server.exe。请在设置中选择可信的本地引擎。");
        bool gpu=s.Mode!="CPU" && (File.Exists(Path.Combine(Path.GetDirectoryName(app),"ggml-vulkan.dll")) || s.Mode=="Vulkan");
        try{
            await Boot(file,app,gpu,hw,s,stage,ct,projector);
        }catch(Exception)when(!ct.IsCancellationRequested && gpu && s.Mode=="自动") {
            Dispose();stage("Vulkan 启动失败，尝试 CPU");
            await Boot(file,app,false,hw,s,stage,ct,projector);
        }
    }
    async Task Boot(string file,string app,bool gpu,Machine hw,Settings s,Action<string> stage,CancellationToken ct,string projector) {
        try {
            Status="正在加载";Device=gpu?"Vulkan":"CPU";FileName=file;log="";
            stage("正在加载到 "+Device);
            int port=Port();key=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            BaseUrl="http://127.0.0.1:"+port;
            var info=new ProcessStartInfo(app){WorkingDirectory=Path.GetDirectoryName(app),UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
            foreach(var arg in new[]{"-m",file,"--host","127.0.0.1","--port",port.ToString(),"-c",projector==null?s.Context.ToString():"4096","-t",hw.Threads.ToString(),
                "-np","1","-ngl",gpu?"99":"0","--no-webui","--offline","--api-key",key,"--jinja","-a","qimo"}) info.ArgumentList.Add(arg);
            if(projector!=null){
                foreach(var arg in new[]{"--mmproj",projector,"--no-warmup","--image-max-tokens","1024"})info.ArgumentList.Add(arg);
                if(!gpu)info.ArgumentList.Add("--no-mmproj-offload");
            }
            foreach(var k in info.Environment.Keys.Where(k=>k.StartsWith("LLAMA_ARG_",StringComparison.OrdinalIgnoreCase)).ToArray())info.Environment.Remove(k);
            child=new Process{StartInfo=info};
            void Capture(object sender,DataReceivedEventArgs e){
                if(string.IsNullOrWhiteSpace(e.Data))return;
                lock(gate){log+=e.Data+"\n";if(log.Length>2400)log=log[^2400..];}
            }
            child.ErrorDataReceived+=Capture;child.OutputDataReceived+=Capture;
            child.Start();Track();child.BeginErrorReadLine();child.BeginOutputReadLine();
            api=new HttpClient(new SocketsHttpHandler{UseProxy=false,AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(2)}){BaseAddress=new Uri(BaseUrl),Timeout=TimeSpan.FromMinutes(4)};
            api.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
            var clock=Stopwatch.StartNew();
            while(clock.Elapsed.TotalSeconds<180) {
                ct.ThrowIfCancellationRequested();
                if(child.HasExited) {
                    string error;
                    lock(gate){error=log.Replace(key,"***").Trim();}
                    if(error.Length>650)error=error[^650..];
                    throw new IOException("引擎退出。请检查文件、内存和引擎版本，或改用 CPU。\n"+error);
                }
                try {
                    using var req=CancellationTokenSource.CreateLinkedTokenSource(ct);req.CancelAfter(1500);
                    using var r=await api.GetAsync("/health",req.Token);
                    if(r.IsSuccessStatusCode){
                        using var auth=await api.GetAsync("/v1/models",req.Token);
                        if(auth.IsSuccessStatusCode && !child.HasExited) {Status="已就绪";return;}
                    }
                }catch(HttpRequestException){}catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
                await Task.Delay(300,ct);
            }
            throw new TimeoutException("本地引擎加载超时，请减小上下文或切换 CPU。");
        }catch{Dispose();throw;}
    }
    public async Task<string> Chat(List<Turn> messages,Action<string> emit,CancellationToken ct) {
        if(!Ready)throw new IOException("模型尚未启动或已退出。");
        var payload=JsonSerializer.Serialize(new {model="qimo",messages,temperature=0.65,top_p=0.9,max_tokens=1024,stream=true,
            stream_options=new{include_usage=true},chat_template_kwargs=new{enable_thinking=false}});
        using var req=new HttpRequestMessage(HttpMethod.Post,"/v1/chat/completions"){Content=new StringContent(payload,Encoding.UTF8,"application/json")};
        using var resp=await api.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!resp.IsSuccessStatusCode) {
            var text=await resp.Content.ReadAsStringAsync(ct);
            if(text.Contains("context",StringComparison.OrdinalIgnoreCase))throw new IOException("对话超出上下文长度，请新建对话或缩短输入。");
            throw new IOException("本地引擎返回 "+(int)resp.StatusCode+"。"+text[..Math.Min(320,text.Length)]);
        }
        using var reader=new StreamReader(await resp.Content.ReadAsStreamAsync(ct),Encoding.UTF8);
        bool truncated=false,done=false;int count=0;double speed=0;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        while(true) {
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            var line=await reader.ReadLineAsync(timeout.Token);if(line==null)break;
            if(!line.StartsWith("data:"))continue;
            string frame=line[5..].Trim();
            if(frame=="[DONE]"){done=true;break;}
            using var doc=JsonDocument.Parse(frame);var obj=doc.RootElement;
            if(obj.TryGetProperty("error",out var err))throw new IOException(err.ToString());
            if(obj.TryGetProperty("usage",out var usage)&&usage.ValueKind==JsonValueKind.Object && usage.TryGetProperty("completion_tokens",out var tokens))count=tokens.GetInt32();
            if(obj.TryGetProperty("timings",out var tm) && tm.ValueKind==JsonValueKind.Object&& tm.TryGetProperty("predicted_per_second",out var rate) && rate.ValueKind==JsonValueKind.Number)speed=rate.GetDouble();
            if(!obj.TryGetProperty("choices",out var choices)||choices.GetArrayLength()==0)continue;
            if(choices[0].TryGetProperty("finish_reason",out var finish)&&finish.GetString()=="length")truncated=true;
            if(choices[0].TryGetProperty("delta",out var delta)&&delta.TryGetProperty("content",out var content)&&content.ValueKind==JsonValueKind.String)
                emit(content.GetString());
        }
        if(!done)throw new IOException("生成连接意外中断。");
        return (count>0?$"{count} tokens":"已完成")+(speed>0?$"  ·  {speed:0.0} tokens/s":"")+(truncated?"  ·  已到长度上限":"");
    }
    public void Dispose(){
        try{if(child!=null && !child.HasExited){child.Kill();child.WaitForExit(1500);}}catch{}
        if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
        child?.Dispose();child=null;api?.Dispose();api=null;key="";BaseUrl="";Status="";FileName="";
    }
}

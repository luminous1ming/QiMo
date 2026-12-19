namespace QiMo;
partial class Desk {
    string PackFolder=>Path.Combine(cfg.Folder,"media");
    string ArtFolder=>cfg.Folder.TrimEnd('\\').Equals(@"D:\AI_model\model",StringComparison.OrdinalIgnoreCase)?@"D:\AI_model\output":Path.Combine(PackFolder,"output");
    CancellationTokenSource mediaTask;
    string artSource="MS";
    static string SourceName(string key)=>key=="MS"?"魔搭":key=="HF"?"HF 原站":"HF 镜像";
    bool generating,mediaError;
    string mediaNote="",mediaNetwork="";
    TextBlock mediaStatus,mediaLink;
    readonly Dictionary<MediaPack,string> mediaResults=new();
    void UpdateStudio(string note,string route=""){
        mediaNote=note;mediaNetwork=route;
        if(page==5 && mediaStatus!=null){mediaStatus.Text=note;mediaLink.Text=route;}
    }
    void OpenArt(string file){
        try{
            if(File.Exists(file) && Machine.IsLocal(file) && Path.GetExtension(file) is ".avi" or ".png")
                Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
        }catch(Exception ex){Warn("请在输出目录查看文件。\n"+ex.Message);}
    }
    string Manifest(MediaPack pack)=>string.Join("\n\n",pack.Files.Select((m,i)=>
        (i==0?"模型":i==1?"文本编码器":"VAE")+"   ·   "+m.GB+(MediaPack.Present(m,PackFolder)?"   ·   在本地":"")+
        "\n"+m.Repo+"\n"+m.Subdir+m.File+"\nSHA-256    "+m.Hash));
    async Task RunMedia(bool probe){
        if(mediaTask!=null)return;
        var pack=selected;
        var folder=PackFolder;
        hw.Refresh(cfg);
        bool create=!probe && pack.Complete(folder);
        var grade=pack.Assess(hw,folder,artW,artH,frames,artCpu);
        string prompt=prompts[pack.Video?1:0].Trim();
        int seed=-1;
        if(create){
            if(engine.Ready){Warn("请先保存需要的对话，在「本地对话」中点「停止模型」释放内存，再开始生成。");return;}
            if(prompt.Length==0){Warn("请填写画面描述，或点击「填入示例」。");return;}
            if(seedText.Trim().Length>0 && (!int.TryParse(seedText.Trim(),out seed)||seed<0)){Warn("种子请输入 0 至 2147483647 的整数，留空使用随机种子。");return;}
            if(hw.Disk<.5){Warn("请先腾出至少 512 MiB 磁盘空间。");return;}
            if(grade.Color!=Teal && !Ask(pack.Name+"   ·   "+grade.Label+"\n"+grade.Advice+"\n\n继续本地生成？","运行提示"))return;
        }else{
            if(download!=null || probing){Warn("请先结束当前下载或检测。");return;}
            if(hw.Card==null){Warn("未找到可用的物理网卡，不会使用代理。");return;}
            if(!probe){
                long remaining=pack.Remaining(folder);
                if(hw.Disk<remaining/Machine.GiB+.5){Warn("空间不足，请先腾出磁盘空间。");return;}
                string summary=$"{pack.Name}   ·   {grade.Label}   ·   还需下载 {remaining/1e9:0.00} GB\n{grade.Advice}\n\n";
                if(!Ask(summary+Manifest(pack)+"\n\n保存到 "+folder+"\n仅用 "+hw.Card.Name+" 直连"+SourceName(artSource)+"，失败即停。请先确认模型许可。"+
                    (artSource=="Mirror"?"\n第三方 hf-mirror.com 将获知文件名和出口地址。":""),"确认下载组件"))return;
            }
        }
        var src=mediaTask=new CancellationTokenSource();
        var watch=Stopwatch.StartNew();generating=create;mediaError=false;
        UpdateStudio(create?"正在准备生成…":probe?"正在验证直连…":"正在准备下载…");
        Render(true);
        NetworkMeter mon=null;
        try{
            if(create){
                var job=new MediaJob(pack,folder,ArtFolder,prompt,artW,artH,frames,artSteps,seed,artCpu,hw.Threads);
                var progress=new Progress<string>(msg=>{if(mediaTask==src && !shuttingDown)UpdateStudio(msg);});
                string path=await MediaEngine.Generate(job,progress,src.Token);
                mediaResults[pack]=path;
                UpdateStudio($"生成完成    ·    {watch.Elapsed.TotalSeconds:0.0} 秒    ·    {artW} × {artH}"+(pack.Video?$"    ·    {frames} 帧":""));
            }else{
                var card=hw.Card;mon=new NetworkMeter(card);
                using var direct=new Direct(card);
                string route()=>direct.Endpoint+"\n"+mon.Read();
                for(int i=0;i<pack.Files.Length;i++){
                    var m=pack.Files[i] with {Via=artSource};string part=$"组件 {i+1} / {pack.Files.Length}   ·   ";
                    src.Token.ThrowIfCancellationRequested();
                    if(probe){
                        UpdateStudio(part+"试读 "+m.File,direct.Endpoint);
                        await direct.Probe(m,src.Token);
                    }else if(MediaPack.Present(m,folder)){
                        UpdateStudio(part+"复核已有文件 "+m.File,direct.Endpoint);
                        await Direct.Verify(m,Path.Combine(folder,m.File),src.Token);
                    }else{
                        var progress=new Progress<Transfer>(data=>{
                            if(mediaTask!=src||shuttingDown)return;
                            string rate=data.Speed>0?$"    {data.Speed/1e6:0.0} MB/s":"";
                            UpdateStudio(part+data.Stage+$"    {100.0*data.Done/data.Size:0.0}%"+rate,route());
                        });
                        await direct.Download(m,folder,progress,src.Token);
                    }
                }
                UpdateStudio(probe?$"直连通过    ·    {pack.Files.Length} 个文件各试读 4 KiB":"全部组件已就绪，SHA-256 校验通过。",route());
            }
        }catch(Exception ex){
            mediaError=!src.IsCancellationRequested;
            string note=src.IsCancellationRequested?(create||probe?"已停止。":"已暂停，重新选择此模型可继续下载。"):
                Friendly(ex)+(create?"":"   ·   已停止，未切换代理。");
            UpdateStudio(note,mon?.Read()??"");
        }finally{
            generating=false;mediaTask=null;src.Dispose();hw.Refresh(cfg);
            if(!shuttingDown && reply==null && loading==null && page!=2)Render(true);
        }
    }
}

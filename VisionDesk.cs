namespace QiMo;
partial class Desk {
    Engine visualEngine;
    VisualTarget visualTarget;
    readonly DispatcherTimer visualIdle=new(){Interval=TimeSpan.FromMinutes(2)};
    CancellationTokenSource visionDownload;
    TextBlock visionStatus;
    void UnloadVision(){
        visualIdle.Stop();
        visualEngine?.Dispose();visualEngine=null;
        if(visionStatus!=null)visionStatus.Text=VisionState();
    }
    string VisionState()=>!VisionPack.Ready(cfg)?"约 1.93 GB · 下载后可在本机识别图标、颜色和位置。":
        !cfg.VisionEnabled?"视觉定位已关闭。仍可按指针位置和文字操作。":
        visualEngine?.Ready==true?"已加载 · 空闲两分钟后释放。画面只在本机处理。":
        "已安装 · 首次使用时加载。仅按描述定位时读取前台窗口。";
    async Task FetchVision(){
        if(visionDownload!=null){visionDownload.Cancel();return;}
        if(activeVoice || packJob!=null)return;
        hw.Refresh(cfg);
        if(hw.Card==null){Warn("请先连接可用的物理网卡。");return;}
        if(!Ask("从千问官方魔搭仓库直连下载 Qwen3-VL 2B 和视觉组件，约 1.93 GB。校验通过后启用本机视觉定位。\n\n"+VisionPack.Folder(cfg),"下载视觉模型"))return;
        using var work=visionDownload=new CancellationTokenSource();
        Render(true);
        try{
            await VisionPack.Ensure(cfg,hw.Card,new Progress<Transfer>(p=>{
                if(visionDownload==work && visionStatus!=null)visionStatus.Text=p.Stage+" · "+(p.Done/1e6).ToString("0")+" MB";
            }),work.Token);
            cfg.VisionEnabled=true;Save();
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!shuttingDown)Warn(Friendly(ex));}
        finally{visionDownload=null;if(page==6 && !shuttingDown && !activeVoice)Render(true);}
    }
    FrameworkElement VisionPanel(){
        var installed=VisionPack.Ready(cfg);
        visionStatus=Txt(VisionState(),12,Dim,false,true);
        var toggle=installed?Btn(cfg.VisionEnabled?"关闭视觉":"开启视觉",()=>{
            if(activeVoice)return;
            cfg.VisionEnabled=!cfg.VisionEnabled;
            if(!cfg.VisionEnabled)UnloadVision();
            Save();Render(true);
        },cfg.VisionEnabled?"line":"main"):Btn(visionDownload==null?"下载视觉模型":"暂停",()=>_=FetchVision(),"line","download");
        return Row("* a",V(Txt("屏幕定位  ·  Qwen3-VL 2B",15,Ink,true),visionStatus.Gap(0,6),
            Txt("说「点右上角那个齿轮」，核对鼠标位置后说「点击」。说「点那块」直接点击指针所在位置。",12,Dim,false,true).Gap(0,4)),toggle.Gap(10));
    }
    async Task<Engine> PrepareVision(CancellationTokenSource action){
        if(!cfg.VisionEnabled || !VisionPack.Ready(cfg))throw new IOException("请先在语音操作页下载并开启 Qwen3-VL 屏幕定位。");
        visualIdle.Stop();
        var file=Path.Combine(VisionPack.Folder(cfg),VisionPack.Main.File);
        if(visualEngine?.Ready!=true || visualEngine.FileName!=file){
            UnloadVision();
            hw.Refresh(cfg);
            if(hw.Budget<2.8)throw new IOException("可用内存不足，请先释放其他模型。");
            var fresh=visualEngine=new Engine();
            try{
                await fresh.StartVision(cfg,hw,stage=>{
                    if(voiceJob==action)UpdateSpeech("准备本地视觉模型",stage+" · 请保持窗口和鼠标不动。");
                },action.Token);
                action.Token.ThrowIfCancellationRequested();
            }catch{
                if(visualEngine==fresh)UnloadVision();
                else fresh.Dispose();
                throw;
            }
        }
        if(visionStatus!=null)visionStatus.Text=VisionState();
        visualIdle.Start();
        return visualEngine;
    }
}

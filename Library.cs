namespace QiMo;
partial class Desk {
    string counts="";
    TextBlock routeDisplay,counterDisplay;
    void Import(){
        var dlg=new OpenFileDialog {Filter="GGUF 模型文件|*.gguf",Title="选择可信的本地 GGUF 文本模型",Multiselect=false,CheckFileExists=true};
        if(dlg.ShowDialog(this)!=true)return;
        try{
            string p=dlg.FileName;
            if(!Machine.IsLocal(p))throw new IOException("请选择本地磁盘中的模型。");
            Engine.Header(p);
            if(!cfg.Imported.Contains(p,StringComparer.OrdinalIgnoreCase) && !Path.GetDirectoryName(p).Equals(cfg.Folder,StringComparison.OrdinalIgnoreCase))cfg.Imported.Add(p);
            Save();Go(1);
        }catch(Exception ex){Warn(ex.Message);}
    }
    void OpenFolder(string folder){
        try{
            if(!Machine.IsLocal(folder))throw new IOException("请选择本地磁盘目录。");
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});
        }catch(Exception ex){Warn(ex.Message);}
    }
    void ChangeFolder(){
        if(download!=null || mediaTask!=null){Warn("请先结束当前下载或媒体任务。");return;}
        var dlg=new OpenFolderDialog{Title="选择存放 GGUF 的本地目录"};
        if(Directory.Exists(cfg.Folder))dlg.InitialDirectory=cfg.Folder;
        if(dlg.ShowDialog(this)!=true)return;
        if(!Machine.IsLocal(dlg.FolderName)){Warn("请选择本地磁盘目录。");return;}
        cfg.Folder=dlg.FolderName;Save();if(cfg.WakeEnabled)RestartWake();hw.Refresh(cfg);notice="";active=null;Render(true);
    }
    void SelectEngine(){
        var dlg=new OpenFileDialog{Title="选择可信的 llama-server.exe",Filter="llama.cpp 本地服务|llama-server.exe",CheckFileExists=true};
        if(dlg.ShowDialog(this)!=true)return;
        if(!Machine.IsLocal(dlg.FileName)||!Path.GetFileName(dlg.FileName).Equals("llama-server.exe",StringComparison.OrdinalIgnoreCase)){Warn("请选择本地 llama-server.exe。");return;}
        if(!Ask("此程序将用你的 Windows 账户权限运行。请只使用可信的 llama.cpp 引擎。\n\n"+dlg.FileName,"使用此引擎"))return;
        cfg.Engine=dlg.FileName;Save();Render(true);
    }
    FrameworkElement RuntimeOptions(){
        var modes=H();foreach(var n in new[]{"自动","Vulkan","CPU"})modes.Children.Add(Btn(n,()=>{cfg.Mode=n;Save();Render(true);},cfg.Mode==n?"soft":"flat",null,13,11,6).Gap(3));
        var ctx=H();foreach(var n in new[]{2048,4096,8192})ctx.Children.Add(Btn((n/1024)+"K",()=>{cfg.Context=n;Save();Render(true);},cfg.Context==n?"soft":"flat",null,13,11,6).Gap(3));
        return Box(V(Row("* a",H(Txt("推理方式",14,Ink,true).Gap(0,0,10),modes),H(Txt("上下文",14,Ink,true).Gap(0,0,10),ctx)),
            Txt("自动模式优先使用可用的 Vulkan 引擎，启动失败时尝试 CPU。设置在下次启动模型时生效。",12.5,Dim,false,true).Gap(0,10)),
            "White",13,18,16,Rule);
    }
    async Task Launch(string file,int destination=2) {
        if(loading!=null || reply!=null)return;
        if(generating){Warn("图片或视频正在生成，请先等待本次任务结束。");return;}
        if(engine.Ready && engine.FileName==file){Go(destination);return;}
        hw.Refresh(cfg);
        var spec=cfg.Catalog().FirstOrDefault(x=>x.File.Equals(Path.GetFileName(file),StringComparison.OrdinalIgnoreCase));
        if(spec!=null && hw.Fit(spec,cfg)>=2 && !Ask(Explain(spec)+"\n\n确认继续启动？","资源提示"))return;
        if(engine.Ready && !Ask("切换模型会释放当前模型，并清空本次对话。是否继续？","切换模型"))return;
        CancelVoice();
        var src=loading=new();page=1;phase="正在准备";Render();
        try{
            await engine.Start(file,cfg,hw,msg=>{phase=msg;Render(true);},src.Token);
            history.Clear();draft="";page=destination;
        }catch(Exception e){if(!src.IsCancellationRequested && !shuttingDown)Warn(Friendly(e));}
        finally{src.Dispose();loading=null;hw.Refresh(cfg);Render();}
    }
    void Stop(){
        if(reply!=null){Warn("请先停止生成。");return;}
        if(history.Count>0 && !Ask("停止后将释放内存并清空当前对话。","停止模型"))return;
        if(activeVoice || pending!=null)CancelVoice();
        engine.Dispose();history.Clear();draft="";hw.Refresh(cfg);Go(1);
    }
    FrameworkElement Library(){
        var top=TitleBlock(pages[1],"导入外部 GGUF 只记录路径，不复制文件。",
            Btn("魔搭仓库",()=>{browsing=!browsing;Render();},"line","download").Gap(0,0,9),Btn("打开目录",()=>OpenFolder(cfg.Folder),"line","folder").Gap(0,0,9),Btn("导入 GGUF",Import,"main","add"));
        if(loading!=null)return V(TitleBlock("正在启动模型","首次加载需要一些时间。"),
            Box(Row("* a",H(Dot(),Txt(phase+" …",15,Teal,true).Gap(9)),Btn("取消",()=>loading?.Cancel())),"White",12,20,22,Rule));
        var items=V(top,browsing?Browse():null,RuntimeOptions(),Row("* a",Txt("模型文件",18,Ink,true),Btn("刷新",Refresh,"flat","refresh")).Gap(0,19,0,12));
        var files=cfg.Files().ToArray();
        if(files.Length==0){
            items.Children.Add(Box(V(Ico("cube",Teal,38).Place(HorizontalAlignment.Center),Txt("还没有本地模型",18,Ink,true).Place(HorizontalAlignment.Center).Gap(0,16),
                Txt("从推荐页下载，或导入已有的单文件 GGUF。",13,Dim).Place(HorizontalAlignment.Center).Gap(0,8),
                Btn("浏览推荐",()=>Go(0),"main","discover").Place(HorizontalAlignment.Center).Gap(0,22)),"White",13,16,54,Rule));
        }
        foreach(string f in files){
            var spec=cfg.Catalog().FirstOrDefault(m=>m.File.Equals(Path.GetFileName(f),StringComparison.OrdinalIgnoreCase));
            bool running=engine.Ready && f==engine.FileName;
            string title=spec?.Name ?? Path.GetFileNameWithoutExtension(f);long size=new FileInfo(f).Length;
            string summary=(size<1000000000?$"{size/1e6:0} MB":$"{size/1e9:0.00} GB")+"   ·   "+(spec==null?"外部模型，启动前请确认来源可信":$"{spec.Quant}   ·   预计占用 {spec.Required(cfg.Context):0.0} GiB");
            var actions=H();
            if(running)actions.Children.Add(Btn("停止模型",Stop,"warn").Help("停止运行并释放内存，保留模型文件。").Gap(0,0,8));
            else if(cfg.Imported.Contains(f))actions.Children.Add(Btn("移除",()=>{cfg.Imported.Remove(f);Save();Render(true);},"flat").Help("仅移除导入记录，保留原文件。").Gap(0,0,8));
            actions.Children.Add(Btn(running?"继续对话":"启动对话",()=>_=Launch(f),"main",running?"chat":"play"));
            var meta=V(Txt(title,17,Ink,true),Txt((running?"运行中   ·   ":"")+summary,13,running?Teal:Dim).Gap(0,6),Txt(f,12,Muted).Gap(0,6).Help(f)).Gap(0,0,10);
            items.Children.Add(Box(Row("* a",meta,actions),"White",12,18,17,Rule).Gap(0,0,0,10));
        }
        foreach(var m in cfg.Catalog().Where(m=>Partial(m)>0)){
            items.Children.Add(Box(Row("* a",Txt(m.Name+"    ·    "+(Partial(m)*100.0/m.Size).ToString("0.0")+"% 已下载",14,Ink,true),ModelAction(m)),"White",12,19,13,Rule).Gap(0,0,0,10));
        }
        items.Children.Add(Txt("模型目录    "+cfg.Folder,12.5,Dim,false,true).Gap(0,13));
        return items;
    }
    void BeginDownload(Model model) {
        if(download!=null || probing || mediaTask!=null){Warn("当前有下载、媒体或检测任务，请完成或暂停后再试。");return;}
        hw.Refresh(cfg);
        if(hw.Card==null){Go(3);Warn("尚未找到可用的物理网卡，请检查网络后刷新。");return;}
        if(File.Exists(Local(model))){Warn("已有同名文件。请到本地模型页查看，或移走不完整的文件。");return;}
        var old=cfg.Added.FirstOrDefault(m=>m.File.Equals(model.File,StringComparison.OrdinalIgnoreCase));
        if(Partial(model)>0 && !model.Same(old??Model.All.FirstOrDefault(x=>x.File.Equals(model.File,StringComparison.OrdinalIgnoreCase)))){
            Warn("已有同名临时文件，无法确认校验值一致。请先移走临时文件或更换目录。");return;
        }
        if(hw.Disk*Machine.GiB<model.Size-Partial(model)+536870912L){Warn("本地空间不足，请更换目录。");return;}
        if(!Ask(Explain(model)+"\n\n保存到  "+cfg.Folder+"\n仅使用  "+hw.Card.Name+"  ·  "+hw.Card.IP+"\n\n通过"+model.Source+"直连下载。失败即停，不回退到代理。"+(model.Via=="Mirror"?"\n第三方镜像将获知请求的文件和出口地址。校验值来自 HF 官方目录。":""),"确认下载 "+model.Name))return;
        if(old!=null)cfg.Added.Remove(old);
        if(model.Kind=="外部")cfg.Added.Add(model);
        if(old!=null || model.Kind=="外部")Save();
        _=RunDownload(model);
    }
    async Task RunDownload(Model m) {
        var src=download=new();active=m;progress=new(Partial(m),m.Size,0,"准备中");
        var monitor=new NetworkMeter(hw.Card);
        network="";counts="";notice="";failed=false;page=3;Render();
        try{
            using var d=new Direct(hw.Card);
            var report=new Progress<Transfer>(p=>{
                if(download!=src || shuttingDown)return;
                progress=p;network=d.Endpoint;counts=monitor.Read();
                if(page==3 && routeDisplay!=null){routeDisplay.Text=network;counterDisplay.Text=counts;}
                UpdateMeter();
            });
            await d.Download(m,cfg.Folder,report,src.Token);
            network=d.Endpoint;notice=m.Name+" 下载完成，SHA-256 校验通过。";
        }catch(Exception ex){failed=!src.IsCancellationRequested;notice=failed?Friendly(ex)+"  未切换代理。"+(m.Via=="HF"?"可回在线市场改选同一文件的镜像直连。":""):"已暂停，保留了 "+m.Name+" 的下载进度。";}
        finally{counts=monitor.Read();src.Dispose();download=null;hw.Refresh(cfg);if(reply==null && loading==null)Render(true);}
    }
    void UpdateMeter(){
        if(meter==null || progress==null)return;
        double fraction=Math.Clamp((double)progress.Done/progress.Size,0,1);
        ((Grid)meter.Parent).ColumnDefinitions[0].Width=new GridLength(fraction,GridUnitType.Star);
        ((Grid)meter.Parent).ColumnDefinitions[1].Width=new GridLength(1-fraction,GridUnitType.Star);
        string rate=progress.Speed>0?$"   ·   {progress.Speed/1e6:0.0} MB/s":"";
        taskNote.Text=$"{active.Source}   ·   {progress.Stage}   ·   {fraction*100:0.0}%   ·   {progress.Done/1e6:0} / {progress.Size/1e6:0} MB"+rate;
    }
    async Task Probe(){
        if(probing || download!=null)return;
        hw.Refresh(cfg);probing=true;network="";counts="";notice="";active=null;Render(true);
        try{
            using var d=new Direct(hw.Card);
            await d.Probe(Model.All[0],CancellationToken.None);
            network=string.Join("\n",d.Trace);failed=false;notice="直连测试通过，已校验 4 KB 的 GGUF 文件头。";
        }catch(Exception ex){notice=Friendly(ex)+"  未切换代理。";failed=true;}
        finally{probing=false;if(loading==null && reply==null)Render(true);}
    }
    FrameworkElement Options(){
        var view=V(TitleBlock(pages[3],"模型下载只用物理网卡，不修改系统代理、路由表或 Clash 配置。",Btn("刷新检测",Refresh,"line","refresh")));
        if(download!=null) {
            meter=Box(null,Teal,4);meter.Height=7;
            var bar=Box(Row("* *",meter,null),Pale,4);
            taskNote=Txt("",13,Dim);
            view.Children.Add(Box(V(Row("* a",Txt(active.Name,17,Ink,true),Btn("暂停下载",()=>download?.Cancel(),"line","stop")),bar.Gap(0,13,0,10),taskNote),"White",13,18,15,Rule).Gap(0,0,0,14));UpdateMeter();
        } else if(notice!=""){
            var has=active!=null && Installed(active);
            var action=has?Btn("启动对话",()=>_=Launch(Local(active)),"main","play"):
                active!=null&&Partial(active)>0?ModelAction(active):null;
            view.Children.Add(Box(Row("* a",Txt(notice,14,failed?Red:Teal,true,true).Gap(0,0,12),action),failed?"#FDEDE9":Pale,12,18,14).Gap(0,0,0,14));
        }
        var check=Btn(probing?"正在测试…":"测试魔搭直连",()=>_=Probe(),"main","shield");check.IsEnabled=!probing && download==null;
        var direct=V(Row("* a",H(Ico("shield",Teal,20),Txt("直连保护",17,Ink,true).Gap(8),Tag(hw.Tun?"检测到 TUN":"未检测到 TUN").Gap(12)),check),
            Txt("只有 HF 的目录查询可走系统代理。模型文件、试读和续传都绑定物理网卡，使用阿里公共 DNS 加密解析。每次跳转都检查 HTTPS 域名，直连失败即停。",13,Dim,false,true).Gap(0,9,0,10));
        if(hw.Cards.Length==0)direct.Children.Add(Txt("暂无可用的物理网卡，已禁止下载。",13,Red,true));
        foreach(var card in hw.Cards){
            var choose=Btn(hw.Card==card?"已选用":"选用",()=>{cfg.Interface=card.Id;Save();Refresh();},hw.Card==card?"soft":"line",null,12,13,6);
            choose.IsEnabled=download==null && !probing && mediaTask==null;
            direct.Children.Add(Box(Row("* a",V(Txt(card.Name+"   ·   "+card.IP,14,Ink,true),Txt(card.Description,12,Dim).Gap(0,3)),choose),Paper,9,13,10).Gap(0,0,0,6));
        }
        routeDisplay=Txt(string.IsNullOrEmpty(network)?"测试只取 4 KiB 文件头。要测试 HF 原站或镜像，请到在线市场选择对应文件的「测直连」。":network,12.5,Dim,false,true).Gap(0,5);
        counterDisplay=Txt(counts,12.5,Teal,false,true).Gap(0,4);
        direct.Children.Add(routeDisplay);
        if(download!=null || counts!="")direct.Children.Add(counterDisplay);
        view.Children.Add(Box(direct,"White",13,19,17,Rule));
        var parts=cfg.Catalog().Where(m=>Partial(m)>0 && m!=active).ToArray();
        foreach(var m in parts)view.Children.Add(Box(Row("* a",Txt(m.Name+"    ·    已暂停",14,Ink,true),ModelAction(m)),"White",12,18,12,Rule).Gap(0,12));
        view.Children.Add(Box(Row("* a",V(Txt("模型目录",16,Ink,true),Txt(cfg.Folder,13,Dim).Gap(0,7).Help(cfg.Folder),Txt("更换目录不会移动已有文件。",12,Dim).Gap(0,5)).Gap(0,0,10),
            H(Btn("打开",()=>OpenFolder(cfg.Folder),"flat","folder").Gap(0,0,6),Btn("更换目录",ChangeFolder))),"White",12,19,16,Rule).Gap(0,14));
        string app=cfg.FindEngine(cfg.Mode=="CPU");
        view.Children.Add(Box(V(Row("* a",Txt("llama.cpp 推理引擎",16,Ink,true),H(cfg.Engine!=""?Btn("自动查找",()=>{cfg.Engine="";Save();Render(true);},"flat"):null,Btn("选择引擎",SelectEngine))),
            Txt(app==""?"尚未发现 llama-server.exe，请手动选择。":app,12.5,app==""?Red:Dim,false,true).Gap(0,6),
            Txt("只监听本机 127.0.0.1，退出栖模后自动停止。",12.5,Dim).Gap(0,6)),"White",12,19,16,Rule).Gap(0,14));
        view.Children.Add(RuntimeOptions().Gap(0,14));
        return view;
    }
}

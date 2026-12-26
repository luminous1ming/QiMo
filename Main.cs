using System.Windows.Media.Imaging;
namespace QiMo;
partial class Desk:Window {
    readonly Settings cfg=Settings.Read();
    readonly Machine hw=new();
    readonly Engine engine=new();
    readonly string[] pages={"模型推荐","本地模型","本地对话","下载与设置","在线模型市场","生图与视频","语音操作"};
    readonly string[] glyphs={"discover","cube","chat","settings","store","photo","mic"};
    string filter="全部",notice="",network="",phase="";
    int page;
    bool failed=false,shuttingDown=false,probing=false;
    string draft="";
    CancellationTokenSource download,loading,reply;
    Transfer progress;
    Model active;
    TextBlock taskNote;
    Border meter;
    Grid shell=new();
    ScrollViewer outer,conversation;
    public Desk(string historyDir=null){
        if(historyDir!=null)cfg.WakeEnabled=false; // Isolated checks never start a live microphone.
        book=new ChatBook(historyDir??Path.Combine(Settings.Home,"chats"));
        Title="栖模   ·   QiMo 1.8";Background=B(Paper);FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=14;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);UseLayoutRounding=true;
        var area=SystemParameters.WorkArea;
        Width=Math.Min(1180,area.Width*.94);Height=Math.Min(824,area.Height*.93);MinWidth=900;MinHeight=550;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        if(area.Width<930 || area.Height<605)WindowState=WindowState.Maximized;
        try{
            var exe=Environment.GetEnvironmentVariable("QIMO_LAUNCHER");
            if(File.Exists(exe)){
                using var icon=System.Drawing.Icon.ExtractAssociatedIcon(exe);
                Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            }
        }catch{}
        hw.Refresh(cfg);
        Content=shell;Render();
        SourceInitialized+=(o,e)=>InitVoice();
        Closing+=(o,e)=>{shuttingDown=true;PersistInterrupted();CloseVoice();CancelMarket();download?.Cancel();mediaTask?.Cancel();reply?.Cancel();loading?.Cancel();engine.Dispose();};
    }
    public static string Friendly(Exception e) => e is OperationCanceledException?"连接超时，请稍后重试。":e.Message;
    void Warn(string s)=>MessageBox.Show(this,s,"栖模",MessageBoxButton.OK,MessageBoxImage.Information);
    bool Ask(string s,string title)=>MessageBox.Show(this,s,title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    void Save(){try{cfg.Save();}catch(Exception e){Warn("设置无法保存。\n"+e.Message);}}
    void Go(int p){
        if(reply!=null){if(p!=2)Warn("请先停止本次生成，再切换页面。");return;}
        if(loading!=null){Warn("请等待加载完成，或先取消加载。");return;}
        if(page==6 && p!=6)CancelVoice();
        page=p;
        if(p==5)hw.Refresh(cfg);
        if(p==4 && !marketLoaded && catalogJob==null){_=LoadMarket(false);return;}
        Render();
    }
    void Refresh(){hw.Refresh(cfg);if(download==null){network="";counts="";if(active==null)notice="";}Render(true);}
    void Render(bool keep=false) {
        if(shuttingDown || reply!=null)return;
        double scroll=keep?outer?.VerticalOffset??0:0;
        taskNote=null;meter=null;
        var main=page switch {0=>Home(),1=>Library(),2=>ChatRoom(),4=>Market(),5=>Studio(),6=>VoicePage(),_=>Options()};
        outer=page==2?null:Scroll(main.Gap(30,25,30,28));
        shell.Children.Clear();shell.Children.Add(Row("194 *",Sidebar(),(UIElement)outer??main.Gap(30,25,30,26)));
        if(scroll>0)outer?.ScrollToVerticalOffset(scroll);
    }
    FrameworkElement Sidebar(){
        var nav=V(H(Logo(),V(Txt("栖模",20,Ink,true),Txt("Q I M O",10,Dim,true)).Gap(10)).Gap(9,0,0,22));
        nav.Children.Add(Txt("工作台",12,Muted).Gap(13,0,0,9));
        foreach(int i in new[]{0,4,1,2,6,5,3}){
            int p=i;
            var b=Btn(pages[i]+(i==5&&mediaTask!=null?"  ···":""),()=>Go(p),page==i?"active":"flat",glyphs[i],15,14,10);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Gap(0,0,0,5);nav.Children.Add(b);
        }
        var bottom=V();
        wakeNav=Txt("语音唤醒 · "+wakeState,12,Teal,true);
        if(cfg.WakeEnabled)bottom.Children.Add(H(Ico("mic",Teal,16),wakeNav.Gap(7)).Gap(6,0,0,12));
        if(engine.Ready || loading!=null)bottom.Children.Add(V(H(Dot(),Txt(loading!=null?"正在加载":"模型运行中",12,Teal,true).Gap(7)),
            Txt(loading!=null?phase:engine.Name,12,Dim).Gap(0,6)).Gap(10,0,6,20));
        if(active!=null && download!=null)bottom.Children.Add(Btn("查看下载进度",()=>Go(3),"soft","download",12,8,9).Gap(0,0,0,15));
        bottom.Children.Add(Line());
        bottom.Children.Add(H(Ico("shield",Teal,17),Txt("模型下载仅限直连",12,Teal,true).Gap(6)).Gap(6,17,0,7));
        bottom.Children.Add(Txt(hw.Card==null?"等待连接物理网卡":hw.Card.Name+"  ·  "+(hw.Tun?"已检测到 TUN":"未检测到 TUN"),11.5,Muted).Gap(7));
        bottom.Children.Add(Txt("QiMo    /    1.8",11,Muted).Gap(7,12));
        var panel=Box(Col("* a",Scroll(nav),bottom),"White",0,15,20,Rule);panel.BorderThickness=new(0,0,1,0);
        return panel;
    }
    Grid TitleBlock(string title,string sub,params UIElement[] buttons)=>Row("* a",V(Txt(title,25,Ink,true),Txt(sub,13,Dim,true,false).Gap(0,6)).Gap(0,0,10),H(buttons)).Gap(0,0,0,21);
    FrameworkElement Hardware(){
        FrameworkElement Item(string icon,string title,string value,string tip) {
            var t=V(H(Ico(icon,Teal,16),Txt(title,12,Dim).Gap(7)),Txt(value,15,Ink,true).Gap(0,7)).Gap(17,14,7,15);return t.Help(tip);
        }
        FrameworkElement Sep()=>new Border{Width=1,Height=42,Background=B(Rule)}.Center();
        return Box(Row("1.1* 1 * 1 1.05* 1 .86*",Item("cpu","处理器",hw.Cpu,$"{hw.Cpu} · {Environment.ProcessorCount} 个逻辑处理器"),Sep(),
            Item("gpu",hw.Shared?"显卡 · 共享内存":"显卡",hw.Gpu,hw.Shared?"共享系统内存，不重复计算显存。":$"独立显存约 {hw.Vram:0.0} GiB"),Sep(),
            Item("ram","可用 / 总内存",$"{hw.Free:0.0} / {hw.Total:0.0} GiB",$"预留 {hw.Reserve:0.0} GiB 后，可用预算 {hw.Budget:0.0} GiB。"),Sep(),
            Item("disk",(hw.Drive??"").TrimEnd('\\')+" 可用空间",$"{hw.Disk:0.0} GiB",cfg.Folder)),"White",13,0,0,Rule);
    }
    string Local(Model m)=>Path.Combine(cfg.Folder,m.File);
    bool Installed(Model m){
        if(!File.Exists(Local(m)) || new FileInfo(Local(m)).Length!=m.Size)return false;
        var known=cfg.Catalog().FirstOrDefault(f=>f.File.Equals(m.File,StringComparison.OrdinalIgnoreCase));
        return known!=null && known.Same(m);
    }
    long Partial(Model m)=>File.Exists(Local(m)+".part")?new FileInfo(Local(m)+".part").Length:0;
    Button ModelAction(Model m,bool big=false) {
        bool ready=Installed(m),busy=m.Same(active) && download!=null;
        string text=ready?"启动对话":busy?"查看进度":Partial(m)>0?"继续下载":"直连下载";
        if(big && !ready && !busy)text+="   ·   "+m.GB;
        var b=Btn(text,()=>{if(ready)_=Launch(Local(m));else if(busy)Go(3);else BeginDownload(m);},big?"main":ready?"soft":"line",ready?"play":"download",13,big?18:12,big?10:7);
        if(!big)b.MinWidth=108;return b;
    }
    FrameworkElement Home(){
        var top=TitleBlock(pages[0],"根据本机可用内存、显卡和磁盘空间匹配 GGUF 模型。",
            Btn("重新检测",Refresh,"line","refresh").Gap(0,0,10),Btn("进入在线市场",()=>Go(4),"main","store"));
        var hero=hw.Pick(cfg,filter);var fit=hw.Fit(hero,cfg);
        var canvas=new Grid{MinHeight=192};
        canvas.Children.Add(new Landscape());
        var heroTag=H(Ico("star",Teal,16),Txt(fit>=2?"当前筛选  ·  "+hw.Label(hero,cfg):filter=="全部"?"本机首选":filter+"推荐",13,Teal,true).Gap(6));
        string summary=hero.Description;
        if(fit==3)summary="本机当前可用内存不足，请关闭部分应用或选择更小的模型。";
        var main=V(heroTag, H(Txt(hero.Name,28,"#0B3B35",true),Tag(hero.Quant,Teal,"#EBFCF4").Gap(13,4)).Gap(0,4),
            Txt(summary,13.5,"#335952",false,true).Gap(0,3,0,14),
            H(ModelAction(hero,true),Btn("适配详情",()=>Detail(hero),"link",null,13,12,9).Gap(6)));
        canvas.Children.Add(main.Place(HorizontalAlignment.Left).Gap(24,16,0,16));
        main.MaxWidth=490;
        var chips=H();foreach(var kind in new[]{"全部","通用","轻量","编程","推理"}){
            var b=Btn(kind,()=>{filter=kind;Render();},filter==kind?"active":"flat",null,13,13,6);
            chips.Children.Add(b.Gap(4));
        }
        var headings=Row("* a",H(Txt("模型目录",18,Ink,true),Txt("  /  "+Model.All.Count(m=>filter=="全部"||m.Kind==filter),13,Muted).Gap(3,3)),chips).Gap(0,23,0,13);
        const string cols="2.35* .85* 1.05* .93* 112";
        var rows=V(Box(Row(cols,Txt("模型  /  用途",12,Dim),Txt("文件大小",12,Dim),Txt("预计占用",12,Dim).Help($"按 {cfg.Context} tokens 上下文估算，实际占用可能有差异。"),Txt("适配度",12,Dim),Txt("操作",12,Dim).Place(HorizontalAlignment.Center)),"#F9FBFA",11,17,12));
        var models=Model.All.Where(m=>filter=="全部"||m.Kind==filter).OrderBy(m=>m==hero?-1:hw.Fit(m,cfg)).ToArray();
        foreach(var m in models){
            var grade=hw.Fit(m,cfg);
            string color=grade switch{0=>Teal,1=>"#336498",2=>Gold,_=>Red};
            string marker=m.Kind=="编程"?"</>":m.Name[..1];
            var monogram=Box(Txt(marker,marker.Length>1?13:17,m.Kind=="推理"?"#3262BA":m.Kind=="编程"?"#095F63":m.Kind=="轻量"?"#946329":"#5956A5",true).Place(HorizontalAlignment.Center),
                m.Kind=="推理"?"#E5EEFF":m.Kind=="编程"?"#DFF2F0":m.Kind=="轻量"?"#FBF1D9":"#F0EDFE",10);
            monogram.Width=38;monogram.Height=38;
            var name=Row("a *",monogram,V(Txt(m.Name,14,Ink,true),Txt(m.Kind+"   ·   "+m.Quant,11.5,Muted).Gap(0,3)).Gap(11,0,4)).Center();
            name.Cursor=Cursors.Hand;name.MouseLeftButtonUp+=(o,e)=>Detail(m);name.Help(m.Description+"\n点击查看适配详情");
            var row=Row(cols,name,Txt(m.GB,13,Ink),Txt($"{m.Required(cfg.Context):0.0} GiB",13,Ink),
                        H(Dot(color),Txt(hw.Label(m,cfg),12.5,color,true).Gap(6)),ModelAction(m));
            rows.Children.Add(Line());rows.Children.Add(row.Gap(17,13,17,13));
        }
        return V(top,Hardware(),canvas.Gap(0,17),headings,Box(rows,"White",13,0,0,Rule),Txt($"估算基于 {cfg.Context} tokens 上下文，已为系统预留 {hw.Reserve:0.0} GiB。点击模型名称查看来源和适配原因。",12,Dim,false,true).Gap(2,12));
    }
    string Explain(Model m) {
        int fit=hw.Fit(m,cfg);
        string desc=fit switch{0=>"当前的内存余量较充足。",1=>"内存预算足够，实际速度取决于内存带宽与推理后端。",2=>"运行时可能响应较慢，建议关闭其他占用内存的程序。",_=>"当前内存预算不足，建议先选更小的模型。"};
        return $"{m.Description}\n\n权重 {m.GB}  ·  {m.Quant}  ·  上下文 {cfg.Context} tokens\n预计占用约 {m.Required(cfg.Context):0.0} GiB，包含权重、缓存与运行开销。\n当前可用 {hw.Free:0.0} GiB，预留 {hw.Reserve:0.0} GiB 后预算 {hw.Budget:0.0} GiB。\n"+(hw.Shared?"核显与系统共用内存。":"")+desc+"\n\n"+m.Source+"  ·  "+m.Repo+"\n"+m.Subdir+m.File;
    }
    void Detail(Model m)=>Warn(m.Name+"  ·  "+hw.Label(m,cfg)+"\n\n"+Explain(m)+"\n\nSHA-256\n"+m.Hash);
}

namespace QiMo;

partial class Desk {
    string marketSource="HF",marketSort="为我推荐",marketText="",marketSearch="",marketNext="",marketError="",marketTime="";
    string pickedRepo="",pickedSource="",pathMode="自动",testResult="",repoError="";
    bool fitOnly=true,marketLoaded=false,testFailed;
    int shown=12,fileCount=14;
    double listOffset;
    CancellationTokenSource catalogJob;
    List<MarketItem> online=new();
    List<Model> variants=new(),companion=new();
    static string Short(long n)=>n>=100000000?$"{n/1e8:0.#}亿":n>=10000?$"{n/1e4:0.#}万":n.ToString("N0");
    void PaintMarket(bool same=false){if(page==4 && !shuttingDown)Render(same);}
    void CancelMarket(){var previous=catalogJob;catalogJob=null;previous?.Cancel();}
    void Fetch(bool more=false) {
        var typed=marketText.Trim();
        try{
            var pair=MarketApi.Address(typed,marketSource);
            if(pair.repo!=""){_=PickRepo(pair.repo,pair.provider);return;}
        } catch(Exception e){marketError=e.Message;PaintMarket();return;}
        if(!more && marketSearch!=typed){fitOnly=false;if(typed!="")marketSort="下载最多";}
        if(more && marketSearch!=typed)more=false;
        marketSearch=typed;
        _=LoadMarket(more);
    }
    async Task LoadMarket(bool more) {
        CancelMarket();var job=catalogJob=new CancellationTokenSource(TimeSpan.FromSeconds(34));
        string provider=marketSource,sort=marketSort,query=marketSearch;
        hw.Refresh(cfg);marketError="";pickedRepo="";marketLoaded=true;
        if(!more){online.Clear();shown=12;marketNext="";marketTime="";}
        PaintMarket(more);
        try{
            async Task<Listings> Get(string order,string next)=>await MarketApi.Search(query,order,provider,next,hw.Card,job.Token);
            var first=await Get(sort,more?marketNext:"");
            if(catalogJob!=job)return;
            var list=first.Items;
            if(sort=="为我推荐"&&!more && query==""){
                try{var others=await Get(provider=="HF"?"下载最多":"最近更新",""); list.AddRange(others.Items);}
                catch(Exception)when(!job.IsCancellationRequested){}
            }
            if(catalogJob!=job)return;
            marketNext=first.Next;marketTime=DateTime.Now.ToString("HH:mm");
            online=online.Concat(list).DistinctBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).ToList();
            if(more)shown+=12;
        }catch(Exception e){if(catalogJob==job)marketError=Friendly(e);}
        finally{if(catalogJob==job){catalogJob=null;PaintMarket(more);}job.Dispose();}
    }
    async Task PickRepo(string repo,string provider){
        if(pickedRepo=="")listOffset=outer?.VerticalOffset??0;
        CancelMarket();var job=catalogJob=new CancellationTokenSource(TimeSpan.FromSeconds(32));
        pickedRepo=repo;pickedSource=provider;repoError="";testResult="";variants=new();companion=new();pathMode="自动";fileCount=14;
        hw.Refresh(cfg);PaintMarket();
        try{
            async Task<List<Model>> Scope(){
                using var wire=new Direct(hw.Card);
                return await wire.Repository(repo,job.Token);
            }
            if(provider=="HF"){
                var files=await MarketApi.HuggingFiles(repo,job.Token);
                if(catalogJob!=job)return;
                variants=files;PaintMarket();
                if(hw.Card!=null) {
                    try{
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
                        timeout.CancelAfter(8500);
                        using var wire=new Direct(hw.Card);
                        var list=await wire.Repository(repo,timeout.Token);
                        if(catalogJob==job)companion=list;
                    }catch{}
                }
            } else {
                var items=await Scope();if(catalogJob==job)variants=items;
            }
        }catch(Exception e){if(catalogJob==job)repoError=Friendly(e);}
        finally{if(catalogJob==job){catalogJob=null;PaintMarket(true);}job.Dispose();}
    }
    void BackToMarket(){
        CancelMarket();pickedRepo="";PaintMarket();outer?.ScrollToVerticalOffset(listOffset);
    }
    FrameworkElement Market(){
        if(pickedRepo!="")return RepositoryPanel();
        var host=H();
        foreach(string source in new[]{"HF","MS"}){
            string key=source;
            host.Children.Add(Btn(source=="HF"?"Hugging Face":"魔搭",()=>{
                if(marketSource==key)return;
                marketSource=key;marketText=marketSearch;marketSort=marketSearch==""?"为我推荐":"下载最多";fitOnly=marketSearch=="";Fetch();
            },source==marketSource?"active":"flat",null,13,13,8).Gap(2));
        }
        var title=TitleBlock("在线模型市场","按本机内存和上架时间选 GGUF 对话模型。",Btn("生图与视频",()=>Go(5),"soft","photo",13,10,9).Gap(0,0,10),Box(host,"White",11,4,4,Rule));
        var search=new TextBox{Text=marketText,MaxLength=300,BorderThickness=new Thickness(0),Padding=M(0,6),FontSize=14,Foreground=B(Ink),Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center};
        var hint=Txt("搜索模型、作者，或粘贴模型仓库链接",14,Muted);
        hint.IsHitTestVisible=false;
        var field=new Grid();field.Children.Add(hint);field.Children.Add(search);
        void Hint()=>hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        Hint();
        search.TextChanged+=(o,e)=>{marketText=search.Text;Hint();};
        search.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Fetch();}};
        var bar=Box(Row("a * a a",Ico("search",Dim,19).Gap(6,0,12),field,Btn("清空",()=>{marketText="";marketSearch="";marketSort="为我推荐";fitOnly=true;Fetch();},"flat",null,12,10,5),
            Btn("搜索",()=>Fetch(),"main",null,14,23,8).Gap(7)),"White",13,10,8,"#C6D8D2");
        var tabs=H();
        foreach(string opt in marketSource=="HF"?new[]{"为我推荐","最新上架","最近更新","下载最多"}:new[]{"为我推荐","最近更新","下载最多"}){
            tabs.Children.Add(Btn(opt,()=>{marketSort=opt;fitOnly=opt=="为我推荐";marketText=marketSearch;_=LoadMarket(false);},marketSort==opt?"active":"flat",null,13,11,7).Gap(0,0,4));
        }
        var fits=Btn(fitOnly?"仅看适配  ✓":"仅看适配",()=>{fitOnly=!fitOnly;shown=12;PaintMarket();},fitOnly?"soft":"line",null,13,11,7);
        var controls=Row("* a",tabs,H(fits,Btn("",()=>{marketText=marketSearch;_=LoadMarket(false);},"line","refresh",13,9,8).Gap(8).Help("重新获取在线目录"))).Gap(0,16,0,13);
        var items=online.Where(x=>!fitOnly || x.Tier(hw)<=1 && !hw.CheckBackend(x.Id));
        if(marketSort=="为我推荐")items=items.OrderByDescending(x=>x.Score(hw));
        var current=items.ToList();
        string info=(marketSource=="HF"?"HF 目录可走系统代理":"魔搭目录直连")+"    ·    模型文件只走物理网卡";
        var badge=Box(Row("a * a",Ico("shield",Teal,17).Gap(0,0,7),Txt(info,12.5,Teal,true),
            Txt(marketTime==""?"":$"{marketTime}  取回 {online.Count} 个仓库",12,Teal)),Pale,9,13,10);
        var view=V(title,bar,controls,badge);
        if(marketError!="")view.Children.Add(Box(Txt(marketError+"  可以换个来源，或在「模型推荐」中浏览离线目录。",13,Red,false,true),"#FBECE8",10,13,12).Gap(0,12));
        if(current.Count>0){
            string by=marketSort=="为我推荐"?"综合仓库新鲜度、热度与本机内存排序":marketSort=="最新上架"?"按仓库创建时间排序":"按"+(marketSort=="最近更新"?"仓库更新时间":"平台下载量")+"排序";
            var desc=Row("* a",Txt(by,13,Dim),Txt("参数量与适配度为初估，展开后看文件大小",12,Dim)).Gap(1,16,1,10);
            view.Children.Add(desc);
            var body=V();int i=0;
            foreach(var item in current.Take(shown)){
                if(i++!=0)body.Children.Add(Line());
                body.Children.Add(MarketRow(item));
            }
            view.Children.Add(Box(body,"White",13,0,0,Rule));
        }else if(catalogJob==null&&marketError==""){
            view.Children.Add(Box(V(Txt(fitOnly?"这批仓库中暂无匹配项":"未找到公开的 GGUF 文本仓库",17,Ink,true).Place(HorizontalAlignment.Center),
                Txt(fitOnly?"关闭「仅看适配」可显示参数未知和内存紧张的模型。":"请尝试更短的关键词或输入完整仓库名。",13,Dim).Place(HorizontalAlignment.Center).Gap(0,8)),"White",12,15,32,Rule).Gap(0,16));
        }
        if(catalogJob!=null)view.Children.Add(Btn("读取目录中…   取消",()=>{CancelMarket();marketLoaded=online.Count>0;PaintMarket(true);},"soft").Place(HorizontalAlignment.Center).Gap(0,22));
        else if(shown<current.Count||marketNext!=""){
            view.Children.Add(Btn(shown<current.Count?"显示更多":"加载下一批",()=>{if(shown<current.Count){shown+=12;PaintMarket(true);}else{marketText=marketSearch;Fetch(true);}},"line",null,13,24,9).Place(HorizontalAlignment.Center).Gap(0,16));
        }
        view.Children.Add(Txt("仓库日期仅表示该量化版本在平台上的创建或更新时间。内容来自第三方，请确认作者与许可。",12,Dim,false,true).Gap(0,14));
        return view;
    }
    FrameworkElement MarketRow(MarketItem item){
        string color=item.Tier(hw) switch{0=>Teal,1=>Gold,2=>Muted,_=>Red};
        var name=Txt(item.Title,15,Ink,true).Help(item.Id);
        var by=Txt(item.Author+"    ·    "+item.Date(marketSort=="最近更新" || marketSource=="MS" && marketSort=="下载最多"),12,Dim).Gap(0,4);
        var block=V(name,by).Gap(0,0,9);
        var icon=Box(Txt(item.Title[..1].ToUpperInvariant(),18,Teal,true).Place(HorizontalAlignment.Center),Pale,10);
        icon.Width=39;icon.Height=39;
        var count=V(Txt(Short(item.Downloads),14,Ink,true),Txt("下载量",11.5,Dim).Gap(0,4));
        bool check=hw.CheckBackend(item.Id);
        var fit=V(Txt(item.ScaleLabel,13,Ink,true),Txt(check?"检查引擎":new[]{"内存充足","建议短上下文","参数未知","内存紧张"}[item.Tier(hw)],12,check?Gold:color).Gap(0,4));
        var row=Row("52 * 92 104 100",icon.Center(),block,count,fit,Btn("选文件",()=>_=PickRepo(item.Id,item.Provider),"line","next",13,8,8)).Gap(16,14,16,14);
        block.Cursor=Cursors.Hand;block.MouseLeftButtonUp+=(o,e)=>_=PickRepo(item.Id,item.Provider);
        return row;
    }
    Model Routed(Model m){
        if(m.Via=="MS")return m;
        return pathMode switch{
            "原站"=>m,
            "镜像"=>m with {Via="Mirror"},
            _=>MarketApi.Twin(m,companion)??m with{Via="Mirror"}
        };
    }
    async Task TestFile(Model m){
        if(catalogJob!=null || download!=null || probing)return;
        var job=catalogJob=new CancellationTokenSource(TimeSpan.FromSeconds(32));
        testResult="测试 "+m.Source+" · "+m.File;testFailed=false;PaintMarket();
        try{
            hw.Refresh(cfg);
            using var d=new Direct(hw.Card);
            string arch=await d.Probe(m,job.Token);
            if(catalogJob!=job)return;
            testResult=m.Quant+" 直连通过  ·  "+(arch!=""?"架构 "+arch+"  ·  ":"")+"已验证 4 KiB 文件头，未加载权重。\n"+d.Endpoint;
        }catch(Exception e){if(catalogJob==job){testFailed=true;testResult=m.Source+" 测试失败。"+Friendly(e)+"  未使用代理下载。";}}
        finally{if(catalogJob==job){catalogJob=null;PaintMarket(true);}job.Dispose();}
    }
    FrameworkElement RepositoryPanel(){
        bool hf=pickedSource=="HF";
        var v=V(Row("* a",Btn("‹  返回市场",BackToMarket,"link",null,14,1,6).Place(HorizontalAlignment.Left),
            Tag(hf?"Hugging Face":"魔搭 ModelScope")).Gap(0,0,0,13),
            Txt(pickedRepo,21,Ink,true,true),Txt($"可用预算 {hw.Budget:0.0} GiB    ·    上下文 {cfg.Context} tokens    ·    仅单文件 GGUF，下载后验证 SHA-256",13,Dim,false,true).Gap(0,7,0,16));
        if(repoError!=""){
            v.Children.Add(Box(Txt(repoError,14,Red,false,true),"#FDEFE9",10,16,14));
            v.Children.Add(H(Btn("重新查询",()=>_=PickRepo(pickedRepo,pickedSource),"line","refresh"),Btn(hf?"查找魔搭同名仓库":"查找 HF 同名仓库",()=>_=PickRepo(pickedRepo,hf?"MS":"HF"),"main").Gap(10)).Gap(0,16));return v;
        }
        if(variants.Count==0){v.Children.Add(Txt("正在读取仓库文件和校验值…",14,Teal,true));return v;}
        if(hw.CheckBackend(pickedRepo))v.Children.Add(Box(Txt("当前引擎可能不支持这一架构。下载前请查看发布者的引擎版本要求，必要时在设置里选择新版 llama-server。",13,Gold,false,true),"#FFF3DF",10,13,11).Gap(0,0,0,13));
        var buttons=H();
        if(hf){
            foreach(var mode in new[]{"自动","原站","镜像"}){
                var b=Btn(mode=="自动"?"优先魔搭同文件":mode=="原站"?"HF 原站":"HF 镜像",()=>{pathMode=mode;testResult="";PaintMarket(true);},mode==pathMode?"active":"flat",null,13,11,7);
                b.IsEnabled=catalogJob==null;
                buttons.Children.Add(b.Gap(3));
            }
        }
        string desc=!hf?"通过魔搭直接下载。若连接失败，将保留进度并停止。":pathMode switch {
            "原站"=>"仅直连 huggingface.co 和官方存储站。原站不可达时停止，可手动改选镜像。",
            "镜像"=>"使用第三方 hf-mirror.com 入口。所有跳转均直连，文件按 HF 原始 SHA-256 校验。",
            _=>"同名、大小和 SHA-256 全部一致时走魔搭，否则走第三方 hf-mirror.com。每个文件均标出实际来源。"
        };
        v.Children.Add(Box(V(Row("* a",H(Ico("shield",Teal,18),Txt("仅直连",14,Teal,true).Gap(7)),buttons),
            Txt(desc,12.5,Dim,false,true).Gap(0,8)),"White",12,16,14,Rule));
        if(catalogJob!=null && testResult=="")v.Children.Add(Txt("正在核对魔搭同名仓库…",13,Teal).Gap(0,12));
        if(testResult!="")v.Children.Add(Box(Txt(testResult,12.5,testFailed?Red:Teal,false,true),testFailed?"#FDEFE9":Pale,9,13,10).Gap(0,12));
        var rows=V();int i=0;
        foreach(var file in variants.Take(fileCount)){
            var m=Routed(file);if(i++!=0)rows.Children.Add(Line());
            string label=m.Via=="HF"?"HF 原站":m.Via=="MS"?"魔搭":"HF 镜像";
            var test=Btn("测直连",()=>_=TestFile(m),"flat",null,13,9,7);
            var action=ModelAction(m);test.IsEnabled=catalogJob==null && download==null && !probing;
            action.IsEnabled=catalogJob==null;
            var title=Txt(m.File,13.5,Ink,true).Help(m.File+"\nSHA-256  "+m.Hash);
            var text=V(title,Txt(label+"    ·    "+m.Quant+"    ·    预计占用 "+m.Required(cfg.Context).ToString("0.0")+" GiB",12,Dim).Gap(0,5)).Gap(0,0,10);
            text.Cursor=Cursors.Hand;text.MouseLeftButtonUp+=(o,e)=>Detail(m);
            rows.Children.Add(Row("* 92 73 110",text,V(Txt(m.GB,13,Ink,true),Txt(hw.Label(m,cfg),12,hw.Fit(m,cfg)<2?Teal:Gold).Gap(0,4)),test,action).Gap(15,13,15,13));
        }
        v.Children.Add(Txt($"可选文件   /   {variants.Count}",16,Ink,true).Gap(0,19,0,10));
        v.Children.Add(Box(rows,"White",12,0,0,Rule));
        if(variants.Count>fileCount)v.Children.Add(Btn("显示更多量化版本",()=>{fileCount+=14;PaintMarket(true);}).Place(HorizontalAlignment.Center).Gap(0,14));
        v.Children.Add(Txt("优先列出 Q4_K_M 等常用版本。适配度只估算内存。架构、量化方式或聊天模板仍需本地引擎支持。",12,Dim,false,true).Gap(0,14));
        return v;
    }
}

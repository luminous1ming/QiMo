namespace QiMo;
partial class Desk {
    bool browsing,searching;
    string repoInput="",repoHint="";
    List<Model> results=new();
    FrameworkElement Browse(){
        var box=new TextBox{Text=repoInput,FontSize=14,Padding=M(10,8),BorderThickness=new Thickness(1),BorderBrush=B(Rule),Foreground=B(Ink),IsEnabled=!searching,VerticalContentAlignment=VerticalAlignment.Center};
        box.TextChanged+=(o,e)=>repoInput=box.Text;
        box.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;_=Lookup();}};
        var query=Btn(searching?"正在查询…":"直连查询",()=>_=Lookup(),"main");query.IsEnabled=!searching;
        var block=V(Row("* a",Txt("从魔搭社区下载",17,Ink,true),Btn("收起",()=>{browsing=false;Render(true);},"flat")),
            Txt("输入公开模型仓库名或魔搭模型主页链接。只列出带校验值的单文件 GGUF 主模型。",13,Dim,false,true).Gap(0,5),
            Row("* a",box.Gap(0,0,10),query).Gap(0,12),
            H(Txt("试试",12,Dim),Btn("Nanbeige/Nanbeige4.3-3B-GGUF",()=>{box.Text="Nanbeige/Nanbeige4.3-3B-GGUF";box.Focus();},"link",null,12,7,5)).Gap(0,3));
        if(repoHint!="")block.Children.Add(Txt(repoHint,13,Dim,false,true).Gap(0,5));
        if(results.Count>0) {
            var rows=V();
            foreach(var m in results) {
                rows.Children.Add(Line().Gap(0,6,0,6));
                rows.Children.Add(Row("* 95 a",Txt(m.File,13,Ink,true).Help(m.File),Txt(m.GB,13,Dim),ModelAction(m)).Gap(0,0,7));
            }
            var list=Scroll(rows);list.MaxHeight=256;block.Children.Add(list.Gap(0,5));
        }
        return Box(block,"White",13,19,15,Rule).Gap(0,0,0,14);
    }
    async Task Lookup(){
        if(searching)return;
        hw.Refresh(cfg);searching=true;repoHint="";results.Clear();Render(true);
        try{
            using var d=new Direct(hw.Card);
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(28));
            results=await d.Repository(repoInput,stop.Token);
            repoHint="已找到 "+results.Count+" 个文件，优先列出 Q4_K_M。请选择你信任的文本模型。";
        } catch(Exception e){repoHint=Friendly(e);}
        finally {searching=false;if(page==1 && loading==null && browsing)Render(true);}
    }
}

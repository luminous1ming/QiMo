using System.Windows.Media.Imaging;
namespace QiMo;
partial class Desk {
    MediaPack selected=MediaPack.All[0];
    int artW=512,artH=512,frames=17,artSteps=MediaPack.All[0].Steps;
    bool artCpu;
    string seedText="";
    readonly string[] prompts={"",""};
    void PickPack(MediaPack pack){
        if(mediaTask!=null || pack==selected)return;
        if(pack.Video!=selected.Video){artW=pack.Video?448:512;artH=pack.Video?256:512;frames=17;}
        selected=pack;artSteps=pack.Steps;mediaNote=mediaNetwork="";mediaError=false;hw.Refresh(cfg);Render(true);
    }
    FrameworkElement PackCard(MediaPack pack){
        bool current=pack==selected;
        var fit=pack.Assess(hw,PackFolder,artW,artH,frames,artCpu);
        string color=fit.Color;
        string tag=pack.Complete(PackFolder)?"本地可用":$"{pack.Total/1e9:0.00} GB";
        var card=Btn("",()=>PickPack(pack),"line",null,13,14,12);
        card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        card.Background=B(current?"#ECF9F3":"White");
        card.BorderBrush=B(current?Teal:Rule);
        card.Content=V(Row("* a",Txt(pack.Name,15,current?Teal:Ink,true),
            current?Ico("check",Teal,17):null),
            Txt(pack.Variant+"    ·    "+tag,12,Dim).Gap(0,4),
            Row("* a",H(Dot(color),Txt(fit.Label,12.5,color,true).Gap(6)),
                Txt($"约 {pack.Estimate(artW,artH,frames):0.0} GiB",12,Dim)).Gap(0,11));
        return card.Help(pack.Hint+"\n"+fit.Advice+"\n完整组件 "+$"{pack.Total/1e9:0.00} GB");
    }
    FrameworkElement Studio(){
        var pack=selected;bool video=pack.Video,busy=mediaTask!=null,ready=pack.Complete(PackFolder);
        int index=video?1:0;
        var switcher=H(Btn("生成图片",()=>{if(video)PickPack(MediaPack.All[0]);},!video?"active":"flat","photo",13,12,7),
            Btn("生成视频",()=>{if(!video)PickPack(MediaPack.All[3]);},video?"active":"flat","video",13,12,7));
        switcher.IsEnabled=!busy;
        var top=TitleBlock(pages[5],"输入画面描述，在本机生成"+(video?"无声短片。":"图片。"),
            Box(switcher,"White",10,4,4,Rule),Btn("重新检测",Refresh,"line","refresh",13,12,9).Gap(10));
        var group=MediaPack.All.Where(x=>x.Video==video).ToArray();
        var cards=Row("* 11 * 11 *",PackCard(group[0]),null,PackCard(group[1]),null,PackCard(group[2])).Gap(0,15,0,13);
        var fit=pack.Assess(hw,PackFolder,artW,artH,frames,artCpu);
        var advice=Box(Row("a *",H(Ico("gpu",fit.Color,18),Txt(fit.Label,13,fit.Color,true).Gap(8)).Gap(0,0,13),
            Txt(fit.Advice,13,fit.Color,false,true)),fit.Color==Teal?"#DFF3EA":fit.Color==Gold?"#FEF3E0":"#FBEDE9",9,15,9);
        var desc=new TextBox{Text=prompts[index],BorderThickness=new Thickness(0),Background=Brushes.Transparent,
            Foreground=B(Ink),FontSize=14,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Height=81,MaxLength=3500,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=M(0,0)};
        TextBlock.SetLineHeight(desc,21);
        var hint=Txt(video?"描述主体、动作、场景和镜头运动…":"描述主体、环境、风格和光线…",14,Muted,false,true);
        hint.IsHitTestVisible=false;hint.VerticalAlignment=VerticalAlignment.Top;
        hint.Visibility=desc.Text==""?Visibility.Visible:Visibility.Hidden;
        desc.TextChanged+=(o,e)=>{prompts[index]=desc.Text;hint.Visibility=desc.Text==""?Visibility.Visible:Visibility.Hidden;};
        var field=new Grid();field.Children.Add(hint);field.Children.Add(desc);
        var sample=Btn("填入示例",()=>{if(desc.Text=="" || Ask("用示例替换当前描述？","填入示例"))desc.Text=video?MediaEngine.Motion:MediaEngine.Example;},"link","star",12,2,3);
        var inputs=V(Row("* a",Txt("画面描述",16,Ink,true),sample),
            Txt(pack.Hint,12,Dim,false,true).Gap(0,4,0,8),Box(field,Paper,9,10,8,Rule));
        void Choose(string label,string[] labels,int current,Action<int> change){
            var group=new WrapPanel();
            for(int j=0;j<labels.Length;j++){
                int i=j;
                group.Children.Add(Btn(labels[i],()=>{if(i!=current){change(i);mediaNote=mediaNetwork="";Render(true);}},
                    i==current?"soft":"flat",null,12,8,6).Gap(0,0,2));
            }
            inputs.Children.Add(Row("63 *",Txt(label,13,Dim),group).Gap(0,10));
        }
        (int w,int h)[] sizes=video?new[]{(448,256),(640,352),(832,480)}:new[]{(512,512),(768,512),(512,768)};
        Choose("分辨率",sizes.Select(k=>$"{k.w} × {k.h}").ToArray(),Array.IndexOf(sizes,(artW,artH)),i=>(artW,artH)=sizes[i]);
        if(video)Choose("时长",new[]{"17 帧 · 1 秒","33 帧 · 2 秒","49 帧 · 3 秒"},(frames-17)/16,i=>frames=17+i*16);
        int[] steps=pack.Steps switch{4=>new[]{1,2,4},8=>new[]{4,8,12},16=>new[]{8,16,24},_=>new[]{12,pack.Steps,30}};
        Choose("步数",steps.Select(n=>n+" 步").ToArray(),Array.IndexOf(steps,artSteps),i=>artSteps=steps[i]);
        Choose("引擎",new[]{"自动 · Vulkan 优先","仅 CPU"},artCpu?1:0,i=>artCpu=i==1);
        var seed=new TextBox{Text=seedText,MaxLength=10,Foreground=B(Ink),FontSize=13,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Width=85};
        seed.TextChanged+=(o,e)=>seedText=seed.Text;
        inputs.Children.Add(Row("63 a *",Txt("种子",13,Dim),Box(seed,Paper,6,6,4,Rule),Txt("留空随机",12,Muted).Gap(9)).Gap(0,9));
        inputs.IsEnabled=!busy;
        var remaining=pack.Remaining(PackFolder);
        var label=ready?video?"生成视频":"生成图片":(remaining<pack.Total?"继续下载":"直连下载")+$"  ·  {remaining/1e9:0.00} GB";
        var run=busy?Btn(generating?"停止生成":"暂停 / 取消",()=>mediaTask?.Cancel(),"warn","stop",14,12,10):
            Btn(label,()=>_=RunMedia(false),"main",ready?"play":"download",14,10,10);
        var probe=Btn("测直连",()=>_=RunMedia(true),"line","shield",13,10,10);probe.IsEnabled=!busy;
        var edit=Box(V(inputs,Row("* a",run,probe.Gap(9)).Gap(0,17)),"White",13,17,15,Rule);
        mediaStatus=Txt(mediaNote,13,mediaError?Red:Teal,true,true);
        mediaLink=Txt(mediaNetwork,11.5,Dim,false,true);
        var preview=V(Row("* a",Txt("生成结果",16,Ink,true),
            Btn("打开目录",()=>OpenFolder(ArtFolder),"link","folder",12,1,3).Help(ArtFolder)));
        var last=mediaResults.GetValueOrDefault(pack);
        if(busy || mediaNote!="")preview.Children.Add(V(mediaStatus,mediaLink).Gap(0,9));
        if(!busy && File.Exists(last)){
            if(!video){
                try{
                    var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=512;
                    img.UriSource=new Uri(last,UriKind.Absolute);img.EndInit();img.Freeze();
                    var pic=new Image{Source=img,Stretch=Stretch.Uniform,MaxHeight=212,Cursor=Cursors.Hand};
                    pic.MouseLeftButtonUp+=(o,e)=>OpenArt(last);preview.Children.Add(pic.Gap(0,10));
                }catch{preview.Children.Add(Txt("请在输出目录查看原图。",13,Dim).Gap(0,12));}
            }
            preview.Children.Add(Btn(video?"播放视频":"查看原图",()=>OpenArt(last),"soft","play",13,11,7).Gap(0,11));
        }else{
            var center=V(Ico(video?"video":"photo",Teal,35).Place(HorizontalAlignment.Center),
                Txt(busy?"任务进行中":video?"AVI   ·   16 帧 / 秒":"PNG   ·   "+artW+" × "+artH,13,Dim,true).Place(HorizontalAlignment.Center).Gap(0,13));
            var space=Box(center.Place(HorizontalAlignment.Center),Paper,10,10,18);space.MinHeight=video?140:122;
            if(busy)center.Children.Add(new ProgressBar{Height=4,Width=146,IsIndeterminate=true,Foreground=B(Teal)}.Gap(0,12));
            preview.Children.Add(space.Gap(0,11));
            if(!busy){
                preview.Children.Add(Txt("模型组件",14,Ink,true).Gap(0,16,0,4));
                for(int i=0;i<pack.Files.Length;i++){
                    var item=pack.Files[i];bool here=MediaPack.Present(item,PackFolder);
                    preview.Children.Add(Row("a * a",Dot(here?Teal:"#B7C9C4"),Txt(item.File,12,Dim).Gap(7,0,5),Txt(here?"已就绪":item.GB,12,here?Teal:Dim,true)).Help(item.Repo+"\n"+item.Subdir+item.File).Gap(0,6));
                }
            }
        }
        var sources=new WrapPanel{IsEnabled=!busy};
        foreach(var key in new[]{"MS","HF","Mirror"}){
            var item=Btn(SourceName(key),()=>{artSource=key;mediaNote=mediaNetwork="";Render(true);},key==artSource?"soft":"flat",null,12,8,5);
            sources.Children.Add(item.Help(key=="Mirror"?"第三方 hf-mirror.com 直连，按官方 SHA-256 校验。":key=="HF"?"直连 huggingface.co 的固定版本，无法连接时停止。":"直连 modelscope.cn，按内置 SHA-256 校验。"));
        }
        var info=V(Line(),Row("* a",Txt("直连来源   ·   SHA-256 校验",12,Muted),Btn("组件详情",()=>Warn(Manifest(pack)+"\n\n"+PackFolder),"link",null,12,0,5)).Gap(0,5),sources);
        var result=Box(Col("* a",preview.Gap(0,0,0,15),info),"White",13,17,15,Rule);
        var foot=Row("* a",Txt($"预留 {hw.Reserve:0.0} GiB 系统内存。占用为估算，实际速度和峰值以本机运行为准。",12,Dim,false,true),
            Btn("模型目录",()=>OpenFolder(PackFolder),"flat","folder",12,4,4).Help(PackFolder));
        return V(top,Hardware(),cards,advice,Row("1.25* 14 *",edit,null,result).Gap(0,14),foot.Gap(0,10));
    }
}

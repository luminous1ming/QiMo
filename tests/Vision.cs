using Bitmap=System.Drawing.Bitmap;
using Graphics=System.Drawing.Graphics;
using Ink=System.Drawing.Brushes;
namespace QiMo;

static partial class Tests {
    static void VisionChecks(){
        foreach(var cmd in new[]{"点右上角那个齿轮","点击蓝色的圆形","看屏幕，点刷新","找到第三个头像","右击左边的图标","双击绿色长方形","帮我点一下那个放大镜"}){
            Expect(VoicePlan.Parse(cmd) is {Op:VoiceOp.Mouse,Mouse:{Verb:MouseVerb.Locate,Visual:true}},cmd);
        }
        foreach(var cmd in new[]{"点那块","点一下这里","点击那一块","点这儿","点那块儿"})
            Expect(VoicePlan.Parse(cmd).Mouse is {Verb:MouseVerb.Left,Name:"",Visual:false},cmd);
        foreach(var cmd in new[]{"点那个","点这个","点那个付款按钮","点击右下角的发送","看屏幕，点击删除","双击全部图标","点右边再点击左边"})
            Expect(!VoicePlan.Parse(cmd).Executable,cmd);
        Expect(VoicePlan.Parse("点右上角那个齿轮",true) is {Op:VoiceOp.Type,Data:"点右上角那个齿轮"},"dictated description");
        foreach(var a in new[]{"null","[]","[1,2,3]","[0,0,1000,1000]","[-1,2,3,6]","[10,2,5,20]","[8,9,41,1001]","[1,2,8,9] 点击","[1,2,8,9,10]","{}"}){
            try{VisionPoint.Parse(a);throw new Exception("Unexpected location "+a);}catch(IOException){}
        }
        var hit=VisionPoint.Parse("[700,100,900,300]").Project(new(-1000,10,1001,501));
        Expect(hit.X==-200 && hit.Y==110,"normalized coordinates and monitor offset");
        Expect(!new VisionPoint(122,99).MatchesCorner("右上角那个齿轮"),"reject conflicting corner");
        Expect(new VisualTarget(null,default,default,0,Environment.TickCount64-45000,Array.Empty<byte>()).Expired,"visual preview expires");
    }
    static Bitmap Toolbar(){
        var b=new Bitmap(900,600);
        using var g=Graphics.FromImage(b);
        g.Clear(System.Drawing.Color.White);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillRectangle(Ink.WhiteSmoke,0,0,900,98);
        using var pen=new System.Drawing.Pen(System.Drawing.Color.DarkSlateGray,5);
        g.DrawEllipse(pen,32,27,32,32);g.DrawLine(pen,60,55,75,70);
        g.DrawLine(pen,720,50,760,50);g.DrawLine(pen,740,30,740,70);
        g.TranslateTransform(837,50);
        for(int i=0;i<8;i++){g.RotateTransform(45);g.FillRectangle(Ink.DarkSlateGray,-5,-26,10,14);}
        g.FillEllipse(Ink.DarkSlateGray,-20,-20,40,40);
        g.FillEllipse(Ink.WhiteSmoke,-9,-9,18,18);
        return b;
    }
    static int VisionFixture(string id){
        var app=new Application();
        ImageSource Picture(bool toolbar){
            var img=new System.Windows.Media.Imaging.BitmapImage();
            using var shape=toolbar?Toolbar():Shapes();
            using var buffer=new MemoryStream();
            shape.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);buffer.Position=0;
            img.BeginInit();img.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            img.StreamSource=buffer;img.EndInit();
            return img;
        }
        var path=Path.Combine(AppContext.BaseDirectory,id);
        var image=new Image{Source=Picture(false),Width=720,Height=480,Stretch=Stretch.Fill};
        var win=new Window{Title=id,Content=image,SizeToContent=SizeToContent.WidthAndHeight,
            WindowStartupLocation=WindowStartupLocation.CenterScreen};
        image.MouseLeftButtonUp+=(s,e)=>{
            var p=e.GetPosition(image);
            File.AppendAllLines(path+".hits",new[]{
                $"{Math.Round(p.X*900/image.ActualWidth)},{Math.Round(p.Y*600/image.ActualHeight)}"});
            if(File.ReadAllLines(path+".hits").Length==2)image.Source=Picture(true);
        };
        var change=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        change.Tick+=(o,e)=>{if(File.Exists(path+".shift")){image.Opacity=0.1;change.Stop();}};
        change.Start();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(100)};
        timer.Tick+=(o,e)=>win.Close();timer.Start();
        win.ContentRendered+=(o,e)=>win.Activate();
        return app.Run(win);
    }
    static Bitmap Shapes(){
        var b=new Bitmap(900,600);
        using var g=Graphics.FromImage(b);
        g.Clear(System.Drawing.Color.White);
        g.FillEllipse(Ink.RoyalBlue,52,86,132,132);
        g.FillRectangle(Ink.OrangeRed,650,66,144,144);
        g.FillRectangle(Ink.SeaGreen,200,400,152,96);
        g.FillEllipse(Ink.Gold,608,375,156,156);
        return b;
    }
    static async Task Vision(bool cpu){
        var cfg=Settings.Read();
        if(cpu)cfg.Mode="CPU";
        var hw=new Machine();hw.Refresh(cfg);
        using var engine=new Engine();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(150));
        var timer=Stopwatch.StartNew();
        await engine.StartVision(cfg,hw,Console.WriteLine,timeout.Token);
        Console.WriteLine("Ready "+engine.Device+" "+timer.ElapsedMilliseconds+"ms");
        using var b=Shapes();
        int hits=0;
        foreach(var (target,x,y) in new[]{("蓝色的圆形",118,152),("右上角那个红色方块",722,138),("绿色长方形",276,448),("黄色圆形",686,453)}){
            timer.Restart();
            try{
                var p=(await engine.Locate(b,target,timeout.Token)).Project(new(0,0,b.Width,b.Height));
                Console.WriteLine($"{target} -> {p} expected {x},{y} in {timer.ElapsedMilliseconds}ms");
                if(Math.Abs(x-p.X)<54 && Math.Abs(y-p.Y)<43)hits++;
            }catch(IOException e){Console.WriteLine(e.Message);}
        }
        Expect(hits==4,"local vision shapes "+hits+"/4");
        using var toolbar=Toolbar();
        var gear=(await engine.Locate(toolbar,"右上角那个齿轮",timeout.Token)).Project(new(0,0,toolbar.Width,toolbar.Height));
        Console.WriteLine($"Gear -> {gear} expected 837,50");
        Expect(Math.Abs(gear.X-837)<26 && Math.Abs(gear.Y-50)<26,"unlabeled settings gear");
    }
}

partial class Desk {
    public async Task CheckVision(WindowRef window,string path){
        cfg.VoiceDirect=true;cfg.VisionEnabled=true;
        var start=DesktopActions.MouseOrigin(window.Handle);
        var stamp=DesktopActions.InputStamp();
        listening=new CancellationTokenSource();
        await Task.Run(()=>decoder.Prepare(VoicePack.Folder(cfg),listening.Token));
        async Task Say(string speech){
            var audio=await Task.Run(()=>Tests.Packet(Tests.Utterance(speech)));
            Tests.Expect(DesktopActions.GetForegroundWindow()==window.Handle && window.Pid==DesktopActions.TestPid,"isolated vision fixture");
            var origin=DesktopActions.MouseOrigin(window.Handle);
            var last=DesktopActions.InputStamp();
            await DecodeWake(audio,window.Handle,listening,wakeEpoch,false,origin);
            stamp=DesktopActions.InputStamp();
            Console.WriteLine($"{speech} -> {voiceText} · {voiceState} {voiceDetail}");
            if(voiceState=="操作已停止")Console.WriteLine($"Pointer changed: {origin!=DesktopActions.MouseOrigin(window.Handle)}, input changed: {stamp!=last}");
            await Task.Delay(300);
        }
        try{
            await Say("你好栖模");
            await Say("点右上角那个红色方块");
            Tests.Expect(visualTarget!=null && !File.Exists(path+".hits"),"model only moves pointer");
            await Say("点击");
            var lines=File.ReadAllLines(path+".hits");
            Console.WriteLine("Actual left click at "+string.Join(" / ",lines));
            var xy=lines[0].Split(',').Select(int.Parse).ToArray();
            Tests.Expect(lines.Length==1 && xy[0] is >=650 and <=794 && xy[1] is >=66 and <=210,"single click inside red square");
            await Say("点那块");
            Tests.Expect(File.ReadAllLines(path+".hits").Length==2,"pointed location");
            await Say("点右上角那个齿轮");
            Tests.Expect(visualTarget!=null && File.ReadAllLines(path+".hits").Length==2,"gear preview only");
            var box=visualTarget.Client;
            double x=(visualTarget.Point.X-box.Left)*900.0/box.Width,y=(visualTarget.Point.Y-box.Top)*600.0/box.Height;
            Console.WriteLine($"Gear pointer at {x:F1},{y:F1}, expected 837,50");
            Tests.Expect(Math.Abs(x-837)<26 && Math.Abs(y-50)<26,"pointer on gear");
            File.WriteAllText(path+".shift","change");
            await Task.Delay(350);
            await Say("点击");
            Tests.Expect(voiceState=="操作已停止" && voiceDetail.Contains("已过期") && File.ReadAllLines(path+".hits").Length==2,"changed gear protected");
            await Say("结束");
            Tests.Expect(!WakeWaiting && visualTarget==null,"reset");
            Console.WriteLine("PASS speech -> local vision -> pointer -> spoken click");
        }finally{DesktopActions.RestoreTestCursor(start,stamp);}
    }
}

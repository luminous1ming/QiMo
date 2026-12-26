using System.Windows.Media.Imaging;
namespace QiMo;
static partial class Tests {
    static void MouseChecks(){
        foreach(var cmd in new[]{"点击","单击。","鼠标左键","点击鼠标左键","点一下","左击","请帮我点击一下"})
            Expect(VoicePlan.Parse(cmd) is {Op:VoiceOp.Mouse,Quick:true,NeedsWindow:true,Mouse.Verb:MouseVerb.Left,Mouse.Name:""},cmd);
        foreach(var cmd in new[]{"右击","右键","鼠标右键","点击右键","右键点击","右击一下","按一下鼠标右键"})
            Expect(VoicePlan.Parse(cmd).Mouse is {Verb:MouseVerb.Right,Name:""},cmd);
        foreach(var cmd in new[]{"往上滑","上滑。","向上滑动","鼠标滚轮向上","往上划","鼠标向上滚动"})
            Expect(VoicePlan.Parse(cmd).Mouse is {Verb:MouseVerb.Wheel,Y:3},cmd);
        foreach(var cmd in new[]{"下滑","往下滑","向下滑动","往下划","鼠标滚轮向下"})
            Expect(VoicePlan.Parse(cmd).Mouse is {Verb:MouseVerb.Wheel,Y:-3},cmd);
        Expect(VoicePlan.Parse("双击").Mouse.Verb==MouseVerb.Double,"double");
        Expect(VoicePlan.Parse("右击下载").Op==VoiceOp.Refuse,"forbidden name");
        Expect(VoicePlan.Parse("右击文档").Mouse is {Verb:MouseVerb.Right,Name:"文档"},"right label");
        Expect(VoicePlan.Parse("点击屏幕上的工具栏").Mouse is {Verb:MouseVerb.Left,Name:"工具栏"},"left label");
        Expect(VoicePlan.Parse("鼠标移到搜索").Mouse is {Verb:MouseVerb.Locate,Name:"搜索"},"move to text");
        Expect(VoicePlan.Parse("向上滑2格").Mouse.Y==2 && VoicePlan.Parse("往下滑五下").Mouse.Y==-5,"wheel distance");
        Expect(VoicePlan.Parse("鼠标向右移动五十个像素").Mouse.X==50 && VoicePlan.Parse("往左移100").Mouse.X==-100,"pixel distance");
        Expect(VoicePlan.Parse("往下移一点").Mouse.Y==16 && VoicePlan.Parse("鼠标移到窗口中间").Mouse.Verb==MouseVerb.Center,"small step and center");
        Expect(VoicePlan.Parse("点击",true) is {Op:VoiceOp.Type,Data:"点击"},"dictate click");
        foreach(var cmd in new[]{"不要右击","不要点击","别动鼠标","先点击再点击","点击按钮","点击付款","双击确认","点击发送","点击Delete","点击确定","点击删除","右击并打开","点击两次","下滑99格","向上移99999像素"})
            Expect(!VoicePlan.Parse(cmd).Executable,cmd);
    }
    // The image deliberately has no accessible name. Only OCR can locate its caption.
    static Image MousePicture(){
        var v=new DrawingVisual();
        using(var g=v.RenderOpen()){
            g.DrawRectangle(Brushes.White,null,new Rect(0,0,350,60));
            var label=new FormattedText("屏幕识别",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),23,Brushes.Black,1);
            g.DrawText(label,new Point(124,12));
        }
        var b=new RenderTargetBitmap(350,60,96,96,PixelFormats.Pbgra32);
        b.Render(v);return new Image{Source=b,Width=350,Height=60};
    }
    static int MouseIntegration(bool vision=false){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async (s,e)=>{
            try{
                var desk=new Desk(Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N")));
                new System.Windows.Interop.WindowInteropHelper(desk).EnsureHandle();
                await Desktop(desk,true,vision);
                desk.Close();app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
}
static partial class DesktopActions {
    public static void RestoreTestCursor(MouseStart start,uint stamp){
        if(start.Foreground==GetForegroundWindow() && stamp==LastEvent() && Inspect(start.Foreground)?.Pid==TestPid)
            SetPhysicalCursorPos(start.Cursor.X,start.Cursor.Y);
    }
}
partial class Desk {
    public async Task CheckMouse(WindowRef t,string path){
        cfg.VoiceDirect=true;
        listening=new CancellationTokenSource();
        await Task.Run(()=>decoder.Prepare(VoicePack.Folder(cfg),listening.Token));
        var original=DesktopActions.MouseOrigin(t.Handle);
        uint stamp=DesktopActions.InputStamp();
        async Task Say(string command){
            Tests.Expect(DesktopActions.GetForegroundWindow()==t.Handle && t.Pid==DesktopActions.TestPid,"fixture remains foreground");
            var origin=DesktopActions.MouseOrigin(t.Handle);
            if(command is "你好栖模" or "点击" or "右击" or "双击" or "下滑" or "往上滑" or "鼠标移到刷新" or "结束"){
                byte[] audio=await Task.Run(()=>Tests.Packet(Tests.Utterance(command)));
                await DecodeWake(audio,t.Handle,listening,wakeEpoch,wakeStep==WakeStep.Confirm,origin);
            }else await HearWake(command,t,origin);
            stamp=DesktopActions.InputStamp();
            Console.WriteLine(command+" -> "+voiceState+" "+voiceDetail);
            await Task.Delay(230);
        }
        int Count(string ext)=>File.Exists(path+ext)?File.ReadAllText(path+ext).Length:0;
        try{
            await Say("你好栖模");
            await Say("点击重复项");
            Tests.Expect(voiceState=="操作已停止" && voiceDetail.Contains("同名"),"ambiguous label rejected");
            await Say("鼠标移到刷新");
            Tests.Expect(voiceState=="任务结果" && Count(".clicked")==0,"move only");
            await Say("点击");
            Tests.Expect(Count(".clicked")==1 && Count(".right")==0,"left exactly once");
            await Say("右击");
            Tests.Expect(Count(".right")==1 && Count(".clicked")==1,"right exactly once");
            await Say("双击");
            Tests.Expect(Count(".double")>0 && Count(".clicked")==3,"double exactly twice");
            await Say("鼠标移到列表");
            await Say("下滑");
            Tests.Expect(Count(".scrolled")>0,"down wheel");
            await Say("往上滑");
            Tests.Expect(Count(".up")>0,"up wheel");
            await Say("点击屏幕识别");
            Tests.Expect(Count(".ocr")>0,"image-only label click");
            var xy=File.ReadAllText(path+".ocr").Split(',').Select(int.Parse).ToArray();
            Console.WriteLine("Image label click at "+xy[0]+","+xy[1]+"; expected center 170,28");
            Tests.Expect(Math.Abs(xy[0]-170)<=10 && Math.Abs(xy[1]-28)<=10,"OCR caption center");
            await Say("点击刷新");
            Tests.Expect(Count(".clicked")==4,"named control");
            await Say("鼠标往左移动20像素");
            var current=DesktopActions.MouseOrigin(t.Handle);
            await HearWake("点击",t,new MouseStart(t.Handle,new(current.Cursor.X+60,current.Cursor.Y)));
            Tests.Expect(voiceState=="操作已停止" && Count(".clicked")==4,"moved pointer rejected");
            cfg.VoiceDirect=false;
            await Say("右击");
            Tests.Expect(wakeStep==WakeStep.Confirm && Count(".right")==1,"preview when direct disabled");
            Tests.Expect(toastRun.Visibility==Visibility.Collapsed && toastText.Text.Contains("保持鼠标不动")
                && toastCount.Text!="","overlay cannot confirm with the mouse");
            await Say("取消");
            await Say("右击");
            await Say("确认执行");
            Tests.Expect(Count(".right")==2 && WakeWaiting,"spoken pointer confirmation");
            await Say("结束");
            await HearWake("点击",t);
            Tests.Expect(!WakeWaiting && Count(".clicked")==4,"no clicks in standby");
            Console.WriteLine("PASS voice pointer and screen controls");
        }finally{DesktopActions.RestoreTestCursor(original,stamp);}
    }
}

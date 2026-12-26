namespace QiMo;
static partial class DesktopActions {
    public static int TestPid;
    static partial void PermitTestWindow(WindowRef t,ref bool isTest){isTest=t.Pid==TestPid && t.Title.StartsWith("QiMo-Test-");}
}
static partial class Tests {
    static int Fixture(string id){
        var app=new Application();
        var input=new TextBox{Height=38,FontSize=16,Margin=new Thickness(10)};
        var refresh=new Button{Content="刷新",Height=38,Margin=new Thickness(10)};
        var result=Path.Combine(AppContext.BaseDirectory,id);
        input.TextChanged+=(o,e)=>File.WriteAllText(result+".text",input.Text);
        refresh.Click+=(o,e)=>File.AppendAllText(result+".clicked","1");
        refresh.PreviewMouseRightButtonUp+=(o,e)=>File.AppendAllText(result+".right","1");
        refresh.MouseDoubleClick+=(o,e)=>File.AppendAllText(result+".double","1");
        var list=new StackPanel();
        for(int i=0;i<42;i++){
            var row=new TextBlock{Text="第 "+i+" 行",Height=28};
            if(i<2)System.Windows.Automation.AutomationProperties.SetName(row,"重复项");
            list.Children.Add(row);
        }
        var scroll=new ScrollViewer{Content=list,Height=150};
        System.Windows.Automation.AutomationProperties.SetName(scroll,"列表");
        scroll.ScrollChanged+=(o,e)=>{
            if(e.VerticalOffset>0)File.WriteAllText(result+".scrolled","yes");
            if(e.VerticalChange<0)File.WriteAllText(result+".up","yes");
        };
        var picture=MousePicture();
        picture.MouseLeftButtonUp+=(o,e)=>{
            var hit=e.GetPosition(picture);
            File.WriteAllText(result+".ocr",$"{Math.Round(hit.X)},{Math.Round(hit.Y)}");
        };
        var win=new Window{Title=id,Width=380,Height=395,Content=new StackPanel{Children={input,refresh,scroll,picture}},
            WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(55)};
        timer.Tick+=(o,e)=>win.Close();timer.Start();
        win.ContentRendered+=(o,e)=>{win.Activate();input.Focus();};
        return app.Run(win);
    }
    static async Task Desktop(Desk integrated=null,bool pointer=false,bool vision=false){
        var id="QiMo-Test-"+Guid.NewGuid().ToString("N");
        var path=Path.Combine(AppContext.BaseDirectory,id);
        var pi=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true};
        pi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"QiMo.dll"));pi.ArgumentList.Add(vision?"--vision-fixture":"--fixture");pi.ArgumentList.Add(id);
        using var child=Process.Start(pi);
        DesktopActions.TestPid=child.Id;
        using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(22));
        try{
            WindowRef t=null;
            for(int i=0;i<200;i++){
                await Task.Delay(100);
                t=DesktopActions.Inspect(DesktopActions.GetForegroundWindow());
                if(t?.Pid==child.Id && t.Title==id)break;
                if(i==14){
                    var fixture=DesktopActions.Windows().SingleOrDefault(w=>w.Pid==child.Id && w.Title==id);
                    if(fixture!=null){
                        try{await DesktopActions.Run(new(VoiceOp.Focus),fixture,ct.Token,DesktopActions.GetForegroundWindow());}
                        catch(IOException){Console.WriteLine("Waiting for test window to be activated: "+id);}
                    }
                }
            }
            Expect(t?.Pid==child.Id && t.Title==id,"isolated fixture is foreground");
            await Task.Delay(310);
            if(vision){await integrated.CheckVision(t,path);return;}
            if(pointer){await integrated.CheckMouse(t,path);return;}
            async Task Run(string cmd){
                var plan=VoicePlan.Parse(cmd);
                var result=await DesktopActions.Run(plan,t,ct.Token);
                Console.WriteLine(cmd+" : "+result);
            }
            await Run("输入栖模测试123");
            Expect(File.ReadAllText(path+".text")=="栖模测试123","actual type");
            try{await Run("输入不能覆盖");throw new Exception("overwrite");}catch(IOException){}
            Expect(File.ReadAllText(path+".text")=="栖模测试123","no overwrite");
            if(integrated==null)await Run("点击刷新");
            else await integrated.CheckSpokenClick(t,path+".clicked");
            await Task.Delay(350);Expect(File.Exists(path+".clicked"),"actual click");
            await Run("向下滚动");Expect(File.Exists(path+".scrolled"),"actual scroll");
            await Run("最大化窗口");await Run("还原窗口");
            try{await DesktopActions.Run(VoicePlan.Parse("最小化窗口"),t with{Title="other"},ct.Token);throw new Exception("stale target");}catch(IOException){}
            Console.WriteLine("PASS real window actions");
        }finally{if(!child.HasExited)child.CloseMainWindow();}
    }
}

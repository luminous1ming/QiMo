using System.Speech.Synthesis;
using System.Speech.AudioFormat;
namespace QiMo;
static partial class Tests {
    static int AppLaunch(bool wake,bool launch){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async (s,e)=>{
            try{
                var desk=new Desk(Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N")));
                desk.Show();
                if(wake)await desk.CheckWake(launch);
                else await desk.CheckAppLaunch();
                desk.Close();
                app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
    static int Integration(bool chain){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var work=Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N"));
        app.Startup+=async (s,e)=>{
            try{
                var desk=new Desk(work);
                var id=await desk.IntegrationCheck();
                if(chain)await Desktop(desk);
                desk.Close();
                var next=new Desk(work);
                await next.ResumeCheck(id);
                next.Close();
                Console.WriteLine("Integrated UI, speech, model, restart and chat passed.");
                app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
    public static byte[] Utterance(string text,int rate=0){
        using var synth=new SpeechSynthesizer();
        synth.SelectVoiceByHints(VoiceGender.NotSet,VoiceAge.NotSet,0,new System.Globalization.CultureInfo("zh-CN"));
        synth.Rate=rate;
        using var stream=new MemoryStream();
        synth.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
        synth.Speak(text);synth.SetOutputToNull();return stream.ToArray();
    }
}
partial class Desk {
    public async Task CheckAppLaunch(){
        cfg.WindowsSpeech=false;
        Go(6);
        foreach(var (command,op,direct) in new[]{("打开微信",VoiceOp.WeChat,false),("打开ChatGPT",VoiceOp.ChatGPT,false),
            ("打开微信",VoiceOp.WeChat,true),("打开ChatGPT",VoiceOp.ChatGPT,true)}){
            var origin=DesktopActions.Inspect(DesktopActions.GetForegroundWindow());
            external=origin!=null;
            cfg.VoiceDirect=direct;
            await PrepareVoice(Tests.Utterance(command),origin);
            Console.WriteLine(voiceText+" -> "+(direct?"直接执行":voiceDetail));
            if(!direct){
                Tests.Expect(pending?.Op==op && lockedTarget==null && voiceRun.IsEnabled,"preview "+command);
                await PrepareVoice(Tests.Utterance("确认执行"),DesktopActions.Inspect(DesktopActions.GetForegroundWindow()));
            }
            Console.WriteLine(voiceState+" "+voiceDetail);
            var fg=DesktopActions.Inspect(DesktopActions.GetForegroundWindow());
            Tests.Expect(voiceState=="任务结果" && (op==VoiceOp.WeChat ? fg?.App is "weixin" or "wechat" : fg?.App=="chatgpt"),"foreground "+command);
            CancelVoice();
        }
    }
    public async Task CheckSpokenClick(WindowRef target,string flag){
        external=true;
        await PrepareVoice(Tests.Utterance("点击刷新"),target);
        Tests.Expect(pending is {Op:VoiceOp.Click,Data:"刷新"} && !File.Exists(flag),"spoken preview awaits confirmation");
        Console.WriteLine("Speech preview: "+voiceDetail);
        await PrepareVoice(Tests.Utterance("确认执行"),target);
        Console.WriteLine("Spoken confirmation: "+voiceDetail);
        Tests.Expect(pending==null && voiceState=="任务结果","spoken confirmation dispatch");
        CancelVoice();
    }
    public async Task<Guid> IntegrationCheck(){
        new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        Console.WriteLine("Global shortcut registered: "+hotLive);
        cfg.WindowsSpeech=false;
        Go(6);
        await PrepareVoice(Tests.Utterance("打开记事本，输入明天下午三点开会"),null);
        Tests.Expect(pending?.Op==VoiceOp.Compose,"speech preview");
        Console.WriteLine(voiceDetail);
        await PrepareVoice(Tests.Utterance("取消"),null);
        Tests.Expect(pending==null && !activeVoice,"spoken cancel");
        var file=cfg.Files().First(f=>Path.GetFileName(f).StartsWith("Nanbeige"));
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(120));
        await engine.Start(file,cfg,hw,Console.WriteLine,timer.Token);
        voiceText="我想算一笔账，给我找个计算工具";
        await PrepareVoice(null,null);
        Tests.Expect(pending is {Op:VoiceOp.Calculator,Inferred:true},"local plan");
        Console.WriteLine(voiceDetail);CancelVoice();
        Go(2);input.Text="请只回答数字 42。";
        await Send();
        Tests.Expect(saveError=="" && current.Messages.Count==2 && current.Messages.Last().Role=="assistant","real history");
        Console.WriteLine("First answer: "+current.Messages.Last().Body);
        var id=current.Id;Stop();
        Tests.Expect(current.Messages.Count==2 && current.Id==id && !engine.Ready,"unload");
        return id;
    }
    public async Task ResumeCheck(Guid previous){
        Go(2);
        Tests.Expect(current.Id==previous && current.Messages.Count==2,"reopen without model");
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var file=cfg.Files().First(f=>Path.GetFileName(f)==current.ModelFile);
        await engine.Start(file,cfg,hw,Console.WriteLine,timer.Token);
        Render();input.Text="把刚才回答的数字加 1，只回答结果。";await Send();
        Tests.Expect(current.Messages.Count==4 && current.Id==previous && saveError=="","resume history");
        Console.WriteLine("Continuation: "+current.Messages.Last().Body);
    }
}

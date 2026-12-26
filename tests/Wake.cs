namespace QiMo;
static partial class Tests {
    static void Microphone(){
        var frame=new byte[SpeechSegment.FrameBytes];
        var timer=Stopwatch.StartNew();
        int received=0;
        using(var mic=new Recorder(true)){
            while(received<90 && timer.Elapsed.TotalSeconds<8){
                if(mic.ReadFrame(frame)){received++;Array.Clear(frame);}
                else Thread.Sleep(10);
            }
        }
        Expect(received==90,"recycled microphone buffers");
        using(var manual=new Recorder()){
            Thread.Sleep(530);
            byte[] sample=manual.Finish();
            Array.Clear(sample);
        }
        Console.WriteLine("PASS microphone capture, recycling, release and push-to-talk reopen. No transcription.");
    }
    public static byte[] Packet(byte[] audio,bool allowSilence=false){
        var segment=new SpeechSegment();
        var packets=new List<byte[]>();
        var frame=new byte[SpeechSegment.FrameBytes];
        for(int i=-6*frame.Length;i<audio.Length+14*frame.Length;i+=frame.Length){
            Array.Clear(frame);
            if(i>=0 && i<audio.Length)Buffer.BlockCopy(audio,i,frame,0,Math.Min(frame.Length,audio.Length-i));
            var clip=segment.Push(frame);
            if(clip!=null)packets.Add(clip);
        }
        if(allowSilence && packets.Count==0)return null;
        Expect(packets.Count==1,"one packet "+packets.Count);
        return packets[0];
    }
    static void WakeRules(){
        foreach(var text in new[]{"你好栖模","你好，七摩。","你好，Qi Mo！","你好期模","你好七魔","你好，西模"}){
            Expect(WakePhrase.Split(text,out var command) && command=="",text);
        }
        foreach(var text in new[]{"你好","打开微信","栖模","我说你好栖模","不要说你好栖模","确认执行","你好奇怪","你好小明","你好辛博","你好亲我","你好期末考试","你好 Qi Mobile"}){
            Expect(!WakePhrase.Split(text,out _),text);
        }
        var shortClip=Enumerable.Repeat(0.05f,11200).ToArray();
        foreach(var text in new[]{"你好栖模","你好七摩打开微信","我说你好栖模","你好小明","打开微信","你好期末考试"}){
            Expect(WakeTempo.Recover(text,shortClip,_=>throw new Exception("unnecessary retry"))==text,"keep fast path "+text);
        }
        var attempts=new List<float[]>();
        var recovered=WakeTempo.Recover("你好，亲，我打开微信。",shortClip,a=>{
            attempts.Add(a);return attempts.Count==1?"你好亲我打开微信。":"你好七模打开微信。";
        });
        Expect(attempts.Count==2 && WakePhrase.Split(recovered,out string tail) && tail=="打开微信。","recover once");
        Expect(attempts.All(a=>a.All(n=>n==0)),"clear retries");
        Expect(WakeTempo.Recover("你好辛博。",shortClip,_=>"你好辛博。")=="你好辛博。","a name alone cannot wake");
        var mismatch=WakeTempo.Recover("你好，七我不要点击。",shortClip,_=>"你好七模点击。");
        Expect(WakePhrase.Split(mismatch,out string action) && action=="","never execute a changed action");
        var s=new SpeechSegment();
        var frame=new byte[SpeechSegment.FrameBytes];
        for(int i=0;i<20;i++)Expect(s.Push(frame)==null,"silence");
        Array.Fill(frame,(byte)60);
        for(int i=0;i<270;i++)Expect(s.Push(frame)==null,"overlong");
        Array.Clear(frame);
        for(int i=0;i<20;i++)Expect(s.Push(frame)==null,"never execute cut-off command");
        Expect(!s.Speaking,"reset after silence");
    }
}
partial class Desk {
    public async Task CheckWake(bool launch){
        Go(6);
        cfg.VoiceDirect=true;
        // Inject synthetic PCM at the microphone boundary, with no live device or polling timer.
        listening=new CancellationTokenSource();
        await Task.Run(()=>decoder.Prepare(VoicePack.Folder(cfg),listening.Token));
        async Task Speak(string phrase,bool? canConfirm=null,int rate=0){
            var clip=await Task.Run(()=>Tests.Packet(Tests.Utterance(phrase,rate)));
            await DecodeWake(clip,DesktopActions.GetForegroundWindow(),listening,wakeEpoch,canConfirm??wakeStep==WakeStep.Confirm);
            Tests.Expect(listening!=null && clip.All(b=>b==0),"active recognizer and cleared audio");
            Console.WriteLine(phrase+" => "+voiceState);
        }
        await Speak("打开微信");
        Tests.Expect(voiceText=="" && !WakeWaiting && overlay==null,"ignore background command");
        await Speak("你好栖模",rate:10);
        Tests.Expect(WakeWaiting && overlay!=null && voiceState=="我在听","fast standalone wake");
        await Speak("结束");
        cfg.VoiceDirect=false;
        await Speak("你好栖模打开微信",rate:8);
        Tests.Expect(wakeStep==WakeStep.Confirm && pending?.Op==VoiceOp.WeChat,"fast wake and command preview");
        Tests.Expect(voiceCount.Text==toastCount.Text && toastCount.Text!="" && toastRun.Visibility==Visibility.Visible,"same confirmation timer on both surfaces");
        await Task.Delay(1150);
        Tests.Expect(shownSeconds<ConfirmSeconds && shownSeconds>0 && voiceCount.Text==toastCount.Text,"countdown decreases");
        voiceCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Expect(wakeStep==WakeStep.Command && pending==null && voiceCount.Text=="" && toastCount.Text=="","cancel button keeps session");
        await Speak("结束");
        cfg.VoiceDirect=true;
        await Speak("你好栖模");
        Tests.Expect(wakeStep==WakeStep.Command && overlay!=null && voiceState=="我在听","wake only");
        await Speak("取消");
        Tests.Expect(WakeWaiting && pending==null && overlay!=null,"cancel just the operation");
        await Speak("你好栖模，不要打开微信");
        Tests.Expect(WakeWaiting && pending==null && voiceState=="未执行","negative");
        await HearWake("打开记事本，输入开会",new WindowRef((IntPtr)1,2,3,"test","origin"));
        await HearWake("确认执行",null);
        Tests.Expect(WakeWaiting && pending==null && voiceState=="我在听","changed window invalidates confirmation only");
        var late=Tests.Packet(Tests.Utterance("你好栖模"));
        var decodingTask=DecodeWake(late,DesktopActions.GetForegroundWindow(),listening,wakeEpoch,false);
        CancelVoice();
        await decodingTask;
        Tests.Expect(WakeWaiting && pending==null && overlay!=null,"cancel during recognition");
        await HearWake("你好栖模，打开记事本，输入今天开会",null);
        Tests.Expect(pending?.Op==VoiceOp.Compose && wakeStep==WakeStep.Confirm,"writing still needs confirmation");
        await HearWake("打开微信",null);
        Tests.Expect(pending?.Op==VoiceOp.Compose,"no unrelated followup");
        await HearWake("取消",null);
        await HearWake("发消息",null);
        Tests.Expect(messageTask==new WeChatRequest("",""),"prompt for contact");
        await HearWake("小明。",null);
        Tests.Expect(messageTask==new WeChatRequest("小明",""),"prompt for body");
        await HearWake("确认发送",null);
        Tests.Expect(messageTask.Body=="" && wakeStep==WakeStep.Command,"premature confirmation ignored");
        await HearWake("更换联系人",null);
        Tests.Expect(messageTask.Name=="","change contact");
        await HearWake("取消",null);
        Tests.Expect(WakeWaiting && messageTask==null,"cancel message without ending");
        await Speak("给文件传输助手发消息");
        Tests.Expect(messageTask==new WeChatRequest("文件传输助手",""),"spoken recipient");
        // A mock preview with a fictitious handle never accesses a real chat.
        messageTask=new WeChatRequest("测试联系人","测试正文");
        wechatAccount=new WindowRef((IntPtr)1,-1,-1,"test","mock");
        ArmWake(WakeStep.Confirm,wechatAccount);consentClock.Restart();
        UpdateSpeech("发给测试联系人","测试正文");
        Tests.Expect(!voiceRun.IsEnabled && toastRun.Visibility==Visibility.Collapsed && toastCount.Text!="","message cannot use ordinary confirmation");
        await Speak("确认发送",false);
        Tests.Expect(messageTask!=null && wakeStep==WakeStep.Confirm,"ignore audio started before preview");
        await HearWake("确认执行",wechatAccount);
        Tests.Expect(messageTask!=null && wakeStep==WakeStep.Confirm,"ordinary confirmation cannot send");
        await HearWake("修改内容",wechatAccount);
        Tests.Expect(messageTask==new WeChatRequest("测试联系人","") && wakeStep==WakeStep.Command,"editing revokes confirmation");
        await HearWake("取消",null);
        await HearWake("给小明发消息",null);
        await HearWake("结束",null);
        Tests.Expect(!WakeWaiting && messageTask==null && wechatAccount==null,"end clears message");
        await HearWake("打开微信",null);
        Tests.Expect(!WakeWaiting && !activeVoice,"post-session command ignored");
        cfg.VoiceDirect=false;
        await Speak("你好栖模打开ChatGPT");
        Tests.Expect(wakeStep==WakeStep.Confirm && pending?.Op==VoiceOp.ChatGPT && lockedTarget==null,"preview mode");
        CancelVoice();
        await HearWake("你好栖模",null);
        await Task.Delay(10500);
        Tests.Expect(WakeWaiting && overlay!=null && !WakeExpired(),"session stays open after ten seconds");
        if(launch){
            cfg.VoiceDirect=true;
            await Speak("打开微信");
            Console.WriteLine(voiceState+" "+voiceDetail);
            Tests.Expect(voiceState=="任务结果" && WakeWaiting && pending==null && DesktopActions.Inspect(DesktopActions.GetForegroundWindow())?.App is "weixin" or "wechat","hands-free WeChat");
            var first=DesktopActions.CurrentWeChat();
            await Speak("打开ChatGPT");
            Console.WriteLine(voiceState+" "+voiceDetail);
            Tests.Expect(voiceState=="任务结果" && WakeWaiting && pending==null && DesktopActions.Inspect(DesktopActions.GetForegroundWindow())?.App=="chatgpt","hands-free ChatGPT");
            var chat=DesktopActions.GetForegroundWindow();
            foreach(var variant in new[]{"打开chatgbt。","打开 chadgpt"}){
                await HearWake("然后打开微信",null);
                Tests.Expect(first!=null && first==DesktopActions.CurrentWeChat(),"reuse logged-in window");
                await HearWake(variant,null);
                Tests.Expect(voiceState=="任务结果" && DesktopActions.GetForegroundWindow()==chat,"reuse ChatGPT for "+variant);
                Console.WriteLine("Reused existing WeChat and ChatGPT windows for "+variant);
            }
            cfg.VoiceDirect=false;
            await Speak("你好栖模，打开微信");
            Tests.Expect(wakeStep==WakeStep.Confirm,"hands-free consent");
            await Speak("确认执行");
            Tests.Expect(voiceState=="任务结果" && WakeWaiting && pending==null,"spoken confirmation");
        }
        await Speak("结束");
        Tests.Expect(!WakeWaiting && overlay==null && pending==null,"spoken end");
        StopWake();
        Tests.Expect(listening==null && !wakePoll.IsEnabled && wakeMic==null,"listener released");
        Console.WriteLine("PASS wake, silence, cancel, timeout, previews and direct actions");
    }
}

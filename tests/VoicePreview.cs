namespace QiMo;

partial class Desk {
    void CheckVoicePreview(Action<string,int,int> capture){
        static bool Hidden(FrameworkElement e)=>e.Visibility==Visibility.Collapsed;
        Tests.Expect(SecondsLeft(TimeSpan.Zero)==45 && SecondsLeft(TimeSpan.FromMilliseconds(999))==45
            && SecondsLeft(TimeSpan.FromSeconds(1))==44 && SecondsLeft(TimeSpan.FromMilliseconds(44999))==1
            && SecondsLeft(TimeSpan.FromSeconds(45))==0 && SecondsLeft(TimeSpan.FromMinutes(2))==0,"confirmation boundaries");
        Tests.Expect(Hidden(voiceRun) && Hidden(voiceCancel) && Hidden(voiceCount),"edit clears buttons and time");
        bool direct=cfg.VoiceDirect,vision=cfg.VisionEnabled;
        var fake=new WindowRef((IntPtr)1,-1,0,"test","测试目标");
        foreach(bool enabled in new[]{true,false}){
            cfg.VoiceDirect=enabled;
            chosen=fake;
            foreach(var text in new[]{"点击","点那块","右击","双击","往上滑","下滑","向右移50像素","鼠标移到搜索","点右上角那个齿轮"}){
                SuggestVoice("打开计算器");
                Tests.Expect(pending?.Op==VoiceOp.Calculator && voiceRun.IsEnabled && !Hidden(voiceRun)
                    && !Hidden(voiceCancel) && !Hidden(voiceCount),"local commands require confirmation");
                SuggestVoice(text);
                Tests.Expect(mouseExample!=null && voiceDetail==mouseExample.Summary && voiceHint.Text!=""
                    && !activeVoice && pending==null && lockedMouse==null && lockedTarget==null && commandOrigin==null
                    && visualTarget==null && visualEngine==null && !voiceRun.IsEnabled && Hidden(voiceRun)
                    && Hidden(voiceCancel) && Hidden(voiceCount),"preview never binds a mouse target: "+text);
                ConfirmByButton();
                Tests.Expect(!activeVoice && mouseExample!=null && chosen==fake,"example cannot be confirmed");
            }
        }
        cfg.VisionEnabled=false;Render(true);
        Tests.Expect(mouseExample?.Visual==true && voiceHint.Text.Contains("屏幕定位"),"show vision prerequisites on redraw");
        cfg.VisionEnabled=vision;cfg.VoiceDirect=direct;
        Render(true);capture("voice-pointer",1160,775);capture("voice-pointer-small",884,505);
        SuggestVoice("点击刷新");
        Tests.Expect(awaitingTarget?.Op==VoiceOp.Click && pending==null && !voiceRun.IsEnabled,"named click needs target");
        ChangeTarget(fake);
        Tests.Expect(pending?.Op==VoiceOp.Click && lockedTarget==fake && awaitingTarget==null && voiceRun.IsEnabled,"named button stays confirmable");
        ChangeTarget(null);
        Tests.Expect(pending==null && lockedTarget==null && !voiceRun.IsEnabled,"changing target revokes confirmation");
        dictate=true;
        var windowCommand=VoicePlan.Parse("最小化窗口");
        UpdateSpeech("请选择目标窗口",windowCommand.Summary,needsTarget:windowCommand);
        ChangeTarget(fake);
        Tests.Expect(pending==windowCommand && voiceRun.IsEnabled && !activeVoice,"selecting target cannot reparse in dictation mode or auto-run");
        ChangeTarget(null);dictate=false;
        SuggestVoice("打开计算器");
        voiceCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Expect(pending==null && !activeVoice && Hidden(voiceRun) && Hidden(voiceCount)
            && voiceBox.Text=="打开计算器","cancel this step keeps text");
        SuggestVoice("点击付款");
        Tests.Expect(pending==null && mouseExample==null && !voiceRun.IsEnabled,"protected names stay blocked");
        // A synthetic pending command exercises presentation only. Never acquire a real desktop target.
        pending=VoicePlan.Parse("右击");
        consentClock.Restart();
        UpdateSpeech("待确认",pending.Summary);
        Tests.Expect(!voiceRun.IsEnabled && Hidden(voiceRun) && !Hidden(voiceCancel) && !Hidden(voiceCount)
            && voiceHint.Text.Contains("保持鼠标不动"),"pointer confirmation requires speech");
        ConfirmByButton();
        Tests.Expect(pending?.Op==VoiceOp.Mouse && !activeVoice,"button cannot dispatch pointer");
        CancelVoice();
    }
}

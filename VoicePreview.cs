namespace QiMo;

partial class Desk {
    MouseOrder mouseExample;
    VoicePlan awaitingTarget;
    Button voiceCancel;
    TextBlock voiceHint,voiceCount,toastCount;
    ScrollViewer previewScroll;
    int shownSeconds;

    Task StageVoice(VoicePlan plan,WindowRef target,bool spoken){
        lockedTarget=plan.NeedsWindow?target:null;
        pending=plan;consentClock.Restart();
        if(spoken && cfg.VoiceDirect && plan.Quick)return ExecuteVoice();
        if(WakeWaiting)ArmWake(WakeStep.Confirm,commandOrigin);
        string summary=(plan.Inferred?"听到「"+voiceText+"」\n":"")+(lockedTarget==null?"":"目标  "+lockedTarget.Label+"\n")+plan.Summary;
        UpdateSpeech(plan.Inferred?"本地模型建议 · 待确认":"待确认",summary);
        return Task.CompletedTask;
    }

    // Clicking either confirmation button changes the cursor and can change the foreground window.
    bool CanConfirmByButton=>!activeVoice && pending!=null && pending.Op!=VoiceOp.Mouse;
    void ConfirmByButton(){
        if(CanConfirmByButton)_=ExecuteVoice();
    }
    string ConfirmationHint(){
        if(pending?.Op==VoiceOp.Mouse)return WakeWaiting
            ?"保持鼠标不动，说「确认执行」或「取消」。"
            :"保持鼠标不动，再按住 Ctrl + Alt + Q 说「确认执行」。";
        if(WakeWaiting)return "核对后说「确认执行」，或说「取消」。";
        if(external)return "点「执行」，或再按住 Ctrl + Alt + Q 说「确认执行」。";
        return "核对后点「确认执行」。修改指令会取消本次确认。";
    }
    static int SecondsLeft(TimeSpan elapsed)=>Math.Max(0,ConfirmSeconds-(int)elapsed.TotalSeconds);
    void UpdateCountdown(bool force=false){
        int seconds=!activeVoice && (pending!=null || wakeStep==WakeStep.Confirm)
            ?SecondsLeft(consentClock.Elapsed):0;
        if(!force && shownSeconds==seconds)return;
        shownSeconds=seconds;
        void Display(TextBlock label){
            if(label==null)return;
            label.Visibility=seconds>0?Visibility.Visible:Visibility.Collapsed;
            label.Text=seconds>0?$"剩余 {seconds} 秒":"";
            label.Foreground=B(seconds<=10?Gold:Teal);
        }
        Display(voiceCount);Display(toastCount);
    }
    string MouseGuide(MouseOrder order){
        if(order.Visual){
            if(!VisionPack.Ready(cfg))return "请先在下方「屏幕定位」下载视觉模型。此预览未读取屏幕。";
            if(!cfg.VisionEnabled)return "请先在下方「屏幕定位」开启视觉。此预览未读取屏幕。";
            if(!WakeWaiting && listening==null && hotLive)
                return "本次未读取屏幕。在目标窗口按住 Ctrl + Alt + Q 说这条指令，定位后核对位置并手动单击。";
            string start=WakeWaiting?"切到目标窗口，直接说这条指令。"
                :(listening==null?"先开启唤醒。":"")+"在目标窗口说「你好栖模」，再说这条指令。";
            return "本次未读取屏幕。"+start+"定位后核对位置，再说「点击」。";
        }
        if(!WakeWaiting && !hotLive && listening==null)
            return "请先开启唤醒或全局快捷键，再到目标窗口说这条指令。";
        string how="切到目标窗口，";
        if(order.Name=="" && order.Verb!=MouseVerb.Center)how+="把鼠标放在要操作的位置，";
        how+=WakeWaiting?"直接说这条指令。"
            :hotLive?"按住 Ctrl + Alt + Q 说这条指令。"
            :"说「你好栖模」，再说这条指令。";
        if(order.Verb==MouseVerb.Locate)return how+"找到文字后只移动指针，请核对位置。";
        return order.Name!=""?how+"请说出目标的完整名称。":how;
    }
    void UpdatePreview(){
        if(voiceInfo==null)return;
        voiceCaption.Text=voiceState;
        voiceInfo.Text=voiceDetail;
        previewScroll.ScrollToTop();
        voiceHint.Text=mouseExample!=null?MouseGuide(mouseExample)
            :awaitingTarget!=null?"在下方选择窗口即可预览，确认后才会执行。"
            :pending!=null && !activeVoice?ConfirmationHint():"";
        voiceHint.Visibility=voiceHint.Text==""?Visibility.Collapsed:Visibility.Visible;
        voiceRun.IsEnabled=CanConfirmByButton;
        voiceRun.Visibility=voiceRun.IsEnabled?Visibility.Visible:Visibility.Collapsed;
        voiceCancel.Visibility=!activeVoice && (pending!=null || messageTask!=null || visualTarget!=null)
            ?Visibility.Visible:Visibility.Collapsed;
    }
    void ChangeTarget(WindowRef target){
        var plan=awaitingTarget;
        CancelVoice();
        chosen=target;
        if(plan!=null && target!=null){
            // Keep the original interpretation even when wake commands and dictation use different modes.
            commandOrigin=target;
            _=StageVoice(plan,target,spoken:false);
            return;
        }
        UpdateSpeech("已切换目标","输入指令或点「预览」重新核对。");
    }
    FrameworkElement PreviewPanel(){
        voiceCaption=Txt("",14,Teal,true,true);
        voiceCount=Txt("",13,Teal,true);
        voiceInfo=Txt("",15,Ink,false,true).Place(HorizontalAlignment.Stretch,VerticalAlignment.Top);
        voiceHint=Txt("",13,Dim,false,true);
        previewScroll=Scroll(voiceInfo);
        previewScroll.MaxHeight=145;
        var preview=Box(V(Row("* a",voiceCaption,voiceCount.Gap(8)),previewScroll.Gap(0,7),voiceHint.Gap(0,9)),
            "#EAF6F0",11,14,13);
        preview.MinHeight=126;
        voiceRun=Btn("确认执行",ConfirmByButton,"main","check",14,15,10);
        voiceCancel=Btn("取消本步",()=>CancelVoice("已取消本步。"),"line",null,14,15,9);
        var targets=new ComboBox{FontSize=13,Padding=M(7,6),Foreground=B(Ink),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        targets.Items.Add("选择一个已打开的窗口");
        foreach(var t in DesktopActions.Windows()){
            targets.Items.Add(t);
            if(t==chosen)targets.SelectedItem=t;
        }
        if(targets.SelectedIndex<0){chosen=null;targets.SelectedIndex=0;}
        targets.SelectionChanged+=(o,e)=>ChangeTarget(targets.SelectedItem as WindowRef);
        var refresh=Btn("刷新",()=>{
            if(activeVoice)return;
            if(awaitingTarget==null)CancelVoice();
            Render(true);
        },"flat","refresh",12,6,5);
        return Box(V(
            H(Ico("play",Teal,20),Txt("操作预览",17,Ink,true).Gap(8)).Gap(0,4,0,15),
            preview,Row("* a",voiceRun.Gap(0,12,10),voiceCancel.Gap(0,12)),
            Line().Gap(0,17,0,10),
            Row("* a",Txt("目标窗口",14,Ink,true),refresh),
            targets.Gap(0,8,0,8),
            Txt("用于输入文字、控制窗口和点击指定按钮。鼠标口令只跟随前台窗口。",12,Dim,false,true)),
            "White",14,18,17,Rule);
    }
}

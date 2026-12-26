using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace QiMo;
partial class Desk {
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint vk);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    const int HotId=0x3150,StopId=0x3151;
    readonly VoiceDecoder decoder=new();
    readonly DispatcherTimer voiceTicker=new(){Interval=TimeSpan.FromMilliseconds(55)};
    readonly Stopwatch voiceWatch=new();
    readonly Stopwatch consentClock=new();
    readonly Stopwatch toastClock=new();
    Recorder recorder;
    CancellationTokenSource voiceJob,packJob;
    IntPtr voiceHandle;
    HwndSource voiceSource;
    Window overlay;
    bool hotLive,stopLive,dictate,external,settingText;
    string lastSource="",voiceText="",voiceState="等待指令",voiceDetail="试试「鼠标移到搜索」，再说「点击」。打开唤醒后，可以连续说指令。",packageStatus="";
    int heldKey;
    WindowRef chosen,lockedTarget,commandOrigin;
    MouseStart lockedMouse;
    VoicePlan pending;
    Button voiceRun,voicePlanButton,micButton,toastRun;
    FrameworkElement toastControls;
    TextBlock voiceInfo,voiceCaption,micLabel,packInfo,toastText;
    TextBox voiceBox;
    bool activeVoice=>recorder!=null || voiceJob!=null;
    void InitVoice(){
        visualIdle.Tick+=(o,e)=>UnloadVision();
        voiceHandle=new WindowInteropHelper(this).Handle;
        voiceSource=HwndSource.FromHwnd(voiceHandle);
        voiceSource.AddHook(VoiceMessage);
        SetShortcut();
        InitWake();
        PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape && (activeVoice||pending!=null||WakeWaiting)){CancelVoice("已停止",true);e.Handled=true;}
            if(e.Key==Key.F8 && page==6 && !e.IsRepeat && !activeVoice){e.Handled=true;BeginSpeech(0x77,false);}
        };
        Deactivated+=(o,e)=>{if(recorder!=null && !external)CancelVoice();};
        voiceTicker.Tick+=(o,e)=>{
            if(WakeExpired())return;
            if(recorder!=null){
                if(voiceWatch.Elapsed.TotalSeconds>=20 || (heldKey!=0 && (GetAsyncKeyState(heldKey)&0x8000)==0)){
                    FinishSpeech();return;
                }
                if(micLabel!=null)micLabel.Text=$"正在听   {voiceWatch.Elapsed.TotalSeconds:0.0} s";
            }
            if(pending!=null && !activeVoice && consentClock.Elapsed.TotalSeconds>=ConfirmSeconds)CancelVoice("确认已过期，请重新发出指令。");
            if(overlay!=null && !WakeWaiting && !activeVoice && pending==null && toastClock.Elapsed.TotalSeconds>5)HideSpeech();
            if(overlay!=null && wakeStep==WakeStep.Command && !activeVoice && pending==null && messageTask==null
                && toastClock.Elapsed.TotalSeconds>5 && toastControls.Visibility==Visibility.Visible){
                toastText.Text=visualTarget==null?"正在听  ·  说「结束」退出":"核对位置后说「点击」 · 说「取消」放弃定位";
                toastControls.Visibility=Visibility.Collapsed;
            }
            if(visualTarget?.Expired==true && overlay!=null && !activeVoice && pending==null &&
                toastControls.Visibility==Visibility.Collapsed && !toastText.Text.StartsWith("定位已过期"))
                toastText.Text="定位已过期  ·  请重新描述目标，或说「取消」";
            if(overlay==null && !activeVoice && pending==null)voiceTicker.Stop();
        };
    }
    void SetShortcut(){
        if(hotLive)UnregisterHotKey(voiceHandle,HotId);
        hotLive=cfg.VoiceHotkey && voiceHandle!=IntPtr.Zero && RegisterHotKey(voiceHandle,HotId,0x4003,0x51);
    }
    IntPtr VoiceMessage(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg!=0x0312 || shuttingDown)return IntPtr.Zero;
        if(w.ToInt32()==HotId && hotLive){
            handled=true;
            if(!activeVoice && reply==null && loading==null && IsEnabled)BeginSpeech(0x51,true);
        }else if(w.ToInt32()==StopId && stopLive){handled=true;CancelVoice("已停止",true);}
        return IntPtr.Zero;
    }
    void HideSpeech(){
        var old=overlay;overlay=null;toastText=null;toastRun=null;toastControls=null;old?.Close();
    }
    void CloseVoice(){
        SystemEvents.SessionSwitch-=OnSessionSwitch;
        SystemEvents.PowerModeChanged-=OnPowerChanged;
        StopWake();
        CancelVoice();packJob?.Cancel();visionDownload?.Cancel();UnloadVision();
        voiceTicker.Stop();HideSpeech();
        if(hotLive)UnregisterHotKey(voiceHandle,HotId);
        voiceSource?.RemoveHook(VoiceMessage);
        decoder.Dispose();
    }
    void UpdateSpeech(string state,string message){
        voiceState=state;voiceDetail=message;
        if(shuttingDown)return;
        bool busy=activeVoice, waiting=pending!=null && !busy;
        if(busy||waiting||WakeWaiting){
            if(!stopLive && voiceHandle!=IntPtr.Zero)stopLive=RegisterHotKey(voiceHandle,StopId,0x4003,0x58);
            voiceTicker.Start();
        }else if(stopLive){UnregisterHotKey(voiceHandle,StopId);stopLive=false;}
        if(page==6){
            if(voiceInfo!=null)voiceInfo.Text=message;
            if(voiceCaption!=null)voiceCaption.Text=state;
            if(voiceBox!=null){
                voiceBox.IsReadOnly=busy;
                if(voiceBox.Text!=voiceText){
                    settingText=true;voiceBox.Text=voiceText;settingText=false;
                }
            }
            if(voiceRun!=null)voiceRun.IsEnabled=waiting;
            if(voicePlanButton!=null)voicePlanButton.IsEnabled=!busy && !string.IsNullOrWhiteSpace(voiceText);
            if(micButton!=null)micButton.IsEnabled=voiceJob==null;
            if(micLabel!=null)micLabel.Text=recorder==null?"按住说话":"正在听…";
        }
        if(!external && !WakeWaiting)return;
        if(overlay==null){
            toastText=Txt("",14,Ink,false,true);
            toastRun=Btn("执行",()=>_=ExecuteVoice(),"main","play",13,12,7);
            var cancel=Btn("取消",()=>CancelVoice(),"line",null,13,10,7);
            var end=Btn("结束会话",()=>CancelVoice("会话已结束。",true),"warn",null,13,10,7);
            toastControls=H(toastRun,cancel.Gap(8),end.Gap(8)).Place(HorizontalAlignment.Right).Gap(0,8);
            var area=SystemParameters.WorkArea;
            overlay=new Window{Title="栖模语音",ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
                AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,Width=Math.Min(470,area.Width),
                SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily,
                Content=Box(V(Row("a *",H(Ico("mic",Teal),Txt("栖模",14,Teal,true).Gap(6)).Gap(0,0,14),toastText),
                    toastControls),"White",14,18,14,"#80B8A9")};
            overlay.Left=area.Left+(area.Width-overlay.Width)/2;overlay.Top=area.Top+18;
            overlay.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)CancelVoice("已停止",true);};
            overlay.Closed+=(o,e)=>{if(overlay==o){overlay=null;toastText=null;toastRun=null;if(activeVoice||pending!=null||WakeWaiting)CancelVoice("已停止",true);}};
            overlay.Show();
        }
        string hint=waiting?(WakeWaiting?"\n直接说「确认执行」或「取消」。":"\n点执行，或再按住快捷键说「确认执行」。"):"";
        if((busy||waiting||WakeWaiting)&&stopLive)hint+="  Ctrl+Alt+X 停止";
        toastText.Text=state+(WakeWaiting?"  ·  说「结束」退出":"")+"\n"+message+hint;
        toastControls.Visibility=Visibility.Visible;
        toastRun.Visibility=waiting?Visibility.Visible:Visibility.Collapsed;
        toastClock.Restart();voiceTicker.Start();
    }
    void CancelVoice(string msg="任务已取消。",bool end=false){
        ResetWake(end);
        messageTask=null;queuedMessage=null;openingWeChat=false;
        var job=voiceJob;voiceJob=null;job?.Cancel();
        recorder?.Dispose();recorder=null;
        if(micButton?.IsMouseCaptured==true)micButton.ReleaseMouseCapture();
        pending=null;lockedTarget=null;lockedMouse=null;visualTarget=null;commandOrigin=null;external=WakeWaiting;
        if(!WakeWaiting)HideSpeech();
        UpdateSpeech(WakeWaiting?"我在听":"已停止",msg);
    }
    WindowRef VoiceTarget(IntPtr fg)=>fg!=voiceHandle && (overlay==null || fg!=new WindowInteropHelper(overlay).Handle)
        ?DesktopActions.Inspect(fg):chosen;
    void BeginSpeech(int key,bool global){
        if(activeVoice || shuttingDown || reply!=null || loading!=null)return;
        external=global;
        if(!global)HideSpeech();
        var fg=DesktopActions.GetForegroundWindow();
        var target=global?VoiceTarget(fg):chosen;
        if(!cfg.WindowsSpeech && !VoicePack.Ready(VoicePack.Folder(cfg))){
            pending=null;UpdateSpeech("请先准备识别器","在栖模「语音操作」下载 SenseVoice 或选用 Windows 离线识别。");return;
        }
        try{
            if(!WakeWaiting)ResetWake();
            if(wakeMic!=null){ReleaseWakeMic();ShowWakeState("手动录音");}
            recorder=new Recorder();heldKey=key;voiceWatch.Restart();
            recordingTarget=target;
            UpdateSpeech("正在听 · 松开结束",dictate?"听写模式，仅作为文字。":"请说一句电脑操作指令。");
        }catch(Exception ex){pending=null;UpdateSpeech("未能录音",Friendly(ex));}
    }
    WindowRef recordingTarget;
    void FinishSpeech(){
        if(recorder==null)return;
        var mic=recorder;recorder=null;
        if(micButton?.IsMouseCaptured==true)micButton.ReleaseMouseCapture();
        try{_=PrepareVoice(mic.Finish(),recordingTarget);}
        catch(Exception e){pending=null;UpdateSpeech("未能录音",Friendly(e));}
    }
    async Task PrepareVoice(byte[] data,WindowRef target,string wakeCommand=null,MouseStart pointer=null){
        if(activeVoice || shuttingDown)return;
        var previous=pending;var before=lockedTarget;
        pending=null;
        using var job=voiceJob=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try{
            pointer??=DesktopActions.MouseOrigin(DesktopActions.GetForegroundWindow());
            bool fromWake=wakeCommand!=null;
            if(data!=null || fromWake){
                string text=wakeCommand;
                if(!fromWake){
                    UpdateSpeech("正在本机识别",cfg.WindowsSpeech?"Windows 简体中文":"SenseVoice Small  ·  CPU");
                    var dir=VoicePack.Folder(cfg);bool system=cfg.WindowsSpeech;
                    text=await Task.Run(()=>decoder.Decode(data,dir,system,job.Token));
                }
                if(job!=voiceJob)return;
                if(text.Length==0)throw new IOException("未识别到文字，请再说一次。");
                if(!fromWake && WakeWaiting && !dictate){
                    voiceJob=null;pending=previous;lockedTarget=before;
                    await HearWake(text,target,pointer);return;
                }
                var control=VoicePlan.Parse(text).Op;
                if(previous!=null && control==VoiceOp.Stop){CancelVoice();return;}
                if(previous!=null && control==VoiceOp.Confirm){
                    if(consentClock.Elapsed.TotalSeconds>=45)throw new IOException("确认已过期，请重新发出指令。");
                    if(commandOrigin!=null && commandOrigin!=target)throw new IOException("目标窗口已变化，确认已作废。");
                    voiceJob=null;pending=previous;lockedTarget=before;
                    await ExecuteVoice();return;
                }
                voiceText=text;
            }
            var plan=VoicePlan.Parse(voiceText,dictate && !fromWake);
            if(fromWake && plan.Op==VoiceOp.Click)plan=new(VoiceOp.Mouse,Mouse:new(MouseVerb.Left,plan.Data));
            if(plan.Op==VoiceOp.Unknown && (!dictate || fromWake) && engine.Ready && reply==null && voiceText.Length<=80){
                UpdateSpeech("本地模型理解中",engine.Name+"   ·   "+voiceText);
                plan=await engine.PlanVoice(voiceText,job.Token);
            }
            if(job!=voiceJob)return;
            job.Token.ThrowIfCancellationRequested();
            commandOrigin=target;
            if(plan.Op==VoiceOp.Focus && plan.Data!="")target=DesktopActions.Resolve(plan.Data);
            if(plan.Op==VoiceOp.Mouse){
                target=DesktopActions.Inspect(pointer.Foreground,allowSelf:voiceHandle);
                if(target==null || pointer.Foreground!=DesktopActions.GetForegroundWindow())
                    throw new IOException("请在普通应用窗口内操作鼠标，保持窗口在前台。");
                lockedMouse=plan.Mouse is {Name:"",Verb:MouseVerb.Left or MouseVerb.Right or MouseVerb.Double}
                    ?pointer with{Pin=visualTarget}:pointer;
            }else lockedMouse=null;
            voiceJob=null;
            if(!plan.Executable){
                var reason=plan.Summary;
                if(plan.Op==VoiceOp.Unknown && !engine.Ready)reason+=" 也可先加载本地对话模型。";
                UpdateSpeech("未执行",reason);return;
            }
            if(plan.NeedsWindow && target==null){
                UpdateSpeech("请选择目标窗口","可在目标窗口按住 Ctrl+Alt+Q 说话，或在下方选择窗口后重新预览。");return;
            }
            if(external && plan.Data.Length>100){
                UpdateSpeech("请在语音操作页核对","文字较长，已保留识别结果。请在主窗口手动确认。");return;
            }
            lockedTarget=plan.NeedsWindow?target:null;
            pending=plan;consentClock.Restart();voiceTicker.Start();
            if((data!=null || fromWake) && cfg.VoiceDirect && plan.Quick){
                await ExecuteVoice();return;
            }
            if(WakeWaiting)ArmWake(WakeStep.Confirm,commandOrigin);
            lastSource=plan.Inferred?"本地模型建议":"待确认";
            string summary=(plan.Inferred?"听到「"+voiceText+"」\n":"")+(lockedTarget==null?"":"目标  "+lockedTarget.Label+"\n")+plan.Summary;
            UpdateSpeech(lastSource+" · "+ConfirmSeconds+" 秒内有效",summary);
        }catch(Exception e){
            if(job==voiceJob){voiceJob=null;UpdateSpeech("未执行",job.IsCancellationRequested?"识别或规划超时。":Friendly(e));}
        }
    }
    async Task ExecuteVoice(){
        if(pending==null || activeVoice || shuttingDown || WakeExpired())return;
        ResetWake();
        if(consentClock.Elapsed.TotalSeconds>=45){CancelVoice("确认已过期。");return;}
        var plan=pending;pending=null;
        var target=lockedTarget;lockedTarget=null;
        var pointer=lockedMouse;lockedMouse=null;
        bool visual=plan.Mouse?.Visual==true;
        visualTarget=null;
        using var action=voiceJob=new CancellationTokenSource(TimeSpan.FromSeconds(visual?65:18));
        UpdateSpeech("正在执行",plan.Summary);
        var popup=plan.Op==VoiceOp.Mouse?overlay:null;
        try{
            if(visual){
                var model=await PrepareVision(action);
                if(voiceJob!=action)return;
                UpdateSpeech("Qwen3-VL 正在定位",plan.Mouse.Name+" · 只移动鼠标，不会自动点击。");
                popup?.Hide();
                await Task.Delay(100,action.Token);
                var mark=await DesktopActions.PointVisually(plan.Mouse,target,pointer,model,action.Token);
                if(voiceJob!=action)return;
                ResetWake();
                visualTarget=mark;voiceJob=null;
                UpdateSpeech("请核对鼠标位置","已移到「"+plan.Mouse.Name+"」的候选位置。正确请在 45 秒内说「点击」，也可重新描述或说「取消」。");
                return;
            }
            popup?.Hide();
            openingWeChat=WakeWaiting && plan.Op==VoiceOp.WeChat;
            if(plan.Op is VoiceOp.WeChat or VoiceOp.NewWeChat)wechatAccount=null;
            var result=await DesktopActions.Run(plan,target,action.Token,external?commandOrigin?.Handle??IntPtr.Zero:IntPtr.Zero,pointer);
            if(voiceJob!=action)return;
            if(openingWeChat)wechatAccount=DesktopActions.CurrentWeChat();
            openingWeChat=false;
            voiceJob=null;UpdateSpeech("任务结果",result);
            var next=queuedMessage;queuedMessage=null;
            if(next!=null && WakeWaiting)await HearWake(next,wechatAccount);
        }catch(Exception e){
            if(voiceJob!=action)return;
            openingWeChat=false;queuedMessage=null;
            voiceJob=null;UpdateSpeech("操作已停止",action.IsCancellationRequested?"操作超时，请检查目标窗口。":Friendly(e));
        }finally{
            if(popup!=null && popup==overlay && !shuttingDown){
                popup.Show();
                var area=SystemParameters.WorkArea;
                if(visualTarget!=null){
                    var p=popup.PointFromScreen(new Point(visualTarget.Point.X,visualTarget.Point.Y));
                    if(p.Y<popup.ActualHeight+25 && p.X>=-20 && p.X<=popup.ActualWidth+20)
                        popup.Top=area.Bottom-popup.ActualHeight-32;
                }else popup.Top=area.Top+18;
            }
        }
    }

    void SuggestVoice(string text){
        if(activeVoice)return;
        CancelVoice();voiceText=text;UpdateSpeech("待预览","请核对指令和操作范围。");
        _=PrepareVoice(null,chosen);
    }
    async Task FetchVoice(){
        if(packJob!=null){packJob.Cancel();return;}
        if(activeVoice || visionDownload!=null)return;
        hw.Refresh(cfg);
        if(hw.Card==null){Warn("没有可用物理网卡。请先连接网络。");return;}
        if(!Ask("将从魔搭直连下载约 240 MB 的 SenseVoice Small 量化权重和词表，并按固定摘要复核。\n\n"+VoicePack.Folder(cfg)+"\n\n下载后可离线识别。","准备本地语音模型"))return;
        using var j=packJob=new CancellationTokenSource();
        packageStatus="准备下载…";Render(true);
        try{
            await VoicePack.Ensure(VoicePack.Folder(cfg),hw.Card,new Progress<Transfer>(p=>{
                if(packJob!=j)return;
                packageStatus=p.Stage+"   "+(100.0*p.Done/p.Size).ToString("0")+"%";
                if(packInfo!=null)packInfo.Text=packageStatus;
            }),j.Token);
            cfg.WindowsSpeech=false;Save();packageStatus="校验通过";
            if(cfg.WakeEnabled)RestartWake();
        }catch(Exception ex){packageStatus=j.IsCancellationRequested?"已暂停，可继续下载。":Friendly(ex);}
        finally{packJob=null;if(page==6 && !shuttingDown && !activeVoice)Render(true);}
    }
    FrameworkElement WakePanel(){
        wakeStatus=Txt(wakeState,12,Teal,true);
        var label=H(Ico("mic",Teal,21),Txt("你好栖模",17,Ink,true).Gap(10),
            Box(wakeStatus,"White",7,9,3).Gap(10));
        var toggle=Btn(cfg.WakeEnabled?"关闭唤醒":"开启唤醒",()=>{
            if(!cfg.WakeEnabled && !VoicePack.Ready(VoicePack.Folder(cfg))){
                Warn("请先在下方下载 SenseVoice 离线识别模型。");return;
            }
            cfg.WakeEnabled=!cfg.WakeEnabled;
            RestartWake();Save();
            if(!cfg.WakeEnabled)UpdateSpeech("唤醒已关闭","可以按住 F8 说话。");
            else if(listening!=null)UpdateSpeech("等待指令","说「你好栖模，打开微信」试试。");
            Render(true);
        },cfg.WakeEnabled?"line":"main");
        var description=cfg.WakeEnabled?"一次唤醒，连续说指令。「取消」停止当前操作，「结束」退出会话。":"开启后在本机持续使用麦克风。一次唤醒后可连续说指令，直到说「结束」。";
        return Box(Row("* a",V(label,Txt(description,12,Dim,false,true).Gap(0,4)),toggle.Gap(10)),
            cfg.WakeEnabled?"#E4F4EE":"White",13,18,12,cfg.WakeEnabled?"#C4E4D8":Rule);
    }
    FrameworkElement VoicePage(){
        var title=TitleBlock("语音操作","本机离线识别，录音和口令不写入聊天记录。",
            Btn("结束会话",()=>CancelVoice("已停止",true),"warn","stop"));
        var modes=H();
        foreach(var kv in new[]{("指令",false),("听写",true)}){
            modes.Children.Add(Btn(kv.Item1,()=>{
                if(activeVoice||dictate==kv.Item2)return;
                CancelVoice();dictate=kv.Item2;voiceText="";Render(true);
            },dictate==kv.Item2?"soft":"flat",null,13,15,7).Gap(4));
        }
        var top=Row("* a",H(Ico("mic",Teal,21),Txt(dictate?"写入空白输入框":"说出要做的事",17,Ink,true).Gap(9)),modes);
        micButton=Btn("",()=>{},"main",null,16,20,14);
        micLabel=Txt("按住说话",16,"White",true);
        micButton.Content=H(Ico("mic","White",21),micLabel.Gap(9),Txt("F8",13,"#C9F2E4",true).Gap(12));
        micButton.PreviewMouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;
            if(!activeVoice){BeginSpeech(0,false);if(recorder!=null)micButton.CaptureMouse();}
        };
        micButton.PreviewMouseLeftButtonUp+=(o,e)=>{e.Handled=true;if(heldKey==0)FinishSpeech();};
        micButton.LostMouseCapture+=(o,e)=>{if(recorder!=null && heldKey==0)CancelVoice();};
        voiceBox=new TextBox{Text=voiceText,MinHeight=52,MaxHeight=108,Padding=M(4,5),TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Background=Brushes.Transparent,BorderThickness=new Thickness(0),FontSize=15,Foreground=B(Ink),MaxLength=1000};
        voiceBox.TextChanged+=(o,e)=>{
            if(settingText||activeVoice)return;
            ResetWake();messageTask=null;voiceText=voiceBox.Text;pending=null;lockedTarget=null;external=false;HideSpeech();
            UpdateSpeech("已编辑","点击「预览」重新解析。");
        };
        voiceBox.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter && !activeVoice){e.Handled=true;SuggestVoice(voiceBox.Text);}};
        voicePlanButton=Btn("预览",()=>SuggestVoice(voiceBox.Text),"soft","play",13,12,9);
        var commands=new WrapPanel();
        foreach(var example in dictate?new[]{"明天下午三点开会","打开计算器"}:new[]{"点击","右击","双击","往上滑","下滑","点那块","点右上角那个齿轮","鼠标移到搜索","向右移50像素","点击刷新","打开 ChatGPT","打开微信"})
            commands.Children.Add(Btn(example,()=>SuggestVoice(example),"line",null,12,7,6).Gap(0,0,6,6));
        var left=Box(V(top,micButton.Gap(0,18,0,8),
            Txt(hotLive?"全局按住 Ctrl + Alt + Q，在目标窗口说话。":"按住上方按钮或本窗口 F8，松开后识别。",12,Dim,false,true),
            Txt("识别结果  /  支持文字指令",13,Ink,true).Gap(0,19,0,8),
            Box(Row("* a",voiceBox,voicePlanButton),"#F8FBFA",10,9,7,Rule),
            Txt("示例",13,Ink,true).Gap(0,16,0,8),commands),"White",14,18,17,Rule);
        var targets=new ComboBox{FontSize=13,Padding=M(7,6),Foreground=B(Ink),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        targets.Items.Add("从目标窗口按全局快捷键，或在此选择");
        foreach(var t in DesktopActions.Windows()){
            targets.Items.Add(t);
            if(t==chosen)targets.SelectedItem=t;
        }
        if(targets.SelectedIndex<0){chosen=null;targets.SelectedIndex=0;}
        targets.SelectionChanged+=(o,e)=>{
            CancelVoice();
            chosen=targets.SelectedItem as WindowRef;
            pending=null;external=false;HideSpeech();UpdateSpeech("已切换目标","请重新预览指令。");
        };
        voiceCaption=Txt(voiceState,14,Teal,true,true);
        voiceInfo=Txt(voiceDetail,14,Ink,false,true);
        voiceRun=Btn("确认执行",()=>_=ExecuteVoice(),"main","check",14,15,10);
        var preview=Scroll(voiceInfo.Gap(0,9));preview.MinHeight=87;preview.MaxHeight=175;
        var right=Box(V(Row("* a",Txt("操作目标",16,Ink,true),
                Btn("刷新",()=>{if(!activeVoice){CancelVoice();Render(true);}},"flat","refresh",12,6,5)),
            targets.Gap(0,12,0,10),Txt("鼠标作用于前台窗口。按外观找图标时只移动指针，核对后说「点击」。",12,Dim,false,true),
            Box(V(voiceCaption,preview),"#EAF6F0",11,13,12).Gap(0,16,0,12),
            voiceRun,Txt("待确认时说「确认执行」。微信消息请核对后说「确认发送」。说「结束」或按 Ctrl + Alt + X 退出会话。",12,Dim,false,true).Gap(0,10)),
            "White",14,18,17,Rule);
        var ready=VoicePack.Ready(VoicePack.Folder(cfg));
        packInfo=Txt(packageStatus!=""?packageStatus:ready?"SenseVoice Small · 已安装，首次识别时校验":"约 240 MB，下载后可离线使用",12,Dim,false,true);
        var settings=V(Row("* a",V(Txt("离线语音识别",15,Ink,true),packInfo.Gap(0,6)),
            H(Btn("SenseVoice",()=>{if(!activeVoice){CancelVoice();cfg.WindowsSpeech=false;Save();Render(true);}},!cfg.WindowsSpeech?"soft":"flat"),
              Btn("Windows",()=>{if(!activeVoice){CancelVoice();cfg.WindowsSpeech=true;Save();Render(true);}},cfg.WindowsSpeech?"soft":"flat").Gap(5),
              ready?null:Btn(packJob==null?"下载":"暂停",()=>_=FetchVoice(),"line","download",12,10,7).Gap(6))),
            Line().Gap(0,13,0,13));
        settings.Children.Add(VisionPanel());
        settings.Children.Add(Line().Gap(0,13,0,13));
        var local=cfg.Files().OrderByDescending(f=>Path.GetFileName(f).Contains("Nanbeige",StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        settings.Children.Add(Row("* a",V(Txt("本地指令理解",15,Ink,true),
            Txt(engine.Ready?engine.Name+"  ·  口令未命中时给出建议":"常用口令已可用。加载本机 GGUF 可理解更多说法。",12,Dim,false,true).Gap(0,6)),
            engine.Ready?Tag("已加载"):Btn(local==null?"选择模型":"加载本地模型",()=>{if(!activeVoice){if(local==null)Go(1);else _=Launch(local,6);}},"line","cube",13,10,8)
                .Help(local==null?"前往本地模型":Path.GetFileName(local))));
        var hot=new CheckBox{IsChecked=cfg.VoiceHotkey,Content=cfg.VoiceHotkey&&!hotLive?"全局快捷键冲突 · 可用 F8":"全局 Ctrl + Alt + Q",Foreground=B(Dim),FontSize=13};
        hot.Click+=(o,e)=>{CancelVoice();cfg.VoiceHotkey=hot.IsChecked==true;SetShortcut();Save();Render(true);};
        var direct=new CheckBox{IsChecked=cfg.VoiceDirect,Content="说完即执行",FontSize=13,Foreground=B(Ink),FontWeight=FontWeights.SemiBold};
        direct.Click+=(o,e)=>{CancelVoice();cfg.VoiceDirect=direct.IsChecked==true;Save();
            UpdateSpeech("等待指令",cfg.VoiceDirect?"唤醒后可直接打开应用、操作窗口和控制鼠标。":"语音指令将在确认后执行。");};
        var options=Row("a * a",direct,Txt("唤醒后可直接操作鼠标、打开应用或切换窗口。输入文字仍需确认。",12,Dim,false,true).Gap(10,0,10),hot);
        var wake=WakePanel();
        UpdateSpeech(voiceState,voiceDetail);
        return V(title,wake,options.Gap(4,13,4,15),Row("1.1* *",left.Gap(0,0,14),right),Box(settings,"White",14,19,17,Rule).Gap(0,15),
            Txt("「打开微信」优先使用已登录窗口。「登录新微信」请求新的登录窗口。连续说「给小明发消息」和正文，核对后说「确认发送」。微信界面只在本机识别。",12,Dim,false,true).Gap(1,12));
    }
}

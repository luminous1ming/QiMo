using System.Text.RegularExpressions;
namespace QiMo;

static class WakePhrase {
    // SenseVoice transcribes the name phonetically. A greeting in the middle of speech is not a wake event.
    static readonly Regex Prefix=new(@"\A\s*你\s*好[\s，,。.!！、]*(?!期\s*末\s*(?:考|复习|成绩|测验))"+
        @"(?:[栖棲七期齐奇骑琪祺其启棋琦旗西希]\s*[模摩魔磨莫墨默末膜沫]|qi\s*mo(?![a-z]))[\s，,。.!！?？、：:]*",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static bool Split(string input,out string command){
        var match=Prefix.Match(input);
        command=match.Success?input[match.Length..].Trim():input;
        return match.Success;
    }
}

// 16 kHz, 16-bit mono. Keep the onset, wait for a pause and drop an overlong utterance in full.
sealed class SpeechSegment {
    public const int FrameBytes=1600; // 50 ms
    const int Lead=5,Silence=11,Limit=240;
    readonly byte[] audio=new byte[Limit*FrameBytes];
    int frames,loud,quiet,noiseFrames;
    double floor=45,minimum=double.MaxValue;
    bool overflow;
    public bool Speaking {get;private set;}
    public void Reset(){
        CryptographicOperations.ZeroMemory(audio.AsSpan(0,frames*FrameBytes));
        frames=loud=quiet=0;
        Speaking=overflow=false;
    }
    public byte[] Push(byte[] frame){
        if(frame.Length!=FrameBytes)throw new ArgumentException(nameof(frame));
        double sum=0;
        for(int i=0;i<frame.Length;i+=2){
            double s=BitConverter.ToInt16(frame,i);
            sum+=s*s;
        }
        double rms=Math.Sqrt(sum/(FrameBytes/2));
        // Also learn steady fan/microphone noise if the very first frames already exceed the threshold.
        minimum=Math.Min(minimum,rms);
        if(++noiseFrames==30){
            floor=Math.Min(minimum,500);
            minimum=double.MaxValue;noiseFrames=0;
        }
        bool audible=rms>Math.Max(Speaking?90:145,floor*(Speaking?1.7:2.8));
        if(!Speaking){
            if(!audible)floor+=0.08*(rms-floor);
            if(frames==Lead){
                Buffer.BlockCopy(audio,FrameBytes,audio,0,(Lead-1)*FrameBytes);
                frames--;
            }
            if(!audible)loud=0;
            Speaking=audible && loud>=1;
        }
        if(audible)loud++;
        if(frames<Limit)Buffer.BlockCopy(frame,0,audio,frames++*FrameBytes,FrameBytes);
        else overflow=true;
        if(!Speaking)return null;
        if(audible)quiet=0;
        else quiet++;
        if(quiet<Silence)return null;
        var clip=!overflow && loud>=4?audio[..((frames-quiet+3)*FrameBytes)]:null;
        Reset();
        return clip;
    }
}

partial class Desk {
    enum WakeStep { Standby, Command, Confirm }
    const int ConfirmSeconds=45;
    readonly DispatcherTimer wakePoll=new(){Interval=TimeSpan.FromMilliseconds(45)};
    readonly SpeechSegment segment=new();
    readonly byte[] wakeFrame=new byte[SpeechSegment.FrameBytes];
    readonly Stopwatch micClock=new();
    Recorder wakeMic;
    CancellationTokenSource listening;
    WakeStep wakeStep;
    IntPtr segmentWindow;
    MouseStart segmentMouse;
    WindowRef wakeTarget;
    int wakeEpoch;
    bool decoding,sessionLocked,suspended,segmentCanConfirm;
    TextBlock wakeStatus,wakeNav;
    string wakeState="已关闭";
    bool WakeWaiting=>wakeStep!=WakeStep.Standby;
    void ShowWakeState(string state){
        wakeState=state;
        if(wakeStatus!=null)wakeStatus.Text=state;
        if(wakeNav!=null)wakeNav.Text="语音唤醒 · "+state;
    }
    void InitWake(){
        wakePoll.Tick+=(s,e)=>PollWake();
        SystemEvents.SessionSwitch+=OnSessionSwitch;
        SystemEvents.PowerModeChanged+=OnPowerChanged;
        StartWake();
    }
    void OnSessionSwitch(object sender,SessionSwitchEventArgs e){
        if(e.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock))return;
        Dispatcher.InvokeAsync(()=>{
            sessionLocked=e.Reason==SessionSwitchReason.SessionLock;
            RestartWake();
        });
    }
    void OnPowerChanged(object sender,PowerModeChangedEventArgs e){
        if(e.Mode==PowerModes.StatusChange)return;
        Dispatcher.InvokeAsync(()=>{suspended=e.Mode==PowerModes.Suspend;RestartWake();});
    }
    void RestartWake(){
        if(shuttingDown)return;
        CancelVoice("唤醒状态已更新。",true);
        StopWake();
        StartWake();
    }
    void ResetWake(bool end=false){
        wakeEpoch++;
        wakeStep=(!end && WakeWaiting)?WakeStep.Command:WakeStep.Standby;wakeTarget=null;
        segment.Reset();
        if(end){messageTask=null;wechatAccount=null;}
        if(wakeMic!=null || WakeWaiting)ShowWakeState(WakeWaiting?"会话中":"等待唤醒");
    }
    void ReleaseWakeMic(){
        wakeMic?.Dispose();wakeMic=null;
        CryptographicOperations.ZeroMemory(wakeFrame);
        segment.Reset();
    }
    void StopWake(){
        wakePoll.Stop();
        var old=listening;listening=null;
        old?.Cancel();old?.Dispose();
        ReleaseWakeMic();ResetWake(true);
        ShowWakeState(cfg.WakeEnabled?"已暂停":"已关闭");
    }
    async void StartWake(){
        if(!cfg.WakeEnabled || shuttingDown || suspended || sessionLocked || listening!=null)return;
        var session=listening=new CancellationTokenSource();
        var token=session.Token;
        var dir=VoicePack.Folder(cfg);
        try{
            ShowWakeState("准备中");
            await Task.Run(()=>decoder.Prepare(dir,token));
            if(listening!=session)return;
            wakePoll.Start();PollWake();
        }catch(Exception e){
            if(listening!=session)return;
            StopWake();ShowWakeState("不可用");
            UpdateSpeech("唤醒未开启",Friendly(e)+" 请检查 SenseVoice 并重新开启唤醒。");
        }
    }
    void PollWake(){
        if(listening==null || recorder!=null || shuttingDown)return;
        try{
            if(wakeMic==null){
                wakeMic=new Recorder(true);
                micClock.Restart();
                ShowWakeState(WakeWaiting?"会话中":"等待唤醒");
            }
            if(decoding)return;
            bool skip=!IsEnabled || (!WakeWaiting && (activeVoice || loading!=null || reply!=null || pending!=null));
            // A stalled UI can fill the entire capture queue. Never run a stale command on resume.
            if(micClock.Elapsed.TotalSeconds>=2){
                if(!wakeMic.ReadFrame(wakeFrame))throw new IOException("麦克风没有返回音频，请检查设备。");
                ReleaseWakeMic();
                if(WakeWaiting)CancelVoice("录音中断，已取消。");
                return;
            }
            if(skip)segment.Reset();
            while(wakeMic.ReadFrame(wakeFrame)){
                micClock.Restart();
                if(skip)continue;
                bool started=segment.Speaking;
                var clip=segment.Push(wakeFrame);
                if(!started && segment.Speaking){
                    segmentWindow=DesktopActions.GetForegroundWindow();
                    segmentMouse=DesktopActions.MouseOrigin(segmentWindow);
                    segmentCanConfirm=wakeStep==WakeStep.Confirm;
                }
                if(clip==null)continue;
                _=DecodeWake(clip,segmentWindow,listening,wakeEpoch,segmentCanConfirm,segmentMouse);
                break;
            }
        }catch(Exception e){
            StopWake();CancelVoice();ShowWakeState("设备异常");
            UpdateSpeech("唤醒已暂停",Friendly(e)+" 请重新开启唤醒。");
        }finally{CryptographicOperations.ZeroMemory(wakeFrame);}
    }
    async Task DecodeWake(byte[] pcm,IntPtr foreground,CancellationTokenSource session,int epoch,bool canConfirm,MouseStart pointer=null){
        var token=session.Token;
        var dir=VoicePack.Folder(cfg);
        try{
            string text;
            decoding=true;
            bool standby=!WakeWaiting;
            try{text=await Task.Run(()=>decoder.Decode(pcm,dir,false,token,standby));}
            finally{decoding=false;}
            if(session!=listening || epoch!=wakeEpoch || !IsEnabled || (pending!=null && !WakeWaiting) || text.Length==0)return;
            if(!WakePhrase.Split(text,out string words) && !WakeWaiting)return;
            if(WakeWaiting && EndOrCancel(words))return;
            // A phrase begun while selecting a recipient cannot approve a later preview.
            if(wakeStep==WakeStep.Confirm && !canConfirm)return;
            if(loading!=null || reply!=null)return;
            if(activeVoice){
                if(openingWeChat && WeChatRequest.TryStart(words,out _))queuedMessage=words;
                return;
            }
            var current=DesktopActions.GetForegroundWindow();
            if(foreground!=current && !WeChatRequest.TryStart(words,out _) && VoicePlan.Parse(words).NeedsWindow){
                if(WakeWaiting)CancelVoice("目标窗口变化，未执行。可继续说指令。");
                return;
            }
            await HearWake(text,VoiceTarget(current),pointer);
        }catch(Exception e){
            if(session!=listening || epoch!=wakeEpoch)return;
            StopWake();CancelVoice();ShowWakeState("识别异常");
            UpdateSpeech("唤醒已暂停",Friendly(e)+" 请重新开启唤醒。");
        }
    }
    void ArmWake(WakeStep step,WindowRef target){
        wakeStep=step;wakeTarget=target;
        ShowWakeState(step==WakeStep.Confirm?"等待确认":"会话中");
    }
    bool WakeExpired(){
        if(wakeStep!=WakeStep.Confirm || consentClock.Elapsed.TotalSeconds<ConfirmSeconds)return false;
        CancelVoice("本次确认已过期。会话仍在继续，请重新说指令。");
        return true;
    }
    bool EndOrCancel(string command){
        if(Regex.IsMatch(command,@"^\s*(?:结束|结束任务|结束会话|结束对话|结束语音(?:控制|操作)?|退出语音控制|结束吧|结束了)[\s。！.!]*$")){
            CancelVoice("会话已结束。说「你好栖模」可重新唤醒。",true);
            return true;
        }
        if(VoicePlan.Parse(command).Op!=VoiceOp.Stop)return false;
        CancelVoice("已取消当前操作。请继续说指令，或说「结束」。");return true;
    }
    async Task HearWake(string text,WindowRef target,MouseStart pointer=null){
        if(shuttingDown)return;
        bool prefixed=WakePhrase.Split(text,out string command);
        if(!prefixed && !WakeWaiting)return;
        if(EndOrCancel(command) || activeVoice || WakeExpired())return;
        external=true;
        if(!WakeWaiting)ArmWake(WakeStep.Command,null);
        if(prefixed && command.Length==0){
            CancelVoice("请继续说指令。");
            UpdateSpeech("我在听","可说「点击」「右击」「往上滑」「下滑」，也可以说「鼠标移到搜索」。");
            return;
        }
        if(messageTask!=null){await ContinueMessage(command);return;}
        if(wakeStep==WakeStep.Confirm){
            if(VoicePlan.Parse(command).Op==VoiceOp.Confirm){
                if(wakeTarget!=target){CancelVoice("目标窗口已变化，请重新发出指令。");return;}
                await ExecuteVoice();return;
            }
            if(!prefixed)return;
            CancelVoice();
        }
        command=Regex.Replace(command,@"^(?:然后|接着|接下来|再帮我|再)[，,、\s]*","");
        if(WeChatRequest.TryStart(command,out var request)){
            await StartMessage(request,target);
            return;
        }
        ResetWake();
        await PrepareVoice(null,target,command,pointer);
    }
}

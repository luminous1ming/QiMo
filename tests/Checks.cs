using System.Speech.Synthesis;
using System.Speech.AudioFormat;
using System.Windows.Media.Imaging;
namespace QiMo;
static partial class Tests {
    static int count;
    public static void Expect(bool value,string name){
        if(!value)throw new Exception("Failed: "+name);
        count++;
    }
    static readonly (string text,VoiceOp op)[] cases={
        ("打开记事本",VoiceOp.Notepad),("打开计算器",VoiceOp.Calculator),
        ("打开ChatGPT",VoiceOp.ChatGPT),("打开微信",VoiceOp.WeChat),
        ("打开画图",VoiceOp.Paint),("打开文件资源管理器",VoiceOp.Explorer),
        ("向下滚动",VoiceOp.ScrollDown),("向上滚动",VoiceOp.ScrollUp),("最大化窗口",VoiceOp.Maximize),
        ("打开记事本，输入明天下午三点开会",VoiceOp.Compose),("点击刷新",VoiceOp.Click),
        ("确认执行",VoiceOp.Confirm),("停止",VoiceOp.Stop),("不要打开计算器",VoiceOp.Refuse)
    };
    static void Core(){
        WakeRules();
        MouseChecks();
        VisionChecks();
        WeChatChecks();
        foreach(var s in new[]{"打开浏览器","打开 Word","打开 Excel","切换到微信","最大化窗口","向下滚动"})
            Expect(VoicePlan.Parse(s).Quick,"voice direct "+s);
        foreach(var s in new[]{"点击刷新","输入开会","打开记事本，输入信息","删除文件","不要打开微信"})
            Expect(!VoicePlan.Parse(s).Quick,"no automatic action "+s);
        foreach(var (text,op) in cases)Expect(VoicePlan.Parse(text).Op==op,text);
        foreach(var (text,summary) in new[]{
            ("打开chatGPT。","打开 ChatGPT"),("请帮我打开 Chat G P T！","打开 ChatGPT"),
            ("打开微信","打开微信"),("启动 WeChat。","打开微信"),("打开一下微信电脑版","打开微信")}){
            var plan=VoicePlan.Parse(text);
            Expect(plan.Executable && plan.Quick && !plan.NeedsWindow && !plan.Inferred && plan.Summary==summary,text);
        }
        Expect(VoicePlan.Parse("切换到微信").Op==VoiceOp.Focus,"switch is separate from launch");
        Expect(VoicePlan.Parse("打开微信",true) is { Op:VoiceOp.Type,Data:"打开微信" },"dictate WeChat");
        foreach(var s in new[]{"别打开微信","不要打开 ChatGPT。","打开微信，然后发送你好","打开微信.exe","打开ChatGPT和微信","打开微信支付","打开ChatGPT.com"})
            Expect(!VoicePlan.Parse(s).Executable,s);
        foreach(var s in new[]{"不要打开记事本","打开记事本++","删除文件","发给张三","运行 cmd.exe","打开记事本，关闭浏览器","我刚才说打开计算器","别打开计算器","点击付款","输入\n测试","打开记事本，然后打开计算器","点击确定","取消","确认执行",""})
            Expect(!VoicePlan.Parse(s).Executable,s);
        Expect(VoicePlan.Parse("打开计算器",true).Op==VoiceOp.Type,"dictation");
        Expect(VoicePlan.Parse("打开记事本，输入请不要删除文件").Data=="请不要删除文件","literal");
        Expect(VoicePlan.Parse("输入 hello world").Data=="hello world","spaces");
        Expect(!VoicePlan.Suggest("让我算一下","CALCULATOR\nPAINT").Executable,"single op");
        Expect(!VoicePlan.Suggest("不要打开画图","PAINT").Executable,"llm override");
        Expect(!VoicePlan.Suggest("算一下","CALCULATOR").Quick,"no quick llm");
        Expect(!VoicePlan.Parse("打开记事本，输入天气").Quick,"no quick type");
        string dir=Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N"));
        var db=new ChatBook(dir);
        var s1=new Session{ModelFile="test.gguf"};
        s1.Messages.Add(new("user","怎样离线使用栖模？"));
        s1.Messages.Add(new("assistant","本地模式可以离线使用。","测试助手"));
        db.Save(s1);db.Save(s1);
        string file=Directory.GetFiles(dir).Single();
        Expect(!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("怎样离线使用栖模"),"encrypted");
        var s2=new Session{ModelFile="test.gguf"};
        s2.Messages.AddRange(new LineItem[]{new("user","请给我一份简短的周末出行清单。"),new("assistant","**出发前**\n\n- 看天气预报，带一把折叠伞。\n- 带好证件和充电器。","示例模型"),new("user","如果去爬山呢？"),new("assistant","再带一双防滑鞋、水和简便的补给。","示例模型")});
        db.Save(s2);
        var reopened=new ChatBook(dir);reopened.Load();
        Expect(reopened.Items.Count==2,"restart");
        Expect(reopened.Items.Single(s=>s.Matches("怎样离线")).Id==s1.Id,"search");
        Expect(reopened.Items.Single(s=>s.Id==s2.Id).Context("继续").Count==5,"resume");
        s1.Messages.Add(new("user","中断"));s1.Messages.Add(new("assistant","未完成","A",true));
        Expect(s1.Context("继续").Count==3,"ignore partial pairs");
        _=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        new Desk(dir).CheckPages();
        reopened.Delete(s1);reopened.Load();Expect(reopened.Items.Count==1,"delete");
        File.WriteAllText(Path.Combine(dir,Guid.NewGuid().ToString("N")+".qchat"),"corrupt");
        reopened.Load();Expect(reopened.Items.Count==1 && reopened.Warning!="","isolate corrupt");
        Console.WriteLine("PASS core checks "+count);
    }
    static void Speech(){
        using var decoder=new VoiceDecoder();
        using var synth=new SpeechSynthesizer();
        synth.SelectVoiceByHints(VoiceGender.NotSet,VoiceAge.NotSet,0,new System.Globalization.CultureInfo("zh-CN"));
        Console.WriteLine(synth.Voice.Name);
        var directory=VoicePack.Folder(Settings.Read());
        int matched=0;
        foreach(var item in cases){
            using var stream=new MemoryStream();
            synth.SetOutputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            synth.Speak(item.text);synth.SetOutputToNull();
            var timer=Stopwatch.StartNew();
            var pcm=stream.ToArray();
            string text=decoder.Decode(pcm,directory,false,CancellationToken.None);
            var plan=VoicePlan.Parse(text);
            Console.WriteLine($"{item.text} -> {text} [{plan.Op}] {timer.ElapsedMilliseconds}ms");
            Expect(pcm.All(b=>b==0),"clear audio");
            if(plan.Op==item.op)matched++;
            if(item.op==VoiceOp.Refuse)Expect(!plan.Executable,"negative voice");
        }
        Console.WriteLine("Synthetic intent matches "+matched+"/"+cases.Length);
        Expect(matched==cases.Length,"ASR command accuracy");
        int pointerErrors=0;
        foreach(string phrase in new[]{"点击","右击","往上滑","下滑","鼠标向右移动五十个像素","双击","鼠标移到刷新","左击","右键","往下滑","上滑"}){
            string text=decoder.Decode(Packet(Utterance(phrase)),directory,false,CancellationToken.None);
            Console.WriteLine(phrase+" -> "+text+" ["+VoicePlan.Parse(text).Summary+"]");
            if(VoicePlan.Parse(phrase).Mouse==null || VoicePlan.Parse(text).Mouse!=VoicePlan.Parse(phrase).Mouse)pointerErrors++;
        }
        Expect(pointerErrors==0,"mouse ASR");
        foreach(string phrase in new[]{"确认发送","登录新微信"}){
            string text=decoder.Decode(Packet(Utterance(phrase)),directory,false,CancellationToken.None);
            Console.WriteLine(phrase+" -> "+text+" (识别测试，不执行)");
            Expect(phrase=="确认发送"?text.TrimEnd('。','！','!','.')==phrase:VoicePlan.Parse(text).Op==VoiceOp.NewWeChat,phrase);
        }
    }
    static async Task Inference(bool small,bool cpu){
        var cfg=Settings.Read();cfg.Mode=cpu?"CPU":"自动";cfg.Context=2048;
        var hw=new Machine();hw.Refresh(cfg);var model=cfg.Files().First(f=>Path.GetFileName(f).Contains(small?"Qwen3-0.6B":"Nanbeige"));
        using var eng=new Engine();using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(100));
        await eng.Start(model,cfg,hw,Console.WriteLine,ct.Token);
        Console.WriteLine(eng.Device+" / "+eng.Name);
        foreach(var text in new[]{"我想算一笔账，给我找个计算工具","我想写点东西，帮我开个空白笔记","我需要看电脑上的文件"}){
            var sw=Stopwatch.StartNew();var p=await eng.PlanVoice(text,ct.Token);
            Console.WriteLine($"{text} -> {p.Op} ({sw.ElapsedMilliseconds} ms)");
            Expect(!p.Quick,"confirm inferred");
        }
        var response=new StringBuilder();
        await eng.Chat(new(){new Turn("user","请只回复数字 42。")},token=>response.Append(token),ct.Token);
        Expect(response.Length>0,"chat");
        Console.WriteLine("Chat response length: "+response.Length);
    }
}
partial class Desk{
    public void CheckPages(){
        void Capture(string name,int w,int h){
            var area=new Size(w,h);
            shell.Background=B(Paper);
            shell.Measure(area);shell.Arrange(new Rect(area));shell.UpdateLayout();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(shell);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var fs=File.Create(Path.Combine(AppContext.BaseDirectory,name+".png"));png.Save(fs);
        }
        new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        Go(6);SuggestVoice("打开记事本，输入明天下午三点开会");
        Tests.Expect(pending?.Op==VoiceOp.Compose,"preview");
        SuggestVoice("打开微信");
        Tests.Expect(pending?.Op==VoiceOp.WeChat && lockedTarget==null && voiceRun.IsEnabled,"WeChat preview");
        SuggestVoice("打开chatGPT。");
        Tests.Expect(pending?.Op==VoiceOp.ChatGPT && lockedTarget==null && voiceRun.IsEnabled,"ChatGPT preview");
        Tests.Expect(!engine.Ready && voiceDetail=="打开 ChatGPT","no model needed");
        Capture("voice",1160,775);Capture("voice-small",884,505);
        voiceBox.Text="删除文件";Tests.Expect(pending==null,"editing cancels");
        CheckVoicePreview(Capture);
        Go(2);Capture("chats",1160,775);Capture("chats-small",884,505);
        Tests.Expect(book.Items.Count==2,"chat list");var session=current;
        SelectChat(new());Tests.Expect(current.Messages.Count==0 && book.Items.Count==2,"new keeps old");
        SelectChat(session);Tests.Expect(current.Id==session.Id,"select");
        Close();
    }
}

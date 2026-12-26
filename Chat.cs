namespace QiMo;
partial class Desk {
    TextBox input;
    ReplyView answer;
    StackPanel bubbles;
    Button send,clear,unload;
    TextBlock stats;
    string speed="";
    void Api(){
        var address=engine.BaseUrl+"/v1";
        if(Ask("接口地址    "+address+"\n模型标识    qimo\n\n仅限本机 OpenAI 兼容客户端。端口和密钥在下次启动时更换。\n确认后将当前会话密钥复制到剪贴板，请勿分享。","本地 API"))Clipboard.SetText(engine.ApiKey);
    }
    void Bubble(Turn m) {
        bool user=m.role=="user";
        ReplyView md=user?null:new(false);
        md?.Set(m.content);
        FrameworkElement shown=user?ReplyView.Plain(m.content):md;
        var copy=Btn("复制",()=>{var value=md?.Text??m.content;if(value.Length>0)Clipboard.SetText(value);},"flat","copy",12,7,3);
        var block=V(Row("* a",Txt(user?"你":engine.Name,13,user?Dim:Teal,true),H(md?.Switch,copy)),shown.Gap(0,8));
        bubbles.Children.Add(Box(block,user?"#E2F4EB":"White",13,18,12,user?null:Rule).Gap(user?64:0,0,user?0:45,14));
        if(!user)answer=md;
    }
    FrameworkElement ChatRoom(){
        if(!engine.Ready){
            var start=cfg.Files().FirstOrDefault();
            return Col("a *",TitleBlock(pages[2],"对话只保留在本次会话中。"),
                Box(V(Ico("chat",Teal,40).Place(HorizontalAlignment.Center),
                    Txt("选择一个模型开始",21,Ink,true).Place(HorizontalAlignment.Center).Gap(0,18),
                    Txt(start==null?"下载或导入 GGUF 后，就可以在这台电脑上聊天。":"已发现本地模型，可以直接启动。",14,Dim).Place(HorizontalAlignment.Center).Gap(0,10),
                    Btn(start==null?"浏览推荐":"选择本地模型",()=>Go(start==null?0:1),"main","play",14,20,10).Place(HorizontalAlignment.Center).Gap(0,22)).Place(HorizontalAlignment.Center),"White",13,20,20,Rule));
        }
        clear=Btn("新对话",()=>{if(history.Count==0||Ask("清空本次对话？此操作无法撤销。","新对话")){history.Clear();draft="";speed="";Render();}},"line","add");
        unload=Btn("停止模型",Stop,"warn","stop");
        var header=TitleBlock(engine.Name,"本地对话   ·   "+engine.Device+"   ·   内容不写入磁盘",
            Btn("本地 API",Api,"flat").Gap(0,0,7),clear.Gap(0,0,9),unload);
        input=new TextBox{Text=draft,BorderThickness=new Thickness(0),Background=Brushes.Transparent,MinHeight=52,MaxHeight=150,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Foreground=B(Ink),FontSize=15,Padding=new Thickness(2,5,9,4)};
        input.TextChanged+=(o,e)=>draft=input.Text;
        input.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(reply==null)_=Send();}};
        send=Btn("发送",()=>{if(reply!=null)reply.Cancel();else _=Send();},"main","send",14,18,10);
        send.VerticalAlignment=VerticalAlignment.Bottom;
        stats=Txt(speed,12,Teal);
        var bottom=V(Box(Row("* a",input,send),"White",14,15,13,"#BDD7CE").Gap(0,9),Row("* a",stats,Txt("Enter 发送    ·    Shift + Enter 换行",12,Dim)).Gap(3,9,4));
        bubbles=V();
        if(history.Count==0){
            var welcome=V(Logo().Place(HorizontalAlignment.Center),Txt("模型已就绪",23,Ink,true).Place(HorizontalAlignment.Center).Gap(0,15),Txt("从下面选一个问题，或直接输入消息。",13,Dim).Place(HorizontalAlignment.Center).Gap(0,8));
            foreach(var text in new[]{"用一句话介绍你自己。","写一首关于雨后山林的短诗。","用简单的例子解释什么是递归。"}){
                var b=Btn(text,()=>{input.Text=text;input.Focus();input.CaretIndex=input.Text.Length;},"line",null,14,20,12);
                b.MinWidth=330;welcome.Children.Add(b.Place(HorizontalAlignment.Center).Gap(0,10));
            }
            bubbles.Children.Add(welcome.Gap(0,45,0,25));
        } else foreach(var t in history)Bubble(t);
        conversation=Scroll(bubbles.Gap(0,0,9));conversation.ScrollToEnd();
        return Col("a * a",header,conversation,bottom);
    }
    async Task Send(){
        string question=input.Text.Trim();
        if(question=="" || reply!=null)return;
        if(activeVoice || pending!=null){Warn("请先完成或取消当前语音操作。");return;}
        var c=reply=new();
        if(history.Count==0)bubbles.Children.Clear();
        input.Clear();send.Content=Txt("停止",14,"White",true);
        clear.IsEnabled=unload.IsEnabled=false;
        var turn=new Turn("user",question);
        Bubble(turn);Bubble(new("assistant","正在生成…"));conversation.ScrollToEnd();
        var contents=new StringBuilder();stats.Text="正在本机生成…";
        speed="";
        try{
            var messages=history.TakeLast(12).ToList();messages.Add(turn);
            var clock=Stopwatch.StartNew();
            speed=await engine.Chat(messages,token=>{
                contents.Append(token);
                if(clock.ElapsedMilliseconds>(contents.Length>5000?300:120) || contents.Length==token.Length) {
                    answer.Set(contents.ToString());conversation.ScrollToEnd();clock.Restart();
                }
            },c.Token);
            if(string.IsNullOrWhiteSpace(contents.ToString()))throw new IOException("本次没有生成可显示的文字，请简化问题或尝试其他模型。");
        }catch(Exception e){speed=c.IsCancellationRequested?"已停止生成":"生成失败";if(!c.IsCancellationRequested)Warn(Friendly(e));}
        finally{
            if(contents.Length>0){history.Add(turn);history.Add(new("assistant",contents.ToString()));}
            else{input.Text=question;}
            answer.Set(contents.Length>0?contents.ToString():speed);
            stats.Text=speed;conversation.ScrollToEnd();clear.IsEnabled=unload.IsEnabled=true;
            send.Content=H(Ico("send","White",17).Gap(0,0,8),Txt("发送",14,"White",true));
            reply=null;c.Dispose();input.Focus();
        }
    }
}
class Program{
    [STAThread]public static void Main(){
        try{
            using var mutex=new Mutex(true,@"Local\QiMo.Window",out var first);
            if(!first){MessageBox.Show("栖模已经打开，请在任务栏切换到栖模。","栖模");return;}
            var app=new Application();
            app.DispatcherUnhandledException+=(o,e)=>{MessageBox.Show(e.Exception.Message,"栖模");e.Handled=true;};
            app.Run(new Desk());
        }catch(Exception e){MessageBox.Show(e.Message,"栖模 · 启动失败");}
    }
}

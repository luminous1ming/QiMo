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
    void Bubble(LineItem m) {
        bool user=m.Role=="user";
        ReplyView md=user?null:new(false);
        md?.Set(m.Body);
        FrameworkElement shown=user?ReplyView.Plain(m.Body):md;
        var copy=Btn("复制",()=>{var value=md?.Text??m.Body;if(value.Length>0)Clipboard.SetText(value);},"flat","copy",12,7,3);
        var block=V(Row("* a",Txt(user?"你":m.Model+(m.Interrupted?" · 未完成":""),13,user?Dim:Teal,true),H(md?.Switch,copy)),shown.Gap(0,8));
        bubbles.Children.Add(Box(block,user?"#E2F4EB":"White",13,18,12,user?null:Rule).Gap(user?64:0,0,user?0:45,14));
        if(!user)answer=md;
    }

    readonly ChatBook book;
    Session current=new();
    bool loadedChats, showChats=true;
    string search="",saveError="";
    readonly Dictionary<Guid,string> drafts=new();
    StringBuilder streaming;
    string replyModel;
    StackPanel chatList;
    void SelectChat(Session next){
        if(reply!=null)return;
        if(draft.Length!=0)drafts[current.Id]=draft;else drafts.Remove(current.Id);
        current=next;draft=drafts.GetValueOrDefault(next.Id,"");speed="";
        Render();
    }
    void SaveChat(){
        try{book.Save(current);saveError="";}
        catch(Exception e){saveError="未能保存到磁盘，本次记录仅在内存中。"+e.Message;}
    }
    void PersistInterrupted(){
        if(reply==null)return;
        if(streaming?.Length>0)current.Messages.Add(new("assistant",streaming.ToString(),replyModel,true));
        SaveChat();
    }
    void DeleteChat(){
        if(reply!=null || current.Messages.Count==0 || !Ask("确定从本机永久删除这段对话？\n\n"+current.Title(),"删除对话"))return;
        try{
            book.Delete(current);drafts.Remove(current.Id);draft="";saveError="";
            SelectChat(book.Items.FirstOrDefault()??new());
        }catch(Exception e){Warn("删除失败。"+e.Message);}
    }
    void FillChats(){
        if(chatList==null)return;
        chatList.Children.Clear();
        foreach(var s in book.Items.Where(x=>x.Matches(search.Trim()))){
            bool here=s.Id==current.Id;
            var b=Btn("",()=>SelectChat(s),here?"soft":"flat",null,13,10,10);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var preview=s.Messages.LastOrDefault()?.Body.ReplaceLineEndings(" ")??"";
            b.Content=V(Txt(s.Title(),13,here?Teal:Ink,true),
                Txt(preview,12,Dim).Gap(0,5),
                Txt(s.Updated.ToLocalTime().ToString("MM-dd HH:mm")+"    ·    "+s.Messages.Count+" 条",11,Muted).Gap(0,6));
            b.Help(s.Title());chatList.Children.Add(b.Gap(0,0,0,5));
        }
        if(chatList.Children.Count==0)chatList.Children.Add(Txt(search==""?"发送消息后自动保存":"没有匹配的记录",12,Dim).Gap(6,12));
    }
    FrameworkElement HistoryPane(){
        chatList=V();FillChats();
        var find=new TextBox{Text=search,FontSize=13,Padding=M(6,6),BorderBrush=B(Rule),Foreground=B(Ink),
            ToolTip="搜索标题、对话内容或模型"};
        var placeholder=Txt("搜索对话内容",12,Muted).Gap(8);
        placeholder.IsHitTestVisible=false;
        placeholder.Visibility=find.Text==""?Visibility.Visible:Visibility.Collapsed;
        find.TextChanged+=(o,e)=>{search=find.Text;placeholder.Visibility=search==""?Visibility.Visible:Visibility.Collapsed;FillChats();};
        var field=new Grid();field.Children.Add(find);field.Children.Add(placeholder);
        return Box(Col("a a * a",Row("* a",Txt("对话历史",15,Ink,true),Txt(book.Items.Count+" 段",12,Dim)),
            Row("a *",Ico("search",Muted,16).Gap(0,0,6),field).Gap(0,12,0,9),Scroll(chatList),
            V(Line(),Txt("仅保存在此 Windows 账户",11,Dim,false,true).Gap(0,9),
              Btn("打开记录目录",()=>OpenFolder(Path.Combine(Settings.Home,"chats")),"flat","folder",12,5,5).Gap(0,4))),"White",13,12,14,Rule);
    }
    FrameworkElement ChatRoom(){
        if(!loadedChats){
            loadedChats=true;book.Load();current=book.Items.FirstOrDefault()??new();
        }
        clear=Btn("新对话",()=>{search="";SelectChat(new());},"main","add",13,12,8);
        unload=Btn("停止模型",Stop,"warn",null,13,10,8);
        var header=Row("* a",V(Txt("本地对话",24,Ink,true),
            Txt(engine.Ready?engine.Name+"  ·  "+engine.Device:"未启动模型  ·  可浏览历史记录",12,Dim).Gap(0,5)).Gap(0,0,6),
            H(Btn(showChats?"收起历史":"历史记录",()=>{if(reply==null){showChats=!showChats;Render();}},"line","history",13,9,8),
            engine.Ready?Btn("本地 API",Api,"flat",null,12,8,8).Gap(4):null,engine.Ready?unload:null,clear.Gap(8))).Gap(0,0,0,16);
        bubbles=V();answer=null;
        if(current.Messages.Count==0){
            var welcome=V(Logo().Place(HorizontalAlignment.Center),
                Txt(engine.Ready?"模型已就绪":"开始一段新对话",21,Ink,true).Place(HorizontalAlignment.Center).Gap(0,12),
                Txt(engine.Ready?"发送后自动加密保存在本机。":"请先启动模型。之前的对话可在历史记录中查看。",13,Dim,false,true)
                    .Place(HorizontalAlignment.Center).Gap(0,9));
            if(engine.Ready)foreach(var text in new[]{"用一句话介绍你自己。","写一首关于雨后山林的短诗。","用简单的例子解释什么是递归。"}){
                var b=Btn(text,()=>{input.Text=text;input.Focus();input.CaretIndex=input.Text.Length;},"line",null,13,14,10);
                welcome.Children.Add(b.Place(HorizontalAlignment.Center).Gap(0,10));
            }
            bubbles.Children.Add(welcome.Gap(0,32,0,18));
        }else foreach(var m in current.Messages)Bubble(m);
        conversation=Scroll(bubbles.Gap(0,0,5));conversation.ScrollToEnd();
        var caption=Row("* a",Txt(current.Title(),14,Ink,true),current.Messages.Count==0?null:
            Btn("删除对话",DeleteChat,"flat",null,12,6,4)).Gap(1,1,0,10);
        var alert=saveError!=""?saveError:book.Warning;
        FrameworkElement bottom;
        if(!engine.Ready){
            var local=cfg.Files().FirstOrDefault(f=>Path.GetFileName(f).Equals(current.ModelFile,StringComparison.OrdinalIgnoreCase));
            bottom=Box(Row("* a",Txt(local==null?"启动本地模型即可继续对话。":"继续使用 "+current.Messages.LastOrDefault(m=>m.Role=="assistant")?.Model,13,Dim,false,true),
                Btn(local==null?"选择模型":"启动并续聊",()=>{if(local!=null)_=Launch(local);else Go(1);},"main","play",13,10,8)),
                "White",13,14,12,Rule);
        }else{
            input=new TextBox{Text=draft,BorderThickness=new Thickness(0),Background=Brushes.Transparent,MinHeight=48,MaxHeight=120,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Foreground=B(Ink),FontSize=15,Padding=new Thickness(2,5,9,4)};
            input.TextChanged+=(o,e)=>draft=input.Text;
            input.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(reply==null)_=Send();}};
            send=Btn("发送",()=>{if(reply!=null)reply.Cancel();else _=Send();},"main","send",14,14,10);
            send.VerticalAlignment=VerticalAlignment.Bottom;
            stats=Txt(speed==""?"自动保存到本机":speed,12,Teal);
            bottom=V(Box(Row("* a",input,send),"White",14,15,12,"#BDD7CE").Gap(0,9),
                Row("* a",stats,Txt("Enter 发送   ·   Shift + Enter 换行",11,Dim)).Gap(3,9,4));
        }
        var room=Col("a a * a",caption,alert==""?null:Txt(alert,12,Red,false,true).Gap(0,0,0,8),conversation,bottom);
        return Col("a *",header,showChats?Row("196 *",HistoryPane().Gap(0,0,14),room):room);
    }

    async Task Send(){
        string question=input.Text.Trim();
        if(question=="" || reply!=null || !engine.Ready)return;
        if(activeVoice || pending!=null){Warn("请先完成或取消当前语音操作。");return;}
        var messages=current.Context(question);
        var c=reply=new();
        if(current.Messages.Count==0)bubbles.Children.Clear();
        input.Clear();send.Content=Txt("停止",14,"White",true);
        clear.IsEnabled=unload.IsEnabled=false;
        if(chatList!=null)chatList.IsEnabled=false;
        replyModel=engine.Name;
        var turn=new LineItem("user",question);
        current.ModelFile=Path.GetFileName(engine.FileName);
        current.Messages.Add(turn);SaveChat();FillChats();
        Bubble(turn);Bubble(new("assistant","正在生成…",replyModel));conversation.ScrollToEnd();
        var contents=streaming=new StringBuilder();stats.Text="正在本机生成…";
        speed="";bool complete=false;
        try{
            var clock=Stopwatch.StartNew();
            speed=await engine.Chat(messages,token=>{
                contents.Append(token);
                if(clock.ElapsedMilliseconds>(contents.Length>5000?300:120) || contents.Length==token.Length){
                    answer.Set(contents.ToString());conversation.ScrollToEnd();clock.Restart();
                }
            },c.Token);
            if(string.IsNullOrWhiteSpace(contents.ToString()))throw new IOException("本次没有生成可显示的文字，请简化问题或尝试其他模型。");
            complete=true;
        }catch(Exception e){
            speed=c.IsCancellationRequested?"已停止生成":"生成失败";
            if(!c.IsCancellationRequested&&!shuttingDown)Warn(Friendly(e));
        }finally{
            if(!shuttingDown){
                if(contents.Length>0)current.Messages.Add(new("assistant",contents.ToString(),replyModel,!complete));
                else if(draft.Length==0)draft=question;
                SaveChat();
            }
            reply=null;streaming=null;c.Dispose();
            if(!shuttingDown){Render();if(engine.Ready)input.Focus();}
        }
    }
}
class Program{
    [STAThread]public static void Main(){
        try{
            using var mutex=new Mutex(true,@"Local\QiMo.Window.1.3",out var first);
            if(!first){MessageBox.Show("栖模已经打开，请在任务栏切换到栖模。","栖模");return;}
            var app=new Application();
            app.DispatcherUnhandledException+=(o,e)=>{MessageBox.Show(e.Exception.Message,"栖模");e.Handled=true;};
            app.Run(new Desk());
        }catch(Exception e){MessageBox.Show(e.Message,"栖模 · 启动失败");}
    }
}

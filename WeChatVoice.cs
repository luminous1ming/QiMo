using System.Text.RegularExpressions;
namespace QiMo;

record WeChatRequest(string Name,string Body){
    public static string Contact(string text){
        var name=Regex.Replace(text.Trim(),@"^(?:发给|给|联系人是|收件人是)","").Trim('，',',','。','.',' ','！','!');
        if(name is "谁" or "某人" or "联系人" or "所有人" or "大家" or "他" or "她" or "他们" or "你" or "我" or "确认发送" or "取消" or "结束" or "确认执行")return "";
        return Regex.IsMatch(name,@"\A[\p{L}\d_-]{1,28}\z")?name:"";
    }
    public static string Content(string value)=>Regex.Replace(value.Trim(),@"^[，,：:\s]*(?:(?:消息)?内容(?:是|为)|就说|说[，,：:]|告诉他|告诉她)?[，,：:\s]*","").Trim();
    public static bool TryStart(string phrase,out WeChatRequest request){
        request=null;
        var text=Regex.Replace(phrase.Trim(),@"^(?:然后|再|接着)?[，,\s]*(?:请帮我|麻烦你|帮我|请|我想|我要)?(?:打开微信[，,。 ]*(?:然后|再|并)?[，, ]*)?(?:用微信|在微信上?|微信)?","");
        if(text.Length>250 || text.Any(char.IsControl))return false;
        var match=Regex.Match(text,@"\A(?:给|向)(?<name>[\p{L}\d_\- ]{1,28}?)[，, ]*发(?:送)?(?:一条|个|条)?(?:微信消息|消息|信息|微信)(?<body>.*)\z");
        if(!match.Success)match=Regex.Match(text,@"\A发(?:送)?(?:一条|个|条)?(?:微信消息|消息|信息|微信)(?:给(?<name>[\p{L}\d_\- ]{1,28}?))?(?:[，,：: ](?<body>.*)|[。.!！]?)\z");
        if(!match.Success || Regex.IsMatch(match.Groups["name"].Value,@"不要|取消|别|禁止|再给|以及|同时"))return false;
        string body=Content(match.Groups["body"].Value);
        if(body is "。" or "." or "！" or "!")body="";
        request=new(Contact(match.Groups["name"].Value),body);
        return true;
    }
}

partial class Desk {
    WeChatRequest messageTask;
    WindowRef wechatAccount;
    uint messageStamp;
    bool openingWeChat;
    string queuedMessage;

    async Task StartMessage(WeChatRequest request,WindowRef target){
        ResetWake();
        messageTask=request;
        if(target?.App is "weixin" or "wechat")wechatAccount=DesktopActions.CurrentWeChat();
        await PreviewMessage();
    }
    async Task ContinueMessage(string command){
        var task=messageTask;
        string control=command.Trim().TrimEnd('。','！','!','.');
        if(control=="确认发送"){
            if(wakeStep!=WakeStep.Confirm || wechatAccount==null || task.Body=="" || task.Name=="")return;
            messageTask=null;ResetWake();
            await RunWeChatStep(task,true);
            return;
        }
        if(control is "确认执行" or "发送" or "确定发送")return;
        if(control is "重说" or "重新输入" or "修改内容")messageTask=task with{Body=""};
        else if(control is "换人" or "更换联系人")messageTask=task with{Name=""};
        else if(control.StartsWith("改成") || control.StartsWith("改为"))messageTask=task with{Body=WeChatRequest.Content(command[2..])};
        else if(WeChatRequest.TryStart(command,out var next))messageTask=next;
        else if(task.Name=="")messageTask=task with{Name=WeChatRequest.Contact(command)};
        else if(task.Body=="")messageTask=task with{Body=command.Trim()};
        else return;
        ResetWake();
        await PreviewMessage();
    }
    async Task PreviewMessage(){
        var task=messageTask;
        if(task.Name==""){UpdateSpeech("微信 · 发给谁？","请说完整联系人备注名，或说「取消」。");return;}
        if(task.Body==""){UpdateSpeech("微信 · 发给「"+task.Name+"」","请说消息内容，或说「更换联系人」。");return;}
        if(task.Body.Length>160 || task.Body.Any(char.IsControl)){
            messageTask=task with{Body=""};
            UpdateSpeech("请重说正文","支持 1 到 160 字的单行消息。");return;
        }
        await RunWeChatStep(task,false);
    }
    async Task RunWeChatStep(WeChatRequest task,bool send){
        using var job=voiceJob=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        UpdateSpeech(send?"正在核对并发送":"正在核对微信联系人",task.Name);
        try{
            if(send){
                string result=await DesktopActions.SendWeChat(wechatAccount,messageStamp,task,job.Token);
                if(voiceJob!=job)return;
                voiceJob=null;UpdateSpeech("微信消息",result);
                return;
            }
            var contact=await DesktopActions.SelectWeChat(wechatAccount,task.Name,job.Token);
            if(voiceJob!=job)return;
            wechatAccount=contact;
            messageStamp=DesktopActions.InputStamp();
            voiceJob=null;
            ArmWake(WakeStep.Confirm,contact);consentClock.Restart();
            UpdateSpeech("发给「"+task.Name+"」 · "+ConfirmSeconds+" 秒内有效","「"+task.Body+"」\n请核对微信联系人，明确说「确认发送」。也可说「修改内容」或「取消」。");
        }catch(Exception ex){
            if(voiceJob!=job)return;
            voiceJob=null;messageTask=null;ResetWake();
            UpdateSpeech("微信操作已停止",(job.IsCancellationRequested?"操作超时，请核对微信。":Friendly(ex))+(send?" 请核对结果，不会自动重发。":""));
        }
    }
}

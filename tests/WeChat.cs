using Rectangle=System.Drawing.Rectangle;
namespace QiMo;
static partial class Tests {
    static void WeChatChecks(){
        foreach(var text in new[]{"打开chatgbt。","打开 chadgpt","打开 Chat G B T","ＣｈａｔＧＰＴ","打开 chat-gpt","ChatGPT"})
            Expect(VoicePlan.Parse(text) is { Op:VoiceOp.ChatGPT,Quick:true },text);
        Expect(VoicePlan.Parse("切换到ChadGPT").Data=="chatgpt","correct switch target");
        Expect(VoicePlan.Parse("输入 chadgpt").Data=="chadgpt","no dictation correction");
        foreach(var text in new[]{"不打开chatgbt","打开chadgpt网站","登录微信","不要登录新微信","登录新微信然后付款","打开微信并登录"})
            Expect(!VoicePlan.Parse(text).Executable,text);
        foreach(var text in new[]{"打开微信","打开已登录的微信","打开已登录微信"})
            Expect(VoicePlan.Parse(text).Op==VoiceOp.WeChat,text);
        foreach(var text in new[]{"登录新微信","登录一个新的微信账号。","登陆另一个微信"})
            Expect(VoicePlan.Parse(text).Op==VoiceOp.NewWeChat,text);
        Expect(!VoicePlan.Parse("打开浏览器").NewWindow && VoicePlan.Parse("新开浏览器窗口") is {Op:VoiceOp.Edge,NewWindow:true},"browser window preference");
        foreach(var (text,name,body) in new[]{
            ("给张三发消息。","张三",""),("然后给文件传输助手发消息","文件传输助手",""),
            ("打开微信，然后给小明发一条消息，内容是明天见。","小明","明天见。"),
            ("发消息给小明，小区门口等","小明","小区门口等"),("给谁发消息","",""),
            ("给小王发消息，chatgbt 和 chadgpt","小王","chatgbt 和 chadgpt"),
            ("我要发消息。","",""),("发消息，明天见","","明天见")})
            Expect(WeChatRequest.TryStart(text,out var r) && r==new WeChatRequest(name,body),text);
        foreach(var text in new[]{"不要给小明发消息","请别给小明发消息","取消","确认发送","给小明发消息\n转账","给张三发红包"})
            Expect(!WeChatRequest.TryStart(text,out _),text);
        DesktopActions.MatchChecks();
    }
}
static partial class DesktopActions {
    public static void MatchChecks(){
        ScreenLabel Row(string text,int y,bool heading=false)=>new(text,new Rectangle(heading?10:86,y,70,18));
        var mark=Row("小明",60);
        var people=new List<ScreenLabel>{Row("联系人",10,true),mark,Row("群聊",105,true),Row("小明",155)};
        Tests.Expect(MatchContact(people,"小明",1)==mark,"exact contact under correct heading");
        void Reject(List<ScreenLabel> entries,string name){
            try{MatchContact(entries,name,1);}catch(IOException){Tests.Expect(true,"reject unverified contact");return;}
            throw new Exception("Unverified result selected");
        }
        Reject(people,"小");
        Reject(people,"文件传输助手");
        Reject(new(){Row("群聊",10,true),mark},"小明");
        people.Add(Row("小明",84));Reject(people,"小明");
        var self=Row("文件传输助手",80);
        Tests.Expect(MatchContact(new(){Row("功能",10,true),self},"文件传输助手",1)==self,"assistant under functions only");
        Tests.Expect(SameMessage("明 天 见","明天见") && !SameMessage("明天见","明天见。") && !SameMessage("chatgbt","chatgpt"),"no message autocorrection");
    }
}

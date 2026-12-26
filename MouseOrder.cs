using System.Text.RegularExpressions;
namespace QiMo;

enum MouseVerb { Left, Right, Double, Wheel, Move, Center, Locate }
record MouseOrder(MouseVerb Verb,string Name="",int X=0,int Y=0,bool Visual=false) {
    public string Summary {
        get {
            var where=Name==""?"当前位置":"「"+Name+"」";
            if(Visual)return "本机看图定位"+where+"，只移动鼠标";
            return Verb switch {
                MouseVerb.Left=>"左键点击"+where,MouseVerb.Right=>"右击"+where,MouseVerb.Double=>"双击"+where,
                MouseVerb.Locate=>"鼠标移到"+where,MouseVerb.Center=>"鼠标移到窗口中央",
                MouseVerb.Wheel=>(Y>0?"向上":"向下")+"滚动 "+Math.Abs(Y)+" 格",
                _=>"鼠标向"+(X<0?"左":X>0?"右":Y<0?"上":"下")+"移动 "+Math.Abs(X+Y)+" 像素"
            };
        }
    }
    // Screen text is a lookup key only. It never becomes an instruction.
    public static string Key(string text)=>Regex.Replace((text??"").Normalize(NormalizationForm.FormKC),@"\s+","").ToLowerInvariant();
    public static bool Protected(string label)=>Regex.IsMatch(Key(label),
        @"发送|發送|发出|删除|移除|清空|清除|卸载|安装|购买|支付|付款|转账|下单|交易|红包|提交|发布|同意|接受|允许|确认|确定|授权|密码|登录|登陆|关机|重启|退出|关闭|保存|执行|运行|(?:^|[^a-z])(?:send|delete|remove|pay|buy|submit|post|publish|allow|accept|confirm|ok|install|run|save|close|log.?in|sign.?in)(?:$|[^a-z])");
    static int Number(string digits,int fallback){
        if(digits=="")return fallback;
        if(int.TryParse(digits,out int value))return value;
        int Digit(char c)=>"零一二三四五六七八九".IndexOf(c=='两'?'二':c);
        int n=0,part=0,last=1000;
        foreach(char c in digits){
            int unit=c=='百'?100:c=='十'?10:0;
            if(unit==0){
                if(part!=0 || Digit(c)<0)return -1;
                part=Digit(c);
            }else{
                if(unit>=last)return -1;
                n+=(part==0?1:part)*unit;part=0;last=unit;
            }
        }
        return n+part;
    }
    static VoicePlan Action(MouseVerb verb,string name="",int x=0,int y=0)=>new(VoiceOp.Mouse,Mouse:new(verb,name,x,y));
    public static VoicePlan Parse(string text){
        if(text.StartsWith("按一下鼠标"))text=text[3..];
        var screen=Regex.Match(text,@"\A(?:看一下屏幕|看屏幕|看图|视觉定位|帮我找一下|帮我找|找一下|找到)[，,、。]*");
        if(screen.Success)text=Regex.Replace(text[screen.Length..],@"^(?:帮我|请|给我)","");
        text=text switch {
            "夏滑" or "夏划"=>"下滑","上华"=>"上滑","左机"=>"左击",_=>text
        };
        const string count=@"(?<count>[0-9零一二两三四五六七八九十百]{1,6})?";
        var wheel=Regex.Match(text,@"\A(?:鼠标)?(?:(?:滚轮)(?:向|往)?(?<dir>上|下)(?:滑动?|划动?|滚动?)?|(?:向|往)?(?<dir>上|下)(?:滑动?|划动?|滚动?|滚轮))"+count+@"(?:下|次|格)?\z");
        if(wheel.Success && (text.Contains('滑') || text.Contains('划') || text.Contains("滚轮") || text.StartsWith("鼠标") || wheel.Groups["count"].Success)){
            int steps=Number(wheel.Groups["count"].Value,3);
            if(steps is <1 or >10)return new(VoiceOp.Refuse);
            return Action(MouseVerb.Wheel,y:wheel.Groups["dir"].Value=="上"?steps:-steps);
        }
        var move=Regex.Match(text,@"\A(?:把)?(?:鼠标|光标|指针)?(?:向|往)?(?<dir>左|右|上|下)(?:移|移动)(?:鼠标|光标|指针)?"+count+@"(?:个?像素|点|一点|一点点|一小步)?\z");
        if(move.Success){
            int step=text.EndsWith("一点") || text.EndsWith("一点点")?16:Number(move.Groups["count"].Value,80);
            if(step is <1 or >1600)return new(VoiceOp.Refuse);
            return move.Groups["dir"].Value switch {
                "左"=>Action(MouseVerb.Move,x:-step),"右"=>Action(MouseVerb.Move,x:step),
                "上"=>Action(MouseVerb.Move,y:-step),_=>Action(MouseVerb.Move,y:step)
            };
        }
        var match=Regex.Match(text,@"\A(?:把)?(?:鼠标|光标|指针)?(?:按一下|按)?(?<op>移动到|移到|移至|定位到|右键点击|右键单击|右键|右击|单击右键|点击右键|双击|左键点击|左键单击|左键|左击|点击左键|单击左键|点击|单击|点一下|点)(?:一下)?(?:屏幕上(?:的)?)?(?<label>.*)\z");
        if(!match.Success && screen.Success && text!="")match=Regex.Match(text,@"\A(?<label>.+)\z");
        if(!match.Success)return null;
        var op=match.Groups["op"].Value;
        var verb=op.Contains('右')?MouseVerb.Right:op=="双击"?MouseVerb.Double:op.Contains('移')||op=="定位到"?MouseVerb.Locate:MouseVerb.Left;
        string label=match.Groups["label"].Value;
        if(screen.Success && label=="" || label is "那个" or "这个" or "那一个" or "这一个")return new(VoiceOp.Refuse);
        if(!screen.Success && verb==MouseVerb.Locate && Regex.IsMatch(label,@"^(?:窗口|屏幕)?(?:中心|中央|中间)$"))return Action(MouseVerb.Center);
        if(Regex.IsMatch(label,@"^(?:[那这](?:一?块儿?|里|儿)|我指的地方)$")){
            if(verb==MouseVerb.Locate || screen.Success)return new(VoiceOp.Refuse);
            return Action(verb);
        }
        bool visual=screen.Success || Regex.IsMatch(label,@"[左右上下](?:上角?|下角?|方|边|侧|面|角|端|部|排)|中间|最[左右上下]|第[一二三四五六七八九十\d]+[个行列排]|[那这][个块颗只张枚条]|[红橙黄绿青蓝紫黑白灰粉棕]色|圆形|圆圈|方块|长方形|三角形|齿轮|放大镜|图标|图案|头像|小箭头");
        if(visual){
            if(!Regex.IsMatch(label,@"\A[\p{L}\d_.+-]{2,48}\z") || Protected(label) ||
               Regex.IsMatch(label,@"点击|双击|右击|左击|再点|再按|多次|连续|任意|全部|所有|两次|两下|并打开"))return new(VoiceOp.Refuse);
            return new(VoiceOp.Mouse,Mouse:new(MouseVerb.Locate,label,Visual:true));
        }
        if(op=="点" && !VoicePlan.ButtonAllowed(label))return null;
        if(label=="按钮")return new(VoiceOp.Refuse);
        string name=Regex.Replace(label,@"^鼠标(?=[左右]键$)|按钮$","");
        if(name is "此处" or "这里" or "当前位置" or "鼠标当前位置")name="";
        if(name is "右键" or "左键" && verb==MouseVerb.Left){verb=name=="右键"?MouseVerb.Right:MouseVerb.Left;name="";}
        if(name=="" && verb==MouseVerb.Locate)return new(VoiceOp.Refuse);
        if(name!="" && (!Regex.IsMatch(name,@"\A[\p{L}\d_.+-]{1,36}\z") || Protected(name) ||
            Regex.IsMatch(name,@"点击|右击|左击|双击|鼠标|再点|再按|多次|连续|两下|两次|这里|任意|全部")))return new(VoiceOp.Refuse);
        if(verb==MouseVerb.Left && VoicePlan.ButtonAllowed(name))return new(VoiceOp.Click,name);
        return Action(verb,name);
    }
}

using System.Runtime.InteropServices;
using Bitmap=System.Drawing.Bitmap;
using Graphics=System.Drawing.Graphics;
using Rectangle=System.Drawing.Rectangle;
using PixelFormat=System.Drawing.Imaging.PixelFormat;
using ImageLockMode=System.Drawing.Imaging.ImageLockMode;
namespace QiMo;

record ScreenLabel(string Text,Rectangle Area){
    public int X=>Area.Left+Area.Width/2;
    public int Y=>Area.Top+Area.Height/2;
}

static partial class DesktopActions {
    public static uint InputStamp()=>LastEvent();
    public static WindowRef CurrentWeChat(){
        var h=GetForegroundWindow();
        return WeChatWindows().FirstOrDefault(x=>x.Main && x.Window.Handle==h)?.Window;
    }
    public static async Task<WindowRef> SelectWeChat(WindowRef account,string name,CancellationToken ct){
        if(name=="" || WeChatRequest.Contact(name)!=name)throw new IOException("请使用完整的微信备注名。");
        if(account==null){
            if(WeChatWindows().Count(x=>x.Main)>1)throw new IOException("有多个微信账号，请先将需要的微信切到前台。");
            account=await OpenWeChat(false,ct);
        }else if(CurrentWeChat()!=account)await Reuse(account,ct);
        var view=new WeChatTask(account,ct);
        await view.Search(name);
        await view.SelectContact(name);
        await view.CheckBlank(name);
        return account;
    }
    public static async Task<string> SendWeChat(WindowRef account,uint stamp,WeChatRequest request,CancellationToken ct){
        if(account==null || account!=CurrentWeChat() || stamp!=LastEvent())throw new IOException("窗口或键鼠状态已变化，发送确认已失效。");
        return await new WeChatTask(account,ct).Deliver(request.Name,request.Body);
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]struct KeyInput{
        [FieldOffset(0)]public uint Kind;
        [FieldOffset(8)]public ushort Key;
        [FieldOffset(10)]public ushort Scan;
        [FieldOffset(12)]public uint Flags;
    }
    [DllImport("user32.dll")]static extern uint SendInput(uint count,KeyInput[] input,int size);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]static extern IntPtr LocalMouse(IntPtr hwnd,uint msg,IntPtr flags,IntPtr point,uint options,uint wait,out IntPtr result);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref System.Drawing.Point pt);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Bounds bounds);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
    sealed class WeChatTask {
        public readonly WindowRef Window;
        public readonly int W,H;
        public readonly double Scale;
        readonly CancellationToken token;
        uint last;
        public WeChatTask(WindowRef w,CancellationToken ct){
            Window=w;token=ct;last=LastEvent();
            if(!WeChatWindows().Any(x=>x.Main && x.Window==w) || !GetClientRect(w.Handle,out var size))
                throw new IOException("需要已登录的微信主窗口。");
            W=size.Right;H=size.Bottom;Scale=Math.Max(1,GetDpiForWindow(w.Handle)/96.0);
            Check();
        }
        public int Px(double value)=>(int)Math.Round(value*Scale);
        public void Check(){
            Verify(Window,token);
            if(LastEvent()!=last || !GetClientRect(Window.Handle,out var r) || r.Right!=W || r.Bottom!=H ||
               new[]{1,2,16,17,18,91,92}.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0))
                throw new IOException("检测到键鼠操作或窗口变化，微信操作已停止。");
        }
        public Bitmap Capture(){Check();return CaptureWeChat(Window,token);}
        public async Task<List<ScreenLabel>> Labels(Bitmap image,Rectangle area){
            var labels=await ReadLabels(image,area,token);
            Check();return labels;
        }
        public WindowRef Results(){
            WindowRef found=null;
            EnumWindows((h,l)=>{
                GetWindowThreadProcessId(h,out int pid);
                if(pid!=Window.Pid || !IsWindowVisible(h) || h==Window.Handle)return true;
                var cls=new StringBuilder(96);GetClassName(h,cls,96);
                if(!cls.ToString().EndsWith("QWindowToolSaveBits",StringComparison.Ordinal) ||
                    !GetClientRect(h,out var box) || box.Right<Px(200) || box.Bottom<Px(70))return true;
                var item=Inspect(h);
                if(item==null || item.Title is not ("微信" or "Weixin" or "WeChat"))return true;
                if(found!=null){found=null;return false;}
                found=item;
                return true;
            },IntPtr.Zero);
            return found;
        }
        public void Click(int x,int y,WindowRef panel=null){
            Check();
            var point=new System.Drawing.Point(x,y);
            var h=(panel??Window).Handle;
            if(panel!=null && Results()!=panel)throw new IOException("搜索结果已变化。");
            if(!GetClientRect(h,out var box) || x<=0 || y<=0 || x>=box.Right || y>=box.Bottom || !ClientToScreen(h,ref point) || GetAncestor(WindowFromPoint(point),2)!=h)
                throw new IOException("微信目标被遮挡，已停止。");
            var at=new IntPtr((y<<16)|x);
            if(LocalMouse(h,0x201,new IntPtr(1),at,2,600,out _)==IntPtr.Zero ||
               LocalMouse(h,0x202,IntPtr.Zero,at,2,600,out _)==IntPtr.Zero)
                throw new IOException("微信未响应，请手动核对，未重试。");
        }
        public void Type(string value){
            if(string.IsNullOrWhiteSpace(value) || value.Length>160 || value.Any(char.IsControl))throw new IOException("需要一行简短文字。");
            var keys=value.SelectMany(c=>new[]{new KeyInput{Kind=1,Scan=c,Flags=4},new KeyInput{Kind=1,Scan=c,Flags=6}}).ToArray();
            Check();
            if(SendInput((uint)keys.Length,keys,Marshal.SizeOf<KeyInput>())!=keys.Length)throw new IOException("微信未接受文字，请核对，未重试。");
            last=LastEvent();
        }
        public async Task Search(string name){
            using var current=Capture();
            var top=await Labels(current,new Rectangle(Px(65),Px(32),Px(186),Px(55)));
            var search=top.SingleOrDefault(l=>l.Text.Contains("搜索") && l.Text.Length<=5);
            if(search==null)throw new IOException("微信搜索框非空或不可见。请清空搜索框并回到聊天页。");
            Click(search.X,search.Y);
            await Task.Delay(180,token);
            Type(name);
            await Task.Delay(700,token);
        }
        public async Task SelectContact(string name){
            var panel=Results()??throw new IOException("微信没有显示搜索列表，请清空搜索框后重试。");
            using var image=CaptureWeChat(panel,token,true);
            var labels=await Labels(image,new Rectangle(0,0,image.Width,image.Height));
            var match=MatchContact(labels,name,Scale);
            using var latest=CaptureWeChat(panel,token,true);
            if(!SamePixels(image,latest,match.Area))throw new IOException("微信搜索结果变化，未选择。");
            Click(match.X,match.Y,panel);
            await Task.Delay(400,token);
            using var chat=Capture();
            await Header(chat,name);
        }
        async Task<Rectangle> Header(Bitmap image,string name){
            if(Results()!=null)throw new IOException("请先关闭微信搜索结果。");
            var top=await Labels(image,new Rectangle(0,Px(32),W,Px(56)));
            var titles=top.Where(l=>l.Area.Left>=Px(240) && l.Text==name && l.Y>=Px(43) && l.Y<=Px(78)).ToList();
            if(titles.Count!=1)throw new IOException("无法核对微信聊天标题「"+name+"」，未发送。");
            var title=titles[0];
            if(top.Any(l=>l!=title && l.Area.Left>title.Area.Right && l.Area.Left<title.Area.Right+Px(60) && Math.Abs(l.Y-title.Y)<Px(10)))
                throw new IOException("标题可能还包含群人数或其他文字，未发送。");
            return title.Area;
        }
        Rectangle Editor(Bitmap image,Rectangle title){
            int left=title.Left-Px(12);
            int separator=0;
            for(int y=H-Px(78);y>H/2;y--){
                var c=image.GetPixel(W-Px(46),y).R;
                int hits=0;
                for(int x=left+Px(16);x<W-Px(55);x+=Px(17)){
                    int here=image.GetPixel(x,y).R;
                    if(Math.Abs(here-c)<5 && Math.Abs(here-image.GetPixel(x,y+Px(3)).R)>6)hits++;
                }
                if(hits>=(W-left)/Px(26)){separator=y;break;}
            }
            if(separator==0 || separator>=H-Px(86))throw new IOException("没找到微信输入区，请将聊天输入区拉高后重试。");
            return Rectangle.FromLTRB(left+Px(4),separator+Px(3),W-Px(12),H-Px(58));
        }
        bool SendEnabled(Bitmap image){
            int count=0;
            for(int y=H-Px(44);y<H-Px(26);y+=2)
                for(int x=W-Px(67);x<W-Px(32);x+=2){
                    var color=image.GetPixel(x,y);
                    if(color.G>108 && color.G>color.R+45 && color.G>color.B+18)count++;
                }
            return count>Px(17)*Px(9)/2;
        }
        bool Empty(Bitmap image,Rectangle box){
            int background=image.GetPixel(box.Right-Px(8),box.Bottom-Px(3)).R;
            int inkColumns=0;
            for(int x=box.Left;x<box.Right;x+=2){
                for(int y=box.Top;y<box.Bottom;y+=2){
                    var c=image.GetPixel(x,y);
                    if(Math.Abs(c.R-background)<36 && Math.Abs(c.G-background)<36 && Math.Abs(c.B-background)<36)continue;
                    inkColumns++;break;
                }
                if(inkColumns>Px(2))return false;
            }
            return !SendEnabled(image);
        }
        public async Task<Rectangle> CheckBlank(string name){
            using var image=Capture();
            var title=await Header(image,name);
            var box=Editor(image,title);
            if(!Empty(image,box))throw new IOException("微信输入框已有草稿或布局不匹配，未覆盖。");
            return box;
        }
        public async Task<string> Deliver(string name,string message){
            var box=await CheckBlank(name);
            Click(box.Left+Px(32),box.Top+Px(19));
            await Task.Delay(160,token);
            using(var focused=Capture()){
                var title=await Header(focused,name);
                if(Editor(focused,title)!=box || !Empty(focused,box))throw new IOException("编辑区已变化，未输入。");
            }
            Type(message);
            await Task.Delay(300,token);
            using var filled=Capture();
            var heading=await Header(filled,name);
            var written=await Labels(filled,box);
            string content=string.Concat(written.OrderBy(l=>l.Area.Top).ThenBy(l=>l.X).Select(l=>l.Text));
            if(!SameMessage(content,message) || !SendEnabled(filled))
                throw new IOException("未能核对输入的完整正文或发送按钮。文字可能留在草稿中，未点发送。");
            using(var lastView=Capture()){
                if(!SamePixels(filled,lastView,heading) || !SendEnabled(lastView) || Results()!=null)
                    throw new IOException("微信界面已变化，请检查草稿。");
            }
            Click(W-Px(50),H-Px(35));
            await Task.Delay(520,token);
            using var after=Capture();
            if(!Empty(after,box))return "已点击一次发送，结果未核实。请查看微信，栖模不会重发。";
            return "已向「"+name+"」提交消息，微信输入框已清空。";
        }
    }
    static bool SamePixels(Bitmap a,Bitmap b,Rectangle area){
        if(a.Size!=b.Size)return false;
        for(int y=area.Top;y<area.Bottom;y+=2)for(int x=area.Left;x<area.Right;x+=2)
            if(a.GetPixel(x,y)!=b.GetPixel(x,y))return false;
        return true;
    }
    static bool SameMessage(string actual,string wanted){
        string Normalize(string s)=>s.Normalize(NormalizationForm.FormKC).Replace(" ","");
        return actual!="" && Normalize(actual)==Normalize(wanted);
    }
    static ScreenLabel MatchContact(List<ScreenLabel> labels,string name,double scale){
        string category=name=="文件传输助手"?"功能":"联系人";
        var section=labels.Where(l=>l.Area.Left<65*scale && l.Text==category).ToArray();
        if(section.Length!=1)throw new IOException("未找到微信「"+category+"」分组，请使用完整备注名。");
        int start=section[0].Area.Bottom;
        int end=labels.Where(l=>l.Area.Top>start && l.Area.Left<65*scale && l.Text is
            "群聊" or "公众号" or "聊天记录" or "功能" or "小程序" or "服务号" or "订阅号" or "最近使用" or "文件" or "网络查找")
            .Select(l=>l.Area.Top).DefaultIfEmpty(int.MaxValue).Min();
        var matches=labels.Where(l=>l.Area.Top>=start && l.Area.Bottom<end && l.Area.Left>=70*scale && l.Text==name).ToArray();
        if(matches.Length!=1)throw new IOException("联系人没有唯一匹配，请说出微信里完整、唯一的备注名。");
        return matches[0];
    }
    static Bitmap CaptureWeChat(WindowRef window,CancellationToken ct,bool panel=false){
        Verify(window,ct,!panel);
        if(!WeChatProcesses.Contains(window.App) || !GetClientRect(window.Handle,out var size)
            || size.Right<200 || size.Bottom<70 || size.Right>8192 || size.Bottom>8192)
            throw new IOException("未能核对微信窗口。");
        var image=new Bitmap(size.Right,size.Bottom,PixelFormat.Format32bppRgb);
        try{
            using var g=Graphics.FromImage(image);
            var dc=g.GetHdc();
            try{if(!PrintWindow(window.Handle,dc,3))throw new IOException("无法读取微信界面。");}
            finally{g.ReleaseHdc(dc);}
            Verify(window,ct,!panel);
            return image;
        }catch{image.Dispose();throw;}
    }
    static async Task<List<ScreenLabel>> ReadLabels(Bitmap image,Rectangle region,CancellationToken ct,int? zoom=null){
        string exe=Environment.GetEnvironmentVariable("QIMO_LAUNCHER");
        if(!File.Exists(exe))throw new IOException("屏幕文字识别需要使用栖模单文件启动器。");
        region.Intersect(new Rectangle(0,0,image.Width,image.Height));
        if(region.Width<=0 || region.Height<=0)throw new IOException("窗口布局无法核对。");
        int scale=zoom??(region.Width<=1700 && region.Height<=1300?2:1);
        int w=region.Width*scale,h=region.Height*scale;
        using var part=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(part))g.DrawImage(image,new Rectangle(0,0,w,h),region,System.Drawing.GraphicsUnit.Pixel);
        var data=new byte[w*h*4+8];
        BitConverter.GetBytes(w).CopyTo(data,0);BitConverter.GetBytes(h).CopyTo(data,4);
        var locked=part.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,part.PixelFormat);
        try{Marshal.Copy(locked.Scan0,data,8,data.Length-8);}finally{part.UnlockBits(locked);}
        using var process=Process.Start(new ProcessStartInfo(exe,"--screen-ocr"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true});
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        using var reg=timeout.Token.Register(()=>{try{process.Kill();}catch{}});
        try{
            using(var input=process.StandardInput.BaseStream){
                await input.WriteAsync(data,timeout.Token);
            }
            using var output=new MemoryStream();
            await process.StandardOutput.BaseStream.CopyToAsync(output,timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            if(process.ExitCode!=0)throw new IOException("无法使用 Windows 中文文字识别，请确认已安装中文 OCR。");
            output.Position=0;
            using var reader=new BinaryReader(output);
            var result=new List<ScreenLabel>();
            double angle=reader.ReadDouble();
            int lines=reader.ReadInt32();
            for(int i=0;i<lines;i++){
                int words=reader.ReadInt32();
                ScreenLabel label=null;
                for(int j=0;j<words;j++){
                    string text=reader.ReadString();
                    var area=new Rectangle(region.X+reader.ReadInt32()/scale,region.Y+reader.ReadInt32()/scale,
                        reader.ReadInt32()/scale,reader.ReadInt32()/scale);
                    if(label!=null && area.Left-label.Area.Right>Math.Max(12,label.Area.Height)){
                        result.Add(label);label=null;
                    }
                    label=label==null?new(text,area):new(label.Text+text,Rectangle.Union(label.Area,area));
                }
                if(label!=null)result.Add(label);
            }
            // OCR deskews the image before reporting word bounds. Restore the capture
            // coordinates for mouse targets without changing WeChat's existing crop checks.
            if(zoom.HasValue && Math.Abs(angle)>0.01){
                double cos=Math.Cos(angle*Math.PI/180),sin=Math.Sin(angle*Math.PI/180);
                double ox=region.X+region.Width/2.0,oy=region.Y+region.Height/2.0;
                for(int i=0;i<result.Count;i++){
                    var label=result[i];
                    double x=label.X-ox,y=label.Y-oy;
                    var area=label.Area;
                    area.Offset((int)Math.Round(cos*x-sin*y-x),(int)Math.Round(sin*x+cos*y-y));
                    result[i]=label with{Area=area};
                }
            }
            return result;
        }finally{Array.Clear(data);}
    }
}

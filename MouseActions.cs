using System.Runtime.InteropServices;
using System.Windows.Automation;
using Bitmap=System.Drawing.Bitmap;
using Graphics=System.Drawing.Graphics;
using Pixel=System.Drawing.Point;
using Rectangle=System.Drawing.Rectangle;
namespace QiMo;

record MouseStart(IntPtr Foreground,Pixel Cursor,VisualTarget Pin=null);

static partial class DesktopActions {
    [DllImport("user32.dll")]static extern bool GetPhysicalCursorPos(out Pixel point);
    [DllImport("user32.dll")]static extern bool SetPhysicalCursorPos(int x,int y);
    [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll",EntryPoint="SendInput")]static extern uint SendMouse(uint count,MouseInput[] input,int size);
    [StructLayout(LayoutKind.Explicit,Size=40)]struct MouseInput {
        [FieldOffset(16)]public int Data;
        [FieldOffset(20)]public uint Flags;
    }
    public static MouseStart MouseOrigin(IntPtr foreground)=>new(foreground,
        GetPhysicalCursorPos(out var p)?p:new Pixel(int.MinValue,int.MinValue));

    static async Task<string> RunMouse(MouseOrder order,WindowRef window,MouseStart start,CancellationToken ct){
        if(order==null || window==null || start==null || start.Foreground!=window.Handle)
            throw new IOException("没有可核对的前台窗口。");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(11));
        var token=timeout.Token;
        try{
            return await Task.Run(()=>{
                // UI Automation returns physical pixels. All Win32 geometry must use the same space.
                var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
                if(previous==IntPtr.Zero)throw new IOException("系统不支持多屏坐标核对。");
                try{return new MouseTask(order,window,start,token).Perform();}
                finally{SetThreadDpiAwarenessContext(previous);}
            },token).WaitAsync(token);
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){
            throw new IOException("窗口没有及时响应，请核对屏幕。未自动重试。");
        }catch(ElementNotAvailableException){throw new IOException("屏幕目标已变化，请重新说指令。");}
    }
    sealed partial class MouseTask {
        readonly MouseOrder order;
        readonly WindowRef window;
        readonly CancellationToken token;
        readonly Rectangle client;
        Pixel cursor;
        uint stamp;
        public MouseTask(MouseOrder order,WindowRef window,MouseStart start,CancellationToken ct){
            this.order=order;this.window=window;token=ct;cursor=start.Cursor;
            pin=start.Pin;
            stamp=LastEvent();client=ClientArea();
        }
        Rectangle ClientArea(){
            var corner=new Pixel();
            if(!ClientToScreen(window.Handle,ref corner) || !GetClientRect(window.Handle,out var size) || size.Right<1 || size.Bottom<1)
                throw new IOException("无法定位当前窗口。");
            return new(corner.X,corner.Y,size.Right,size.Bottom);
        }
        void Check(){
            token.ThrowIfCancellationRequested();
            if(GetForegroundWindow()!=window.Handle || Inspect(window.Handle,allowSelf:window.Handle)!=window ||
                IsIconic(window.Handle) || ClientArea()!=client)throw new IOException("窗口已切换或移动，已停止鼠标操作。");
            if(!GetPhysicalCursorPos(out var p) || p!=cursor || stamp!=LastEvent() ||
                new[]{1,2,4,5,6,16,17,18,91,92}.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0))
                throw new IOException("鼠标已移动或有按键按下，请松开按键并保持鼠标不动。");
        }
        bool Visible(Pixel p)=>client.Contains(p) && GetAncestor(WindowFromPoint(p),2)==window.Handle;
        void CheckPoint(Pixel p){
            Check();
            if(!Visible(p))throw new IOException("鼠标目标不在当前窗口内或被遮挡。可先说「鼠标移到窗口中间」。");
        }
        static Pixel Mid(Rectangle r)=>new(r.Left+r.Width/2,r.Top+r.Height/2);
        static Pixel Mid(Rect r)=>new((int)(r.Left+r.Width/2),(int)(r.Top+r.Height/2));
        static IOException Ambiguous()=>new("屏幕上有多个同名目标。请把鼠标移到需要的位置，再说「点击」。");
        AutomationElement FindControl(){
            var root=AutomationElement.FromHandle(window.Handle);
            var matches=root.FindAll(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.IsOffscreenProperty,false),
                new PropertyCondition(AutomationElement.NameProperty,order.Name,PropertyConditionFlags.IgnoreCase)));
            AutomationElement match=null;
            foreach(AutomationElement item in matches){
                token.ThrowIfCancellationRequested();
                var r=item.Current.BoundingRectangle;
                if(r.IsEmpty || r.Width<2 || r.Height<2 || !Visible(Mid(r)))continue;
                if(match!=null){
                    if(Inside(item,match))continue;
                    if(!Inside(match,item))throw Ambiguous();
                }
                if(!item.Current.IsEnabled || item.Current.IsPassword)throw new IOException("目标未启用或属于密码输入框。");
                match=item;
            }
            return match;
        }
        static Bitmap Capture(Rectangle box){
            var image=new Bitmap(box.Width,box.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try{
                using var graphics=Graphics.FromImage(image);
                graphics.CopyFromScreen(box.Location,Pixel.Empty,box.Size);
                return image;
            }catch{image.Dispose();throw;}
        }
        Rectangle LocateText(){
            var region=Rectangle.Intersect(client,System.Windows.Forms.SystemInformation.VirtualScreen);
            if(region.IsEmpty || region.Width>4096 || region.Height>4096 || (long)region.Width*region.Height>10000000)
                throw new IOException("当前窗口超出文字识别范围，请缩小窗口后再试。");
            Check();
            using var image=Capture(region);
            var labels=ReadLabels(image,new Rectangle(Pixel.Empty,region.Size),token,1).GetAwaiter().GetResult();
            Check();
            var found=new List<Rectangle>();
            foreach(var item in labels.Where(l=>MouseOrder.Key(l.Text)==order.Name)){
                var box=item.Area;
                if(box.Width<2 || box.Height<2 || !new Rectangle(Pixel.Empty,region.Size).Contains(box))continue;
                box.Offset(region.Location);
                if(Visible(Mid(box)))found.Add(box);
            }
            if(found.Count>1)throw Ambiguous();
            if(found.Count==0)throw new IOException("当前窗口找不到「"+order.Name+"」。请说出完整的可见文字。");
            var area=found[0];
            using var now=Capture(area);
            using var before=image.Clone(new Rectangle(area.Left-region.Left,area.Top-region.Top,area.Width,area.Height),image.PixelFormat);
            if(!SamePixels(before,now,new Rectangle(Pixel.Empty,area.Size)))throw new IOException("文字位置已变化，未点击。");
            return area;
        }
        void CheckHit(AutomationElement named){
            var hit=AutomationElement.FromPoint(new Point(cursor.X,cursor.Y));
            if(hit==null || (named!=null && (!Inside(hit,named) || !named.Current.IsEnabled ||
                MouseOrder.Key(named.Current.Name)!=order.Name || !named.Current.BoundingRectangle.Contains(cursor.X,cursor.Y))))
                throw new IOException("目标已变化或被遮挡，未点击。");
            var root=AutomationElement.FromHandle(window.Handle);
            for(int i=0;i<12 && hit!=null && !Automation.Compare(hit,root);i++){
                var type=hit.Current.ControlType;
                if(hit.Current.IsPassword || !hit.Current.IsEnabled)
                    throw new IOException("目标未启用或属于密码输入框。");
                if(type!=ControlType.Pane && type!=ControlType.Document && type!=ControlType.Group &&
                    MouseOrder.Protected(hit.Current.Name))throw new IOException("此处涉及敏感操作，请手动核对。");
                hit=TreeWalker.RawViewWalker.GetParent(hit);
            }
            // The WeChat send button may not have an accessible name.
            if(WeChatProcesses.Contains(window.App)){
                var dpi=Math.Max(1,GetDpiForWindow(window.Handle)/96.0);
                if(cursor.X>client.Right-150*dpi && cursor.Y>client.Bottom-75*dpi)
                    throw new IOException("微信发送区域请使用「给某人发消息」并核对后说「确认发送」。");
            }
        }
        public string Perform(){
            if(order.Visual)throw new IOException("视觉定位只能移动指针。");
            Check();
            AutomationElement control=null;
            Rectangle textBox=Rectangle.Empty;
            Pixel point=cursor;
            if(order.Name!=""){
                if(MouseOrder.Protected(order.Name))throw new IOException("该操作需要手动核对。");
                control=FindControl();
                if(control==null){textBox=LocateText();point=Mid(textBox);}
                else point=Mid(control.Current.BoundingRectangle);
            }else if(order.Verb==MouseVerb.Center)point=Mid(client);
            else if(order.Verb==MouseVerb.Move)point.Offset(order.X,order.Y);
            CheckPoint(point);
            bool moveOnly=order.Verb is MouseVerb.Move or MouseVerb.Center or MouseVerb.Locate;
            using var label=!textBox.IsEmpty && !moveOnly?Capture(textBox):null;
            if(cursor!=point){
                CheckPoint(point);
                if(!SetPhysicalCursorPos(point.X,point.Y))throw new IOException("未能移动鼠标。");
                cursor=point;stamp=LastEvent();
                token.WaitHandle.WaitOne(100);
                CheckPoint(point);
            }
            if(moveOnly)return order.Summary.Replace("鼠标","鼠标已");
            if(order.Verb!=MouseVerb.Wheel){
                CheckHit(control);
                if(label!=null){
                    using var now=Capture(textBox);
                    if(!SamePixels(label,now,new Rectangle(Pixel.Empty,textBox.Size)))
                        throw new IOException("移入后文字发生变化，已移到目标，未点击。请核对后说「点击」。");
                }
            }
            var events=order.Verb switch {
                MouseVerb.Left=>new MouseInput[]{new(){Flags=2},new(){Flags=4}},
                MouseVerb.Right=>new MouseInput[]{new(){Flags=8},new(){Flags=16}},
                MouseVerb.Double=>new MouseInput[]{new(){Flags=2},new(){Flags=4},new(){Flags=2},new(){Flags=4}},
                MouseVerb.Wheel when Math.Abs(order.Y) is >=1 and <=10=>new MouseInput[]{new(){Flags=0x800,Data=120*order.Y}},
                _=>throw new IOException("未知鼠标操作。")
            };
            CheckPoint(point);
            if(pin!=null)CheckPin();
            token.ThrowIfCancellationRequested();
            if(SendMouse((uint)events.Length,events,Marshal.SizeOf<MouseInput>())!=events.Length)
                throw new IOException("系统没有接受完整鼠标操作，未自动重试。");
            return "已"+order.Summary;
        }
    }
}

using System.Runtime.InteropServices;
using Bitmap=System.Drawing.Bitmap;
using Graphics=System.Drawing.Graphics;
using Pixel=System.Drawing.Point;
using Rectangle=System.Drawing.Rectangle;
namespace QiMo;

// Keep a digest of the small target patch, never the screen image, between commands.
record VisualTarget(WindowRef Window,Rectangle Client,Pixel Point,uint Stamp,long Created,byte[] Digest){
    public bool Expired=>Environment.TickCount64-Created>=45000;
}

static partial class DesktopActions {
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowStyle(IntPtr hwnd,int index);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    public static Task<VisualTarget> PointVisually(MouseOrder order,WindowRef window,MouseStart start,Engine model,CancellationToken ct){
        if(order is not {Visual:true,Verb:MouseVerb.Locate} || window==null || start?.Foreground!=window.Handle)
            throw new IOException("无法核对需要定位的前台窗口。");
        return Task.Run(()=>{
            var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
            if(previous==IntPtr.Zero)throw new IOException("无法核对屏幕坐标。");
            try{return new MouseTask(order,window,start,ct).Point(model);}
            finally{SetThreadDpiAwarenessContext(previous);}
        },ct).WaitAsync(ct);
    }
    sealed partial class MouseTask {
        readonly VisualTarget pin;
        static Rectangle Patch(Pixel p,Rectangle client)=>Rectangle.Intersect(client,new Rectangle(p.X-32,p.Y-32,64,64));
        byte[] Digest(){
            var box=Patch(cursor,client);
            using var image=Capture(box);
            var pixels=new byte[box.Width*box.Height*4];
            try{
                for(int y=0;y<box.Height;y++)for(int x=0;x<box.Width;x++)
                    BitConverter.TryWriteBytes(pixels.AsSpan(4*(y*box.Width+x)),image.GetPixel(x,y).ToArgb());
                return SHA256.HashData(pixels);
            }finally{Array.Clear(pixels);}
        }
        void CheckPin(){
            if(pin.Window!=window || pin.Client!=client || pin.Point!=cursor || pin.Stamp!=stamp ||
                pin.Expired || !pin.Digest.SequenceEqual(Digest()))
                throw new IOException("视觉位置已过期，或画面、指针已变。未点击，请重新定位。");
            CheckPoint(cursor);
        }
        void MaskOtherWindows(Bitmap frame,Rectangle region){
            // EnumWindows follows z-order. Cover any other windows above the target before inference.
            using var g=Graphics.FromImage(frame);
            bool reached=false;
            EnumWindows((h,l)=>{
                if(h==window.Handle){reached=true;return false;}
                if(!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h,out var r))return true;
                var box=Rectangle.Intersect(region,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
                if(box.Width<=0 || box.Height<=0 || (DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked!=0))return true;
                // A click-through cursor or highlight layer can span an entire monitor.
                // Ignore it only if the foreground client is still the hit target.
                const int exStyle=-20, transparent=0x20;
                if((GetWindowStyle(h,exStyle)&transparent)!=0 && Visible(Mid(box)))return true;
                box.Offset(-region.Left,-region.Top);
                g.FillRectangle(System.Drawing.Brushes.Gray,box);
                return true;
            },IntPtr.Zero);
            if(!reached)throw new IOException("无法确认窗口层级，请将目标置于前台。");
        }
        public VisualTarget Point(Engine model){
            Check();
            var area=Rectangle.Intersect(client,System.Windows.Forms.SystemInformation.VirtualScreen);
            if(area.Width<96 || area.Height<64 || (long)area.Width*area.Height>24000000)
                throw new IOException("请将目标窗口调整到屏幕内。");
            using var frame=Capture(area);
            MaskOtherWindows(frame,area);
            Check();
            var detected=model.Locate(frame,order.Name,token).GetAwaiter().GetResult();
            var point=detected.Project(area);
            CheckPoint(point);
            var patch=Patch(point,area);
            using(var now=Capture(patch))
            using(var before=frame.Clone(new Rectangle(patch.X-area.X,patch.Y-area.Y,patch.Width,patch.Height),frame.PixelFormat)){
                if(!SamePixels(before,now,new Rectangle(Pixel.Empty,patch.Size)))
                    throw new IOException("识别时画面发生变化或目标被遮挡，未移动鼠标。");
            }
            CheckPoint(point);
            token.ThrowIfCancellationRequested();
            if(!SetPhysicalCursorPos(point.X,point.Y))throw new IOException("未能移动鼠标。");
            cursor=point;stamp=LastEvent();
            token.WaitHandle.WaitOne(260);
            CheckPoint(cursor);
            CheckHit(null);
            var digest=Digest();
            CheckPoint(cursor);
            return new(window,client,cursor,stamp,Environment.TickCount64,digest);
        }
    }
}

using System.Windows.Automation;
using System.Runtime.InteropServices;
namespace QiMo;

record WindowRef(IntPtr Handle,int Pid,long Started,string App,string Title){
    public string Label=>Title==""?App:Title+"  ·  "+App;
    public override string ToString()=>Label;
}
static partial class DesktopActions {
    static partial void PermitTestWindow(WindowRef t,ref bool isTest);
    [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr hwnd,int mode);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int limit);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder text,int limit);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint kind);
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput li);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,uint message,IntPtr w,string value,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")]static extern bool EnumWindows(Enumerator f,IntPtr l);
    delegate bool Enumerator(IntPtr h,IntPtr l);
    [StructLayout(LayoutKind.Sequential)]struct GuiInfo{
        public int Size,Flags;public IntPtr Active,Focus,Capture,Menu,Move,Caret;public int L,T,R,B;
    }
    [StructLayout(LayoutKind.Sequential)]struct LastInput{public int Size;public uint Tick;}
    static uint LastEvent(){var info=new LastInput{Size=Marshal.SizeOf<LastInput>()};return GetLastInputInfo(ref info)?info.Tick:0;}
    internal static WindowRef Inspect(IntPtr h,bool hidden=false,IntPtr allowSelf=default){
        if(h==IntPtr.Zero || (!hidden && !IsWindowVisible(h)) || !IsWindowEnabled(h))return null;
        GetWindowThreadProcessId(h,out int pid);
        if(pid==0 || (pid==Environment.ProcessId && h!=allowSelf))return null;
        try{
            using var p=Process.GetProcessById(pid);
            string app=p.ProcessName.ToLowerInvariant();
            if(app is "cmd" or "windowsterminal" or "pwsh" or "powershell" or "conhost" or "consent" or "credentialuibroker"
                or "lockapp" or "logonui" or "shellexperiencehost" or "searchhost" or "keepass" or "1password" or "bitwarden")return null;
            var title=new StringBuilder(200);if(GetWindowText(h,title,title.Capacity)==0)return null;
            var cls=new StringBuilder(128);GetClassName(h,cls,128);
            if(cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "#32770")return null;
            return new(h,pid,p.StartTime.ToFileTimeUtc(),app,title.ToString());
        }catch{return null;}
    }
    public static List<WindowRef> Windows(){
        var result=new List<WindowRef>();
        EnumWindows((h,l)=>{var w=Inspect(h);if(w!=null)result.Add(w);return result.Count<100;},IntPtr.Zero);
        return result;
    }
    public static WindowRef Resolve(string name){
        if(name is "微信" or "wechat" or "weixin")
            return WeChatWindows().FirstOrDefault(w=>w.Main && IsWindowVisible(w.Window.Handle))?.Window
                ?? throw new IOException("没找到已显示的微信主窗口，可说「打开微信」找回托盘窗口。");
        string[] apps=name switch{
            "浏览器"=>new[]{"chrome","msedge","firefox"},"谷歌浏览器"=>new[]{"chrome"},
            "edge" or "微软浏览器"=>new[]{"msedge"},"记事本"=>new[]{"notepad"},
            "计算器"=>new[]{"calculator","calculatorapp","calc"},
            "chatgpt" or "gpt"=>ChatGPTProcesses,
            "文件资源管理器" or "资源管理器"=>new[]{"explorer"},"画图"=>new[]{"mspaint"},
            "word"=>new[]{"winword"},_=>new[]{name}
        };
        var matches=Windows().Where(w=>apps.Contains(w.App)||w.Title.Equals(name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(matches.Count!=1)throw new IOException(matches.Count>1?"多个窗口匹配，请手动选择目标后说「切换窗口」。":"没有找到匹配的已打开窗口。");
        return matches[0];
    }
    static void Verify(WindowRef target,CancellationToken ct,bool foreground=true){
        ct.ThrowIfCancellationRequested();
        if(target==null || Inspect(target.Handle)!=target || (foreground && GetForegroundWindow()!=target.Handle))
            throw new IOException("目标窗口或标题已变化，已停止。请重新选择目标。");
    }
    static async Task<bool> TryActivate(WindowRef t,CancellationToken ct,IntPtr? origin){
        Verify(t,ct,false);
        var fg=GetForegroundWindow();GetWindowThreadProcessId(fg,out var pid);
        if(origin.HasValue && fg!=t.Handle && pid!=Environment.ProcessId && fg!=origin)throw new IOException("你已切换到其他窗口，任务已停止。");
        if(IsIconic(t.Handle)){ShowWindowAsync(t.Handle,9);await Task.Delay(160,ct);}
        Verify(t,ct,false);
        if(GetForegroundWindow()!=t.Handle)SetForegroundWindow(t.Handle);
        await Task.Delay(145,ct);
        Verify(t,ct,false);
        var current=GetForegroundWindow();
        if(current==t.Handle)return true;
        if(current!=fg)throw new IOException("你已切换到其他窗口，任务已停止。");
        return false;
    }
    static readonly string[] WeChatProcesses={"weixin","wechat"}, ChatGPTProcesses={"chatgpt"};
    [StructLayout(LayoutKind.Sequential)]struct Placement{
        public int Size,Flags,Show,MinX,MinY,MaxX,MaxY;
        public Bounds Normal;
    }
    [DllImport("user32.dll")]static extern bool GetWindowPlacement(IntPtr hwnd,ref Placement placement);
    internal record WeChatWindow(WindowRef Window,bool Main);
    static List<WeChatWindow> WeChatWindows(){
        var found=new List<WeChatWindow>();
        EnumWindows((h,_)=>{
            var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
            string kind=cls.ToString();
            if(!kind.EndsWith("QWindowIcon",StringComparison.Ordinal) && kind is not ("WeChatMainWndForPC" or "WeChatLoginWndForPC"))return true;
            var w=Inspect(h,true);
            if(w==null || !WeChatProcesses.Contains(w.App) || w.Title is not ("微信" or "WeChat" or "Weixin" or "微信登录" or "登录微信"))return true;
            var pos=new Placement{Size=Marshal.SizeOf<Placement>()};
            if(!GetWindowPlacement(h,ref pos) || !GetClientRect(h,out var rect))return true;
            double scale=Math.Max(1,GetDpiForWindow(h)/96.0);
            double width=(IsIconic(h)?pos.Normal.Right-pos.Normal.Left:rect.Right)/scale;
            double height=(IsIconic(h)?pos.Normal.Bottom-pos.Normal.Top:rect.Bottom)/scale;
            bool main=kind=="WeChatMainWndForPC" || (width>=520 && height>=360);
            bool login=kind=="WeChatLoginWndForPC" || (width>=240 && width<510 && height>=290);
            if(main || login)found.Add(new(w,main));
            return true;
        },IntPtr.Zero);
        return found.OrderByDescending(w=>w.Main).ThenByDescending(w=>IsWindowVisible(w.Window.Handle)).ToList();
    }
    static async Task<WindowRef> Reuse(WindowRef w,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var origin=GetForegroundWindow();
        var stamp=LastEvent();
        if(!IsWindowVisible(w.Handle)){
            if(Inspect(w.Handle,true)!=w)throw new IOException("应用窗口发生变化，请重试。");
            ShowWindowAsync(w.Handle,9);
            for(int i=0;i<12 && !IsWindowVisible(w.Handle);i++)await Task.Delay(60,ct);
        }
        if(GetForegroundWindow()==w.Handle){Verify(w,ct);return w;}
        if(await TryActivate(w,ct,origin))return w;
        if(GetForegroundWindow()==origin && LastEvent()==stamp){
            Verify(w,ct,false);
            // An explicit voice switch has no physical Alt-Tab gesture. Only use a single
            // paired Alt tap on an unchanged desktop with no keys or mouse buttons down.
            if(Inspect(origin)!=null && Enumerable.Range(1,254).All(k=>(GetAsyncKeyState(k)&0x8000)==0)
                && GetForegroundWindow()==origin && LastEvent()==stamp){
                var alt=new[]{new KeyInput{Kind=1,Key=0x12},new KeyInput{Kind=1,Key=0x12,Flags=2}};
                if(SendInput(2,alt,Marshal.SizeOf<KeyInput>())==2 && GetForegroundWindow()==origin)
                    SetForegroundWindow(w.Handle);
            }
            await Task.Delay(220,ct);
            if(GetForegroundWindow()==w.Handle){Verify(w,ct);return w;}
        }
        throw new IOException("已找到原窗口，但 Windows 未切换到前台。请从任务栏打开，未新开窗口。");
    }
    static async Task<WindowRef> OpenWeChat(bool newLogin,CancellationToken ct){
        var windows=WeChatWindows();
        if(!newLogin){
            if(windows.Count>0)return await Reuse(windows[0].Window,ct);
            foreach(string name in WeChatProcesses){
                var running=Process.GetProcessesByName(name);
                foreach(var p in running)p.Dispose();
                if(running.Length>0)throw new IOException("微信已在运行，但没找到可核对的主窗口。请从托盘恢复，未新开微信。");
            }
        }
        var path=WeChatPath();
        ct.ThrowIfCancellationRequested();
        using var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)});
        for(int i=0;i<60;i++){
            await Task.Delay(180,ct);
            var next=WeChatWindows().FirstOrDefault(x=>IsWindowVisible(x.Window.Handle) &&
                (!newLogin || (!x.Main && windows.All(old=>old.Window.Handle!=x.Window.Handle))));
            if(next!=null)return await Reuse(next.Window,ct);
        }
        throw new IOException(newLogin?"已请求新登录窗口，但微信没有提供新窗口。原账号未退出。":"未核实微信主窗口，请查看任务栏。");
    }
    static string WeChatPath(){
        // Read only installation directories. Never run a registry command line or a spoken path.
        foreach(var app in new[]{"Weixin","WeChat"}){
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
                using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
                using var key=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\"+app);
                string dir=(key?.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                if(!Machine.IsLocal(dir))continue;
                string file=Path.Combine(dir,app+".exe");
                if(File.Exists(file))return file;
            }
            foreach(var root in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
                string file=Path.Combine(Environment.GetFolderPath(root),"Tencent",app,app+".exe");
                if(File.Exists(file))return file;
            }
        }
        throw new IOException("没有找到电脑版微信。请先安装微信，或手动打开后说「切换到微信」。");
    }
    static void StartChatGPT(){
        // The desktop app is packaged. Resolve the registered Start entry, independent of its versioned install path.
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
        dynamic apps=shell.NameSpace("shell:AppsFolder");
        foreach(string id in new[]{"OpenAI.Codex_2p2nqsd0c76g0!App","OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0!ChatGPT","OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0!App"}){
            dynamic item=apps.ParseName(id);
            if(item!=null && string.Equals((string)item.Name,"ChatGPT",StringComparison.OrdinalIgnoreCase)){
                item.InvokeVerb("open");
                return;
            }
        }
        throw new IOException("开始菜单里没有找到 ChatGPT 桌面版。请先安装，或手动打开后说「切换到 ChatGPT」。");
    }
    static async Task<WindowRef> Launch(VoiceOp kind,CancellationToken ct,bool newWindow=false){
        if(kind is VoiceOp.WeChat or VoiceOp.NewWeChat)return await OpenWeChat(kind==VoiceOp.NewWeChat,ct);
        (string exe,string[] names)=kind switch{
            VoiceOp.Notepad or VoiceOp.Compose=>("notepad.exe",new[]{"notepad"}),
            VoiceOp.Calculator=>("calc.exe",new[]{"calculatorapp","calculator","calc","applicationframehost"}),
            VoiceOp.Paint=>("mspaint.exe",new[]{"mspaint","paint"}),
            VoiceOp.Explorer=>("explorer.exe",new[]{"explorer"}),
            VoiceOp.Chrome=>(@"Google\Chrome\Application\chrome.exe",new[]{"chrome"}),
            VoiceOp.Edge=>(@"Microsoft\Edge\Application\msedge.exe",new[]{"msedge"}),
            VoiceOp.Word=>(@"Microsoft Office\root\Office16\WINWORD.EXE",new[]{"winword"}),
            VoiceOp.Excel=>(@"Microsoft Office\root\Office16\EXCEL.EXE",new[]{"excel"}),
            VoiceOp.ChatGPT=>("",ChatGPTProcesses),
            _=>throw new IOException("应用未列入许可清单。")
        };
        var existing=Windows().Where(w=>names.Contains(w.App) && IsAppWindow(w,kind)).ToList();
        if(!newWindow && kind!=VoiceOp.Compose && existing.Count>0)return await Reuse(existing[0],ct);
        if(kind==VoiceOp.ChatGPT){
            ct.ThrowIfCancellationRequested();StartChatGPT();
            return await WaitForApp(kind,names,ct,120);
        }
        var dir=kind==VoiceOp.Explorer?Environment.GetFolderPath(Environment.SpecialFolder.Windows):Environment.SystemDirectory;
        string file=Path.Combine(dir,exe);
        if(kind is VoiceOp.Chrome or VoiceOp.Edge or VoiceOp.Word or VoiceOp.Excel){
            file=new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}
                .Select(f=>Path.Combine(Environment.GetFolderPath(f),exe)).FirstOrDefault(File.Exists);
            if(file!=null)dir=Path.GetDirectoryName(file);
        }
        if(!File.Exists(file))throw new IOException("没有找到系统应用 "+exe);
        ct.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=dir};
        if(newWindow && kind is VoiceOp.Chrome or VoiceOp.Edge)start.ArgumentList.Add("--new-window");
        using var process=Process.Start(start);
        return await WaitForApp(kind,names,ct,55,newWindow?existing:null);
    }
    static bool IsAppWindow(WindowRef w,VoiceOp kind){
        if(w.App=="applicationframehost")return w.Title.Contains("计算器") || w.Title.Contains("Calculator",StringComparison.OrdinalIgnoreCase);
        if(kind!=VoiceOp.Explorer)return true;
        var cls=new StringBuilder(64);GetClassName(w.Handle,cls,64);
        return cls.ToString()=="CabinetWClass";
    }
    static async Task<WindowRef> WaitForApp(VoiceOp kind,string[] names,CancellationToken ct,int attempts,List<WindowRef> exclude=null){
        for(int i=0;i<attempts;i++){
            await Task.Delay(100,ct);
            var w=Inspect(GetForegroundWindow());
            if(w!=null && names.Contains(w.App) && IsAppWindow(w,kind) && exclude?.Any(old=>old.Handle==w.Handle)!=true)return w;
        }
        throw new IOException(exclude!=null?"已请求新窗口，但未检测到独立的新窗口。":"已请求启动，但未核实应用在前台。未继续操作，请查看任务栏。");
    }
    public static async Task<string> Run(VoicePlan plan,WindowRef target,CancellationToken ct,IntPtr origin=default,MouseStart pointer=null){
        ct.ThrowIfCancellationRequested();
        if(!plan.Executable)throw new IOException("任务不可执行。");
        if(plan.Op==VoiceOp.Mouse)return await RunMouse(plan.Mouse,target,pointer,ct);
        if(!plan.NeedsWindow){
            var stamp=LastEvent();
            target=await Launch(plan.Op,ct,plan.NewWindow);
            if(plan.Op==VoiceOp.ChatGPT)return "ChatGPT 已在前台";
            if(plan.Op==VoiceOp.WeChat)return "微信已在前台";
            if(plan.Op==VoiceOp.NewWeChat)return "已打开新的微信登录窗口，请自行完成登录。";
            if(plan.Op!=VoiceOp.Compose)return "已打开并核对前台窗口 · "+target.App;
            await Task.Delay(470,ct);
            if(LastEvent()!=stamp)throw new IOException("已打开记事本，检测到新的键鼠操作，未写入。");
        } else if(plan.Op==VoiceOp.Focus){
            Verify(target,ct,false);
            var fg=GetForegroundWindow();GetWindowThreadProcessId(fg,out int pid);
            if(fg!=target.Handle && pid!=Environment.ProcessId && fg!=origin)throw new IOException("已切换到其他窗口，任务已停止。");
            await Reuse(target,ct);
        } else if(!await TryActivate(target,ct,IntPtr.Zero))
            throw new IOException("未能切换到目标窗口，请先将它切到前台。");
        Verify(target,ct);
        var h=target.Handle;
        if(plan.Op==VoiceOp.Focus)return "已切换到 "+target.App;
        if(plan.Op is VoiceOp.Maximize or VoiceOp.Minimize or VoiceOp.Restore){
            ShowWindowAsync(h,plan.Op==VoiceOp.Maximize?3:plan.Op==VoiceOp.Minimize?6:9);
            await Task.Delay(320,ct);
            bool ok=plan.Op switch{VoiceOp.Maximize=>IsZoomed(h),VoiceOp.Minimize=>IsIconic(h),_=>!IsZoomed(h)&&!IsIconic(h)};
            if(!ok)throw new IOException("窗口未响应操作。");
            return "已完成 · "+plan.Summary;
        }
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(7));
        var token=limit.Token;
        try{
            return await Task.Run(()=>Interact(plan,target,token),token).WaitAsync(token);
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){
            throw new IOException("目标程序响应超时，请手动核对结果，未自动重试。");
        }
    }
    static IntPtr FocusHandle(WindowRef t){
        var info=new GuiInfo{Size=Marshal.SizeOf<GuiInfo>()};
        uint tid=GetWindowThreadProcessId(t.Handle,out var pid);
        if(pid!=t.Pid || !GetGUIThreadInfo(tid,ref info) || info.Focus==IntPtr.Zero || GetAncestor(info.Focus,2)!=t.Handle)
            throw new IOException("找不到目标窗口的输入焦点。");
        return info.Focus;
    }
    static bool Inside(AutomationElement element,AutomationElement root){
        for(int i=0;i<40 && element!=null;i++){
            if(Automation.Compare(element,root))return true;
            element=TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }
    static void WriteEmpty(WindowRef t,AutomationElement root,string literal,CancellationToken ct){
        if(string.IsNullOrWhiteSpace(literal) || literal.Length>1000 || literal.Any(char.IsControl))
            throw new IOException("只能写入 1 到 1000 字的单行文字。");
        bool test=false;PermitTestWindow(t,ref test);
        if(!test && t.App is not ("notepad" or "wordpad" or "msedge" or "chrome" or "firefox" or "wechat" or "weixin"))
            throw new IOException("当前仅支持记事本、写字板、常用浏览器和微信的普通空白输入框。");
        IntPtr handle=FocusHandle(t);
        var focus=AutomationElement.FocusedElement;
        if(focus==null || !Inside(focus,root) || !focus.Current.IsEnabled || focus.Current.IsOffscreen ||
           !focus.Current.HasKeyboardFocus || focus.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true) is not false ||
           (focus.Current.ControlType!=ControlType.Edit && focus.Current.ControlType!=ControlType.Document))
            throw new IOException("需要普通的空白编辑区。请先点入目标文本框，再按全局快捷键。");
        if(t.App=="notepad"){
            var cls=new StringBuilder(120);GetClassName(handle,cls,120);
            if(cls.ToString() is not ("Edit" or "RichEditD2DPT" or "RichEditD2D" or "RICHEDIT50W"))
                throw new IOException("未找到记事本正文编辑区，已停止。");
            long Length(){
                if(SendMessageTimeout(handle,0x000E,IntPtr.Zero,null,2,700,out var n)==IntPtr.Zero)
                    throw new IOException("无法核实文档内容，请手动查看。");
                return n.ToInt64();
            }
            Verify(t,ct);
            if(FocusHandle(t)!=handle || Length()!=0)throw new IOException("记事本有内容或焦点已改变。请先新建空白标签页。");
            ct.ThrowIfCancellationRequested();
            // EM_REPLACESEL with undo on a verified empty editor. No clipboard or global key injection.
            if(SendMessageTimeout(handle,0x00C2,new IntPtr(1),literal,2,1200,out _)==IntPtr.Zero || Length()!=literal.Length)
                throw new IOException("写入结果未核实，请手动检查文档，未重试。");
            return;
        }
        if(focus.Current.ControlType!=ControlType.Edit ||
            !focus.TryGetCurrentPattern(ValuePattern.Pattern,out var obj) || obj is not ValuePattern value || value.Current.IsReadOnly)
            throw new IOException("该编辑区不支持安全写入。请改用空白记事本。");
        Verify(t,ct);
        if(!focus.Current.HasKeyboardFocus || FocusHandle(t)!=handle || value.Current.Value!="")
            throw new IOException("输入框已有内容或焦点变化，未覆盖。");
        ct.ThrowIfCancellationRequested();
        value.SetValue(literal);
        if(value.Current.Value!=literal)throw new IOException("无法确认输入结果，未重试。");
    }

    static string Interact(VoicePlan plan,WindowRef t,CancellationToken ct){
        Verify(t,ct);
        var root=AutomationElement.FromHandle(t.Handle);
        if(plan.Op==VoiceOp.Compose || plan.Op==VoiceOp.Type){
            WriteEmpty(t,root,plan.Data,ct);
            return "已写入 "+plan.Data.Length+" 个字符 · 未发送或保存";
        }
        if(plan.Op==VoiceOp.Click && VoicePlan.ButtonAllowed(plan.Data)){
            string label=plan.Data;
            if(label=="清除" && t.App is not ("calculatorapp" or "calculator" or "calc"))
                throw new IOException("仅允许在计算器中清除当前算式。");
            var names=new List<string>{label};
            if(t.App is "calculatorapp" or "calculator" or "calc"){
                string digits="零一二三四五六七八九";
                if(label.Length==1 && char.IsAsciiDigit(label[0]))names.Add(digits[label[0]-'0'].ToString());
                if(label.Length==1 && digits.IndexOf(label)>=0)names.Add(digits.IndexOf(label).ToString());
            }
            var condition=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.IsEnabledProperty,true),new PropertyCondition(AutomationElement.IsOffscreenProperty,false));
            var set=root.FindAll(TreeScope.Descendants,condition).Cast<AutomationElement>()
                .Where(e=>!e.Current.IsPassword && names.Contains(e.Current.Name)).Take(2).ToList();
            if(set.Count!=1)throw new IOException(set.Count>1?"找到多个同名按钮，已停止以避免误点。":"未找到可用的同名按钮。");
            var button=set[0];
            if(!button.TryGetCurrentPattern(InvokePattern.Pattern,out var pattern) || !Inside(button,root) ||
                button.Current.IsOffscreen || !names.Contains(button.Current.Name))throw new IOException("按钮已变化或不支持操作。");
            Verify(t,ct);((InvokePattern)pattern).Invoke();
            return "已调用「"+label+"」按钮，请核对目标程序的反应。";
        }
        if(plan.Op is VoiceOp.ScrollDown or VoiceOp.ScrollUp){
            bool down=plan.Op==VoiceOp.ScrollDown;
            var focused=AutomationElement.FocusedElement;
            ScrollPattern scroll=null;
            if(focused!=null && Inside(focused,root)){
                for(int i=0;i<35 && focused!=null;i++){
                    if(focused.TryGetCurrentPattern(ScrollPattern.Pattern,out var p) && ((ScrollPattern)p).Current.VerticallyScrollable){
                        scroll=(ScrollPattern)p;break;
                    }
                    if(Automation.Compare(focused,root))break;
                    focused=TreeWalker.RawViewWalker.GetParent(focused);
                }
            }
            if(scroll==null){
                var regions=root.FindAll(TreeScope.Descendants,new AndCondition(
                    new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty,true),
                    new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
                foreach(AutomationElement el in regions){
                    if(el.TryGetCurrentPattern(ScrollPattern.Pattern,out var p) && ((ScrollPattern)p).Current.VerticallyScrollable){
                        if(scroll!=null)throw new IOException("多个滚动区域，请先点入目标正文后再试。");
                        scroll=(ScrollPattern)p;
                    }
                }
            }
            if(scroll==null)throw new IOException("当前窗口没有可访问的垂直滚动区域。");
            double start=scroll.Current.VerticalScrollPercent;
            if(down?start>=100:start==0)return "已经到达页面边界。";
            Verify(t,ct);
            scroll.Scroll(ScrollAmount.NoAmount,down?ScrollAmount.LargeIncrement:ScrollAmount.LargeDecrement);
            ct.WaitHandle.WaitOne(250);ct.ThrowIfCancellationRequested();
            double end=scroll.Current.VerticalScrollPercent;
            return (down?end>start:end<start)?"已"+plan.Summary+" · 当前位置 "+end.ToString("0")+"%":"未检测到位置变化，已停止。";
        }
        throw new IOException("未开放该操作。");
    }
}

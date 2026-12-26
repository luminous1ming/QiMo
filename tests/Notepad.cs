namespace QiMo;
static partial class Tests {
    // Manual integration test. Target only a new, uniquely named empty scratch document.
    static async Task Notepad(){
        if(Process.GetProcessesByName("Notepad").Length!=0)throw new Exception("Skipped: an existing Notepad process is running.");
        string name="QiMo-"+Guid.NewGuid().ToString("N");
        string file=Path.Combine(AppContext.BaseDirectory,name+".txt");
        File.WriteAllText(file,"");
        using var child=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){
            UseShellExecute=false,ArgumentList={file}});
        WindowRef target=null;
        for(int i=0;i<60;i++){
            await Task.Delay(120);
            var window=DesktopActions.Inspect(DesktopActions.GetForegroundWindow());
            if(window?.App=="notepad" && window.Title.Contains(name)){target=window;break;}
        }
        Expect(target!=null,"foreground unique scratch note");
        await Task.Delay(700);
        Console.WriteLine("Isolated Notepad editor: "+DesktopActions.NoteClass(target));
        var action=VoicePlan.Parse("输入栖模语音测试");
        Console.WriteLine(await DesktopActions.Run(action,target,CancellationToken.None));
        Console.WriteLine("PASS scratch Notepad");
        DesktopActions.UndoFixture(target,name,action.Data);
    }
}
static partial class DesktopActions {
    public static string NoteClass(WindowRef t){
        var cls=new StringBuilder(120);
        GetClassName(FocusHandle(t),cls,120);
        var a=System.Windows.Automation.AutomationElement.FocusedElement;
        return cls+" "+a.Current.ControlType.ProgrammaticName+" password="+a.Current.IsPassword+" focus="+a.Current.HasKeyboardFocus;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode, EntryPoint="SendMessageTimeoutW")]
    static extern IntPtr ReadTestText(IntPtr hwnd,uint msg,IntPtr len,StringBuilder text,uint flags,uint timeout,out IntPtr result);
    public static void UndoFixture(WindowRef t,string label,string sample){
        var w=Inspect(GetForegroundWindow());
        if(w?.Handle!=t.Handle || w.Pid!=t.Pid || !w.Title.Contains(label))return;
        var edit=FocusHandle(w);var buf=new StringBuilder(256);
        if(ReadTestText(edit,13,new IntPtr(256),buf,2,1000,out _)==IntPtr.Zero || buf.ToString()!=sample)return;
        if(SendMessageTimeout(edit,0x0304,IntPtr.Zero,null,2,700,out _)==IntPtr.Zero)return;
        if(SendMessageTimeout(edit,14,IntPtr.Zero,null,2,700,out var left)==IntPtr.Zero || left!=IntPtr.Zero)return;
        if(Inspect(GetForegroundWindow())==t)Process.GetProcessById(t.Pid).CloseMainWindow();
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
[assembly: AssemblyTitle("栖模 · QiMo")]
[assembly: AssemblyDescription("本地对话、图像与视频生成工作台")]
[assembly: AssemblyProduct("栖模")]
[assembly: AssemblyVersion("1.2.0.0")]
class Launcher {
    static byte[] Load(string name) {
        using(Stream input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var output=new MemoryStream()){input.CopyTo(output);return output.ToArray();}
    }
    static string Digest(byte[] buffer) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(buffer)).Replace("-","");
    }
    static void Put(string file,byte[] data) {
        if(File.Exists(file) && Digest(File.ReadAllBytes(file))==Digest(data))return;
        File.WriteAllBytes(file,data);
    }
    [STAThread]static void Main(){
        try {
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet");
            string dotnet=Path.Combine(root,"dotnet.exe");
            if(!File.Exists(dotnet)||Directory.GetDirectories(Path.Combine(root,"shared","Microsoft.WindowsDesktop.App"),"8.0.*").Length==0)
                throw new Exception("请先安装 Microsoft .NET 8 Desktop Runtime x64。");
            var dll=Load("QiMo.dll");var json=Load("QiMo.runtimeconfig.json");
            string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QiMo","app",Digest(dll).Substring(0,16));
            Directory.CreateDirectory(home);
            string path=Path.Combine(home,"QiMo.dll");
            Put(path,dll);Put(Path.Combine(home,"QiMo.runtimeconfig.json"),json);
            Put(Path.Combine(home,"Markdig.dll"),Load("Markdig.dll"));
            Put(Path.Combine(home,"sd.zip"),Load("sd.zip"));
            Put(Path.Combine(home,"markdig-license.txt"),Load("markdig-license.txt"));
            var pi=new ProcessStartInfo(dotnet){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=home,Arguments="\""+path+"\""};
            pi.EnvironmentVariables["QIMO_LAUNCHER"]=Application.ExecutablePath;
            Process.Start(pi);
        }catch(Exception e){MessageBox.Show(e.Message,"栖模 · 启动失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}

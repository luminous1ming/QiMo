using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
[assembly: AssemblyTitle("栖模 · QiMo")]
[assembly: AssemblyDescription("本地对话、语音操作、图像与视频生成工作台")]
[assembly: AssemblyProduct("栖模")]
[assembly: AssemblyVersion("1.8.0.0")]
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
    // The desktop runtime has WinRT projection support. Only cropped pixel buffers cross the private pipes.
    static void ReadLabels(){
        try{
            using(var input=new BinaryReader(Console.OpenStandardInput()))
            using(var output=new BinaryWriter(Console.OpenStandardOutput())){
                var engine=OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-CN"));
                if(engine==null)throw new InvalidOperationException();
                int w=input.ReadInt32(),h=input.ReadInt32();
                if(w<1 || h<1 || w>4096 || h>4096 || w*h>10000000)throw new InvalidDataException();
                byte[] data=input.ReadBytes(w*h*4);
                if(data.Length!=w*h*4)throw new EndOfStreamException();
                using(var writer=new Windows.Storage.Streams.DataWriter()){
                    writer.WriteBytes(data);Array.Clear(data,0,data.Length);
                    using(var image=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
                        var task=engine.RecognizeAsync(image);
                        while(task.Status==Windows.Foundation.AsyncStatus.Started)Thread.Sleep(5);
                        var result=task.GetResults();
                        output.Write(result.TextAngle??0.0);
                        output.Write(result.Lines.Count);
                        foreach(var line in result.Lines){
                            output.Write(line.Words.Count);
                            foreach(var word in line.Words){
                                var rect=word.BoundingRect;
                                output.Write(word.Text);
                                output.Write((int)rect.X);output.Write((int)rect.Y);
                                output.Write((int)rect.Width);output.Write((int)rect.Height);
                            }
                        }
                    }
                }
            }
        }catch{Environment.ExitCode=2;}
    }
    [STAThread]static void Main(string[] args){
        if(args.Length==1 && args[0]=="--screen-ocr"){
            var worker=new Thread(ReadLabels);
            worker.SetApartmentState(ApartmentState.MTA);worker.Start();worker.Join();return;
        }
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
            foreach(string name in Assembly.GetExecutingAssembly().GetManifestResourceNames()){
                if(name=="QiMo.dll" || name=="QiMo.runtimeconfig.json")continue;
                Put(Path.Combine(home,Path.GetFileName(name)),Load(name));
            }
            var pi=new ProcessStartInfo(dotnet){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=home,Arguments="\""+path+"\""};
            pi.EnvironmentVariables["QIMO_LAUNCHER"]=Application.ExecutablePath;
            Process.Start(pi);
        }catch(Exception e){MessageBox.Show(e.Message,"栖模 · 启动失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}

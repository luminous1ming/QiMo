namespace QiMo;
static partial class Tests {
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Contains("--vision-pack")){
                var cfg=Settings.Read();
                var hw=new Machine();hw.Refresh(cfg);
                Console.WriteLine(VisionPack.Folder(cfg)+" · "+hw.Card?.Name+" · "+hw.Gpu+" · "+hw.Free+" GiB");
                long last=-100;
                VisionPack.Ensure(cfg,hw.Card,new Progress<Transfer>(x=>{
                    long mb=x.Done/1000000;
                    if(mb>=last+50 || mb<last){Console.WriteLine(x.Stage+" "+mb+" MB");last=mb;}
                }),CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine("Verified both Qwen3-VL files");return 0;
            }
            if(args.Contains("--voice-pack")){
                var cfg=Settings.Read();
                var hw=new Machine();hw.Refresh(cfg);
                var folder=VoicePack.Folder(cfg);
                Console.WriteLine("Direct pack via "+hw.Card?.Name+" -> "+folder);
                VoicePack.Ensure(folder,hw.Card, new Progress<Transfer>(x=>Console.WriteLine(x.Stage+" "+x.Done)),CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine("Verified both files");
                return 0;
            }
            if(args.Contains("--vision"))Vision(args.Contains("--cpu")).GetAwaiter().GetResult();
            if(args.Contains("--speech"))Speech();
            if(args.Contains("--fast-wake"))FastWake();
            if(args.Contains("--mic"))Microphone();
            if(args.Contains("--wake"))return AppLaunch(true,args.Contains("--apps"));
            if(args.Contains("--apps"))return AppLaunch(false,true);
            if(args.Contains("--integration"))return Integration(args.Contains("--chain"));
            if(args.Contains("--engine"))Inference(args.Contains("--small"),args.Contains("--cpu")).GetAwaiter().GetResult();
            if(args.Contains("--fixture"))return Fixture(args.Last());
            if(args.Contains("--vision-fixture"))return VisionFixture(args.Last());
            if(args.Contains("--vision-ui"))return MouseIntegration(true);
            if(args.Contains("--desktop"))Desktop().GetAwaiter().GetResult();
            if(args.Contains("--mouse"))return MouseIntegration();
            if(args.Contains("--notepad"))Notepad().GetAwaiter().GetResult();
            if(args.Length==0||args.Contains("--core"))Core();
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

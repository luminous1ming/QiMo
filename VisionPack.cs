namespace QiMo;

static class VisionPack {
    const string Repo="Qwen/Qwen3-VL-2B-Instruct-GGUF";
    public const string Name="Qwen3-VL 2B";
    public static readonly Model Main=new(Name,"视觉",2,2,"屏幕定位",Repo,
        "Qwen3VL-2B-Instruct-Q4_K_M.gguf",1107409952,"089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae");
    public static readonly Model Projector=new(Name,"视觉",0,0,"视觉编码器",Repo,
        "mmproj-Qwen3VL-2B-Instruct-F16.gguf",819394848,"c3d5afbef5287953acd57b4043d2269456e5761a4eaccb3b71b062996970aea5");
    static readonly Model[] Files={Main,Projector};
    public static string Folder(Settings cfg)=>Path.Combine(cfg.Folder,"voice","qwen3-vl-2b");
    public static bool Ready(Settings cfg)=>Files.All(m=>{
        var file=new FileInfo(Path.Combine(Folder(cfg),m.File));
        return file.Exists && file.Length==m.Size;
    });
    public static async Task Ensure(Settings cfg,Adapter card,IProgress<Transfer> progress,CancellationToken ct){
        string dir=Folder(cfg);
        if(!Machine.IsLocal(dir))throw new IOException("请将视觉模型放在本地磁盘。");
        foreach(var m in Files){
            ct.ThrowIfCancellationRequested();
            var path=Path.Combine(dir,m.File);
            if(File.Exists(path))await Direct.Verify(m,path,ct).ConfigureAwait(false);
            else{
                if(card==null)throw new IOException("没有找到完整的视觉模型，请先下载。");
                using var client=new Direct(card);
                await client.Download(m,dir,progress,ct).ConfigureAwait(false);
            }
        }
    }
}

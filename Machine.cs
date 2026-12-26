using System.Runtime.InteropServices;
namespace QiMo;
sealed class Settings {
    public static string Home=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QiMo");
    public static string Profile=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string Location=>Path.Combine(Home,"settings.json");
    public string Folder {get;set;}=Directory.Exists(@"D:\AI_model\model")?@"D:\AI_model\model":Path.Combine(Home,"models");
    public string Engine {get;set;}="";
    public string Mode {get;set;}="自动";
    public int Context {get;set;}=4096;
    public string Interface {get;set;}="";
    public bool VoiceHotkey {get;set;}=true;
    public bool VoiceDirect {get;set;}=true;
    public bool WakeEnabled {get;set;}
    public bool VisionEnabled {get;set;}=true;
    public bool WindowsSpeech {get;set;}
    public List<string> Imported {get;set;}=new();
    public List<Model> Added {get;set;}=new();
    public IEnumerable<Model> Catalog()=>Added.Concat(Model.All).DistinctBy(x=>x.File,StringComparer.OrdinalIgnoreCase);
    public static Settings Read() {
        try {
            var s=JsonSerializer.Deserialize<Settings>(File.ReadAllText(Location));
            if(s!=null && s.Context is 2048 or 4096 or 8192 && s.Imported!=null && Machine.IsLocal(s.Folder) && s.Mode is "自动" or "CPU" or "Vulkan"){
                s.Added=(s.Added??new()).Select(Model.Restore).Where(x=>x!=null).DistinctBy(x=>x.File,StringComparer.OrdinalIgnoreCase).ToList();
                return s;
            }
        }catch{}
        return new();
    }
    public void Save() {
        Directory.CreateDirectory(Home);
        File.WriteAllText(Location+".tmp",JsonSerializer.Serialize(this));File.Move(Location+".tmp",Location,true);
    }
    public IEnumerable<string> Files() {
        var list=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            if(Directory.Exists(Folder)) foreach(var f in Directory.EnumerateFiles(Folder,"*.gguf",SearchOption.TopDirectoryOnly)) list.Add(f);
        }catch{}
        foreach(var f in Imported.Where(f=>Machine.IsLocal(f)&&File.Exists(f)))list.Add(f);
        return list.OrderBy(f=>Path.GetFileName(f));
    }
    public string FindEngine(bool cpu) {
        if(Machine.IsLocal(Engine) && File.Exists(Engine))return Engine;
        string path=Path.Combine(Profile,".lmstudio","extensions","backends");
        if(Directory.Exists(path)) {
            var choices=Directory.GetDirectories(path,"llama.cpp-win-x86_64-*")
                .Where(p=>!p.Contains("cuda",StringComparison.OrdinalIgnoreCase) && !p.Contains("rocm",StringComparison.OrdinalIgnoreCase))
                .OrderBy(p=>File.Exists(Path.Combine(p,"ggml-vulkan.dll"))==cpu)
                .ThenByDescending(p=>Version.TryParse(Path.GetFileName(p).Split('-').Last(),out var v)?v:new Version());
            foreach(var p in choices)if(File.Exists(Path.Combine(p,"llama-server.exe")))return Path.Combine(p,"llama-server.exe");
        }
        return "";
    }
}

sealed class Machine {
    [StructLayout(LayoutKind.Sequential)]
    struct Mem { public uint len,load; public ulong total,free,page,pfree,virt,vfree,extra; }
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Mem m);
    public const double GiB=1073741824;
    public double Total,Free,Disk,Vram;
    public string Cpu="CPU",Gpu="未检测到独显",Drive;
    public bool Shared=true;
    public int Threads=>Math.Clamp(Environment.ProcessorCount/2,1,16);
    public Adapter[] Cards=Array.Empty<Adapter>();
    public Adapter Card;
    public bool Tun;
    bool bundledLegacy;
    public bool CheckBackend(string id)=>bundledLegacy && System.Text.RegularExpressions.Regex.IsMatch(id,@"(?i)(lfm3|inkling[-_.]?2|liquidai/d1-|ternary-bonsai)");
    public double Reserve=>Math.Max(2,Total*.10);
    public double Budget=>Math.Max(0,Free-Reserve);
    public static bool IsLocal(string p) {
        try {return !string.IsNullOrWhiteSpace(p)&&Path.IsPathFullyQualified(p)&&p[1]==':' && new DriveInfo(Path.GetPathRoot(p)).DriveType is DriveType.Fixed or DriveType.Removable;}
        catch{return false;}
    }
    public void Refresh(Settings s) {
        try{
            string path=s.FindEngine(s.Mode=="CPU");
            bundledLegacy=Version.TryParse(Path.GetFileName(Path.GetDirectoryName(path))?.Split('-').Last(),out var v) && v<=new Version(2,41,0);
        }catch{bundledLegacy=false;}
        var m=new Mem{len=(uint)Marshal.SizeOf<Mem>()};
        if(GlobalMemoryStatusEx(ref m)){Total=m.total/GiB;Free=m.free/GiB;}
        try{
            Cpu=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU").ToString().Split(" w/")[0].Split(" with ")[0].Replace("AMD ","").Replace("(R)","").Replace("(TM)","").Trim();
            using var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach(var name in root.GetSubKeyNames().Where(k=>int.TryParse(k,out _))){
                using var key=root.OpenSubKey(name);
                string gpu=key?.GetValue("DriverDesc") as string??"";
                if(!(key?.GetValue("MatchingDeviceId") as string??"").StartsWith(@"PCI\",StringComparison.OrdinalIgnoreCase) || gpu=="")continue;
                var sz=key.GetValue("HardwareInformation.qwMemorySize");
                double gb=sz is long v?v/GiB:sz is byte[] b && b.Length>=8 ? BitConverter.ToUInt64(b)/GiB:0;
                if(gb<Vram)continue;
                Gpu=gpu.Replace("AMD ","").Replace(" Graphics","").Replace("NVIDIA GeForce ","").Replace("(R)","");
                Vram=gb;Shared=gb<1.5 || System.Text.RegularExpressions.Regex.IsMatch(gpu,@"Radeon(?:\(TM\))? (?:\d+M |)Graphics|Iris|UHD Graphics",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
        }catch{}
        try{ Drive=Path.GetPathRoot(s.Folder);Disk=new DriveInfo(Drive).AvailableFreeSpace/GiB; }catch{Disk=0;}
        try{Cards=Adapter.Detect(); Tun=Adapter.Tunnel();}catch{Cards=Array.Empty<Adapter>();}
        Card=s.Interface=="" ? Cards.FirstOrDefault() : Cards.FirstOrDefault(c=>c.Id==s.Interface);
    }
    public int Fit(Model m,Settings s) {
        var required=m.Required(s.Context);
        if(required>Budget)return 3;
        if(required>Budget*.78 || (Shared && m.Params>10))return 2;
        if(m.Params>5 && (Shared||required>Vram*.85))return 1;
        return 0;
    }
    public string Label(Model m,Settings s)=>new[]{"很合适","可运行","较吃力","内存紧张"}[Fit(m,s)];
    public Model Pick(Settings s,string filter) {
        var target=Shared || s.Mode=="CPU" ? (Total>=12?3:2) : Vram>=18 ? 12 : Vram>=10 ? 9 : 4;
        if(filter=="轻量")target=2;
        if(filter=="编程")target=7;
        return Model.All.Where(m=>filter=="全部" || m.Kind==filter)
            .OrderBy(m=>Fit(m,s)>=2?3:0)
            .ThenBy(m=>Disk<(m.Size/GiB+.5) && !File.Exists(Path.Combine(s.Folder,m.File)))
            .ThenBy(m=>Fit(m,s)==3?m.Params+100:Math.Abs(m.Params-target))
            .First();
    }
}

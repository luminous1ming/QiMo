using System.Text.RegularExpressions;
namespace QiMo;
record Model(string Name,string Kind,double Params,double Overhead,string Description,string Repo,string File,long Size,string Hash) {
    public string Via {get;init;}="MS";
    public string Revision {get;init;}="";
    public string Subdir {get;init;}="";
    public string Source=>Via switch {"HF"=>"Hugging Face 原站","Mirror"=>"HF 镜像 · hf-mirror.com",_=>"魔搭 ModelScope"};
    public string Url => Via switch {
        "HF"=>"https://huggingface.co/"+Repo+"/resolve/"+Revision+"/"+Subdir+File,
        "Mirror"=>"https://hf-mirror.com/"+Repo+"/resolve/main/"+Subdir+File,
        "MS"=>"https://modelscope.cn/models/"+Repo+"/resolve/master/"+Subdir+File,
        _=>throw new IOException("未识别的来源，已拒绝下载。")
    };
    public string GB => Size<1000000000 ? $"{Size/1e6:0} MB" : $"{Size/1e9:0.00} GB";
    public double Required(int ctx)=>Math.Ceiling((Size/1073741824.0+1.0+(Overhead-1.0)*ctx/4096)*10)/10;
    public string Quant{
        get{
            var q=Regex.Match(File,@"(?i)(?:^|[-._])((?:UD-)?(?:I?Q[0-9][A-Za-z0-9_]*|BF16|FP16|F16|F32|MXFP4(?:_MOE)?))\.gguf$");
            return q.Success?q.Groups[1].Value.ToUpperInvariant():"GGUF";
        }
    }
    public static bool ValidRepo(string s)=>s!=null && Regex.IsMatch(s,@"\A[A-Za-z0-9_-][A-Za-z0-9._-]{0,90}/[A-Za-z0-9_-][A-Za-z0-9._-]{0,150}\z") && !s.Contains("..");
    public bool Same(Model other)=>other!=null && Size==other.Size && string.Equals(Hash,other.Hash,StringComparison.OrdinalIgnoreCase);
    public static Model Restore(Model x) {
        if(x==null || x.Via is not ("HF" or "Mirror" or "MS"))return null;
        return FromRepo(x.Repo,(x.Subdir??"")+x.File,x.Size,x.Hash,x.Via,x.Revision??"");
    }
    public static string RepoName(string input) {
        var match=Regex.Match((input??"").Trim(),@"^(?:https://(?:www\.)?modelscope\.cn/models/)?([a-zA-Z0-9_-][a-zA-Z0-9._-]{0,90}/[a-zA-Z0-9_-][a-zA-Z0-9._-]{0,150})(?:/files(?:\?[^#]*)?)?/?$");
        if(!match.Success)throw new IOException("请输入魔搭的「作者/仓库名」，例如 unsloth/Qwen3-0.6B-GGUF。");
        return match.Groups[1].Value;
    }
    public static Model FromRepo(string repo,string file,long bytes,string hash,string via="MS",string revision="") {
        if(Regex.IsMatch((repo??"")+"/"+file,@"(?i)wan[-_.]?2[._][12]|z[-_]image|umt5-xxl|sdxl[-_]|stable[-_]diffusion|flux[.-]"))return null;
        if(!ValidRepo(repo) || string.IsNullOrEmpty(file) || file.Length>320 || file.Contains("..") ||
           via is not ("MS" or "HF" or "Mirror") || (via!="MS" && !Regex.IsMatch(revision??"",@"\A[0-9a-f]{40}\z")))return null;
        string dir=file[..(file.LastIndexOf('/')+1)];
        if(!Regex.IsMatch(dir,@"\A(?:[a-zA-Z0-9_-][a-zA-Z0-9_.-]{0,90}/){0,3}\z"))return null;
        file=file[dir.Length..];
        if(file==null || hash==null || !Regex.IsMatch(file,@"(?i)\A[a-z0-9_-][a-z0-9_.-]{0,175}\.gguf\z") ||
            Regex.IsMatch(dir+file,@"(?i)mmproj|vision|-\d+-of-\d+|(^|[./_-])(imatrix|mtp|dflash|drafter|draft|dspark|projector|adapter|lora|vocab|clip|embed|embedding|reranker|tokenizer)([./_-]|$)") ||
            Regex.IsMatch(file,@"(?i)^(?:con|aux|nul|prn|com\d|lpt\d)\.") ||
            !Regex.IsMatch(hash,@"\A[a-fA-F0-9]{64}\z") || bytes<1024*1024 || bytes>256L*1024*1024*1024)return null;
        var known=All.FirstOrDefault(x=>x.File.Equals(file,StringComparison.OrdinalIgnoreCase)&&x.Size==bytes&&x.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
        double b=MarketItem.Scale(repo);
        return new Model(known?.Name??Path.GetFileNameWithoutExtension(file),"外部",known?.Params??(b>0?b:bytes/650000000.0),known?.Overhead??Math.Max(2,bytes/4e9+2),
            known?.Description??"外部模型的内存为粗略估算。请核对模型架构和作者，只下载可信的文本模型。",repo,file,bytes,hash.ToLowerInvariant())
            {Via=via,Revision=revision,Subdir=dir};
    }
    public static readonly Model[] All={
        new("Nanbeige 4.3 3B","通用",3,3.4,"新款中英双语小模型，可尝试中文问答、代码和办公写作。","Nanbeige/Nanbeige4.3-3B-GGUF","Nanbeige4.3-3B-Q4_K_M.gguf",2793675360L,"13e6af49c47760a4f05cb438ca6d0828ff351f937e9f3fd78ae87a54b23c67d8"),
        new("Nemotron 3.5 Bolt E4B","通用",4,3.2,"适合多轮对话和按要求整理文字，可用 AMD 核显尝试。","unsloth/NVIDIA-Nemotron-3.5-Bolt-E4B-GGUF","NVIDIA-Nemotron-3.5-Bolt-E4B-UD-Q4_K_XL.gguf",5060482240L,"84ff34f5834b929043f5ae74799e8d562d4056998f6a5923ceb44831e8ad84d6"),
        new("MiniCPM5 2B","轻量",2,2.2,"适合在本机尝试轻量问答与中文改写。","OpenBMB/MiniCPM5-2B-gguf","MiniCPM5-2B-Q4_K_M.gguf",1561318368L,"ec2d5801640099e97d8d7e8003ad4d81f336e757811f03a26173dddf386602fd"),
        new("Gemma 4 E4B","通用",4,3.1,"适合日常对话和多语言写作。栖模当前仅加载文本权重。","unsloth/gemma-4-E4B-it-GGUF","gemma-4-E4B-it-Q4_K_M.gguf",4977171584L,"85a896a047553e842f25297ee5b031d64ff30147d9c4af17b1e4b394cd1fab87"),
        new("Granite 4.2 3B","通用",3,2.4,"用于短文梳理，适合内存有限的电脑。","ibm-granite/granite-4.2-3b-GGUF","granite-4.2-3b-Q4_K_M.gguf",2244011552L,"e0406663965846ae22a403456eb826ccce5f450840491f71952f18a7cb78e7d5"),
        new("MiniCPM5 1B","轻量",1,1.8,"小体积中英双语模型，用于轻量问答和流程测试。","OpenBMB/MiniCPM5-1B-GGUF","MiniCPM5-1B-Q4_K_M.gguf",688065920L,"81b64d05a23b17b34c475f42b3e72fbde62d4b92cc34541f7a8031d0752deafa"),
        new("Gemma 4 E2B","轻量",2,2.7,"适合短对话和简单文本改写。","unsloth/gemma-4-E2B-it-GGUF","gemma-4-E2B-it-Q4_K_M.gguf",3106738272L,"740185b21d22ceb83a11c3aa62ad5842ef32c70f6096d756bbee85a1e4ec34b8"),
        new("Gemma 4 12B","通用",12,4,"可尝试较复杂的阅读和总结，核显上生成可能较慢。","unsloth/gemma-4-12B-it-GGUF","gemma-4-12b-it-Q4_K_M.gguf",7121861440L,"0a270ec9fe6b34f4a0d33992b6135117b484ebc4766ab76b51d4ae8c457e4c42"),
        new("Qwen3.8 27B","推理",27,5.4,"低比特量化可缩小权重，可能损失精度，建议先尝试短上下文。","unsloth/Qwen3.8-27B-GGUF","Qwen3.8-27B-UD-Q3_K_XL.gguf",13146393504L,"7b20f0679da6f5c6ec7971e241630f44fe1e123e5c99bfea90c433268b355723"),
        new("Gemma 4 26B A4B","通用",26,5.7,"混合专家模型需要加载完整权重，请检查内存预算。","unsloth/gemma-4-26B-A4B-it-GGUF","gemma-4-26B-A4B-it-UD-Q4_K_M.gguf",16947541728L,"f2c28b3dc4776931ac6f879e11f203dec637ea0f14267a86ec8f6165f63f293f"),
        new("Muse Glimmer 30B","编程",30,5.3,"低比特量化实验选项，启动前请预留足够内存。","unsloth/Muse-Glimmer-30B-GGUF","Muse-Glimmer-30B-UD-Q3_K_XL.gguf",13360983072L,"820d18e00c59376331eba62dd716a6bcdcaa305c2316f5da3a2fab36c7c37e15"),
        new("Qwen3.5 4B","通用",4,2.8,"中文聊天、写作和总结。权重较小，适合核显日常使用。","unsloth/Qwen3.5-4B-GGUF","Qwen3.5-4B-Q4_K_M.gguf",2740937888L,"00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4"),
        new("Qwen3.5 9B","通用",9,3.6,"适合长文整理和复杂问答，比 4B 更占内存。","unsloth/Qwen3.5-9B-GGUF","Qwen3.5-9B-Q4_K_M.gguf",5680522464L,"03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8"),
        new("Qwen2.5 Coder 7B","编程",7,2.5,"适合写脚本、解释代码和排查报错。","Qwen/Qwen2.5-Coder-7B-Instruct-GGUF","qwen2.5-coder-7b-instruct-q4_k_m.gguf",4683073536L,"509287f78cb4d4cf6b3843734733b914b2c158e43e22a7f4bf5e963800894d3c"),
        new("DeepSeek R1 Distill 7B","推理",7,2.6,"适合推理和数学题，生成思考内容可能较慢。","unsloth/DeepSeek-R1-Distill-Qwen-7B-GGUF","DeepSeek-R1-Distill-Qwen-7B-Q4_K_M.gguf",4683073248L,"78272d8d32084548bd450394a560eb2d70de8232ab96a725769b1f9171235c1c"),
        new("Qwen3.5 2B","轻量",2,2,"用于短文改写、分类和简单对话。","unsloth/Qwen3.5-2B-GGUF","Qwen3.5-2B-Q4_K_M.gguf",1280835840L,"aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223"),
        new("Qwen3 0.6B","轻量",0.6,1.2,"适合快速验证下载和本机推理，复杂回答容易出错。","unsloth/Qwen3-0.6B-GGUF","Qwen3-0.6B-Q4_K_M.gguf",396705472L,"ac2d97712095a558e31573f62f466a3f9d93990898b0ec79d7c974c1780d524a"),
        new("Qwen3 4B","通用",4,2.3,"轻量聊天与中文问答，使用千问官方量化文件。","Qwen/Qwen3-4B-GGUF","Qwen3-4B-Q4_K_M.gguf",2497280256L,"7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5"),
        new("Qwen2.5 Coder 3B","编程",3,1.9,"适合代码片段和简单脚本，占用较低。","Qwen/Qwen2.5-Coder-3B-Instruct-GGUF","qwen2.5-coder-3b-instruct-q4_k_m.gguf",2104932800L,"724fb256bec1ff062b2f65e4569e871ad2e95ab2a3989723d1769c54294730b7"),
        new("Qwen3 8B","通用",8,3,"兼顾中文表达和指令跟随，使用千问官方量化文件。","Qwen/Qwen3-8B-GGUF","Qwen3-8B-Q4_K_M.gguf",5027783488L,"d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785"),
        new("Qwen3 14B","通用",14,4.3,"适合复杂对话，核显上生成速度可能较慢。","Qwen/Qwen3-14B-GGUF","Qwen3-14B-Q4_K_M.gguf",9001752960L,"500a8806e85ee9c83f3ae08420295592451379b4f8cf2d0f41c15dffeb6b81f0"),
        new("Qwen3 32B","通用",32,6.5,"更适合大内存或独显设备，加载前请预留足够空间。","Qwen/Qwen3-32B-GGUF","Qwen3-32B-Q4_K_M.gguf",19762149024L,"efd971561896866f0e910cce52761ca77b1b138090c7f15fe284676d57d1f689"),
    };
}

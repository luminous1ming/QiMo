namespace QiMo;
record MediaPack(string Name,string Variant,string Hint,bool Video,int Steps,int Cfg,double FixedGiB,double BufferGiB,int TargetVram,params Model[] Files){
    static readonly Model sd=new("v1-5-pruned-emaonly-fp16.safetensors","媒体",0,0,"","Comfy-Org/stable-diffusion-1.5","v1-5-pruned-emaonly-fp16.safetensors",2132696762L,"e9476a13728cd75d8279f6ec8bad753a66a1957ca375a1464dc63b37db6e3916"){Revision="9cfd069101959ca3828bf9c04a4419870832b74f"};
    static readonly Model xl=new("sd_xl_turbo_1.0_fp16.safetensors","媒体",0,0,"","stabilityai/sdxl-turbo","sd_xl_turbo_1.0_fp16.safetensors",6938081905L,"e869ac7d6942cb327d68d5ed83a40447aadf20e0c3358d98b2cc9e270db0da26"){Revision="71153311d3dbb46851df1931d3ca6e939de83304"};
    static readonly Model z=new("z_image_turbo-Q4_K.gguf","媒体",0,0,"","leejet/Z-Image-Turbo-GGUF","z_image_turbo-Q4_K.gguf",3864250304L,"14b375ab4f226bc5378f68f37e899ef3c2242b8541e61e2bc1aff40976086fbd"){Revision="c61c0e422dc8b541b7548cf33a4ef8302b0f8085"};
    static readonly Model qwen=new("Qwen3-4B-Instruct-2507-Q4_K_M.gguf","媒体",0,0,"","unsloth/Qwen3-4B-Instruct-2507-GGUF","Qwen3-4B-Instruct-2507-Q4_K_M.gguf",2497281120L,"3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597"){Revision="a06e946bb6b655725eafa393f4a9745d460374c9"};
    static readonly Model ae=new("ae.safetensors","媒体",0,0,"","Comfy-Org/Z-Image-Turbo","ae.safetensors",335304388L,"afc8e28272cd15db3919bacdb6918ce9c1ed22e96cb12c4d5ed0fba823529e38"){Revision="6fc90a3b1b653e935a0d175e260736de25b84df5",Subdir="split_files/vae/"};
    static readonly Model wan=new("wan2.1_t2v_1.3B_fp16.safetensors","媒体",0,0,"","Comfy-Org/Wan-2.1","wan2.1_t2v_1.3B_fp16.safetensors",2838303560L,"be531024cd9018cb5b48c40cfbb6a6191645b1c792eb8bf4f8c1c6e10f924dc5"){Revision="d6258323e18f14c60d37899da97ca555f3118259",Subdir="split_files/diffusion_models/"};
    static readonly Model t5=new("umt5-xxl-encoder-Q4_K_M.gguf","媒体",0,0,"","city96/umt5-xxl-encoder-gguf","umt5-xxl-encoder-Q4_K_M.gguf",3655145312L,"17cf97a5bbbc60a646d6105b832b6f657ce904a8a1ad970e4b59df0c67584a40"){Revision="b535255bee98c2b0a59ea7c0ae2dcd0c6657b3b7"};
    static readonly Model vae=new("wan_2.1_vae.safetensors","媒体",0,0,"","Comfy-Org/Wan-2.1","wan_2.1_vae.safetensors",253815318L,"2fc39d31359a4b0a64f55876d8ff7fa8d780956ae2cb13463b0223e15148976b"){Revision="d6258323e18f14c60d37899da97ca555f3118259",Subdir="split_files/vae/"};
    static readonly Model wan5=new("Wan2.2-TI2V-5B-Q4_K_M.gguf","媒体",0,0,"","QuantStack/Wan2.2-TI2V-5B-GGUF","Wan2.2-TI2V-5B-Q4_K_M.gguf",3433116000L,"95b19697b7f98e65b0a543640e9ca7b4dfec32e2a6e3731e8e10708be52655e2"){Revision="57437632ddd08bdcbd1508c866aa22e126ed51d2"};
    static readonly Model vae5=new("wan2.2_vae.safetensors","媒体",0,0,"","Comfy-Org/Wan-2.2","wan2.2_vae.safetensors",1409400960L,"e40321bd36b9709991dae2530eb4ac303dd168276980d3e9bc4b6e2b75fed156"){Revision="5df3a4a3ed0628002308022198249dbbbd045d09",Subdir="split_files/vae/"};
    static readonly Model wan14=new("wan2.1-t2v-14b-Q4_K_M.gguf","媒体",0,0,"","city96/Wan2.1-T2V-14B-gguf","wan2.1-t2v-14b-Q4_K_M.gguf",10124581504L,"c9a64d612831debbac77af93744d4b5196b840bf65e9f9f5b958d03fc3baddf2"){Revision="511cbce9f475a6ca0269be901d23b125f44f5c0d"};
    public static readonly MediaPack[] All={
        new("SD 1.5","FP16","轻量入门，建议用英文描述主体、风格和光线。",false,16,7,3.3,1.7,4,sd),
        new("SDXL Turbo","FP16","少步数快速出图，建议从 512 像素开始。",false,4,1,8.2,2.3,8,xl),
        new("Z-Image Turbo","Q4_K","支持中文提示词，搭配 Qwen3 文本编码器。",false,8,1,8.5,3.0,10,z,qwen,ae),
        new("Wan 2.1 · 1.3B","FP16","轻量文生视频，先用低分辨率测试动作。",true,20,6,8.5,3,8,wan,t5,vae),
        new("Wan 2.2 · 5B","Q4_K_M","TI2V 的文生视频模式，使用新版视频解码器。",true,20,5,11.5,4,12,wan5,t5,vae5),
        new("Wan 2.1 · 14B","Q4_K_M","大型文生视频模型，建议使用大显存独显。",true,25,6,17.5,6,20,wan14,t5,vae)
    };
    public long Total=>Files.Sum(m=>m.Size);
    public bool Complete(string folder)=>Files.All(m=>Present(m,folder));
    public static bool Present(Model m,string folder){
        var fi=new FileInfo(Path.Combine(folder,m.File));return fi.Exists && fi.Length==m.Size;
    }
    public long Remaining(string folder)=>Files.Sum(m=>{
        if(Present(m,folder))return 0L;
        var part=new FileInfo(Path.Combine(folder,m.File)+".part");
        return part.Exists && part.Length<=m.Size?m.Size-part.Length:m.Size;
    });
    // Budget model: resident weights + workspace scaled by area and temporal latent count.
    public double Estimate(int w,int h,int frames)=>Math.Ceiling(10*(FixedGiB+BufferGiB*w*h/
        (Video?448*256:512*512)*(Video?((frames-1)/4+1)/5.0:1)))/10;
    public (string Label,string Color,string Advice) Assess(Machine hw,string folder,int w,int h,int frames,bool cpu){
        var need=Estimate(w,h,frames);
        bool shared=hw.Shared||cpu;
        double budget=hw.Budget+(shared?0:Math.Max(0,hw.Vram-1)*.75);
        string slow=cpu?"CPU 生成耗时较长。":hw.Shared?"核显与系统共用内存。":"";
        if(hw.Disk<Remaining(folder)/Machine.GiB+.5)return ("空间不足",Red,"请先腾出磁盘空间，或更换模型目录。");
        if(need>hw.Total-hw.Reserve+(shared?0:hw.Vram*.75) || Video && shared && TargetVram>8)
            return ("不推荐",Red,slow+(Video?$"建议至少 {TargetVram} GiB 独显，或改用 1.3B 短片。":"请降低分辨率或选择更小的模型。"));
        if(need>budget)return ("内存紧张",Gold,slow+$"建议再释放 {need-budget:0.0} GiB。"+(Video && shared?"即使内存充足也仅建议试短片。":"请先关闭高占用程序。"));
        if(Video && shared)return ("仅试短片",Gold,slow+"视频计算量大，建议只试 448 × 256、17 帧，等待时间可能很长。");
        if(shared && TargetVram>4 || cpu || !shared && hw.Vram<TargetVram || need>budget*.85)
            return ("可以尝试",Gold,slow+"建议先用最低分辨率，运行时留意内存占用。");
        return ("推荐",Teal,slow+"当前余量充足，可从默认参数开始。");
    }
}

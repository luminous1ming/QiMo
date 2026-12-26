namespace QiMo;

// Only these two exact files bypass GGUF sniffing. Direct verifies their pinned hashes.
static class VoicePack {
    const string Repo="mariolux/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17";
    static Model Piece(string file,long length,string hash)=>new("SenseVoice Small","语音",0,0,
        "离线中英文语音识别",Repo,file,length,hash);
    public static readonly Model[] Files={
        Piece("tokens.txt",315894,"f449eb28dc567533d7fa59be34e2abca8784f771850c78a47fb731a31429a1dc"),
        Piece("model.int8.onnx",239233841,"c71f0ce00bec95b07744e116345e33d8cbbe08cef896382cf907bf4b51a2cd51")
    };
    public static string Folder(Settings s)=>Path.Combine(s.Folder,"voice","sensevoice-20240717");
    public static bool Ready(string dir)=>Files.All(f=>File.Exists(Path.Combine(dir,f.File)) &&
        new FileInfo(Path.Combine(dir,f.File)).Length==f.Size);
    public static async Task Ensure(string dir,Adapter net,IProgress<Transfer> progress,CancellationToken ct) {
        foreach(var spec in Files){
            ct.ThrowIfCancellationRequested();
            string path=Path.Combine(dir,spec.File);
            if(File.Exists(path))await Direct.Verify(spec,path,ct);
            else {
                using var client=new Direct(net);
                await client.Download(spec,dir,progress,ct);
            }
        }
    }
}

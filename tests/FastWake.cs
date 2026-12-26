namespace QiMo;
static partial class Tests {
    static void FastWake(){
        var dir=VoicePack.Folder(Settings.Read());
        using var decoder=new VoiceDecoder();
        decoder.Prepare(dir,CancellationToken.None);
        int missed=0,falseWake=0,wrongAction=0;
        foreach(var suffix in new[]{"","打开微信","打开计算器","点击"}){
            int hits=0,initial=0,commands=0;
            for(int rate=0;rate<=10;rate++){
                var clip=Packet(Utterance("你好栖模"+suffix,rate));
                var first=decoder.Decode(clip.ToArray(),dir,false,CancellationToken.None);
                if(WakePhrase.Split(first,out _))initial++;
                var text=decoder.Decode(clip,dir,false,CancellationToken.None,standby:true);
                Expect(clip.All(b=>b==0),"cleared wake clip");
                if(WakePhrase.Split(text,out string command)){
                    hits++;
                    if(command.TrimEnd('。','！','!','.')==suffix){commands++;continue;}
                    if(command.Length>0)wrongAction++;
                }else missed++;
                Console.WriteLine($"rate {rate}, expected 你好栖模{suffix}, first {first}, final {text}");
            }
            Console.WriteLine($"你好栖模{suffix} first {initial}/11, woke {hits}/11, complete {commands}/11");
        }
        int negatives=0;
        foreach(var phrase in new[]{"你好","你好辛博","你好亲我","你好奇怪","你好期末考试","你好小明","我说你好栖模","不要说你好栖模","打开微信","点击"})
            foreach(int rate in new[]{0,6,8,10}){
                var negative=Packet(Utterance(phrase,rate),allowSilence:true);
                negatives++;
                if(negative==null){Console.WriteLine($"Filtered during segmentation: {phrase} rate {rate}");continue;}
                string text=decoder.Decode(negative,dir,false,CancellationToken.None,standby:true);
                if(!WakePhrase.Split(text,out _))continue;
                falseWake++;
                Console.WriteLine($"Unexpected wake: {phrase} rate {rate} -> {text}");
            }
        Console.WriteLine($"Missed {missed}, wrong commands {wrongAction}, false activations {falseWake}/{negatives}");
        Expect(falseWake==0 && wrongAction==0 && missed==0,"fast wake");
    }
}

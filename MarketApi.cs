using System.Globalization;
using System.Text.RegularExpressions;
namespace QiMo;

record MarketItem(string Id,string Provider,DateTime Created,DateTime Updated,long Downloads,long Likes,double B,string TaskName) {
    public string Author=>Id.Split('/')[0];
    public string Title=>Regex.Replace(Id.Split('/').Last(),@"(?i)(?<=.)[-. _]GGUF$","");
    public static double Scale(string id) {
        var m=Regex.Match(id.Split('/').Last(),@"(?i)(?:^|[-_. ])E?(\d{1,4}(?:[.]\d{1,2})?)([BMT])(?:[-._ ]|$)");
        if(!m.Success || !double.TryParse(m.Groups[1].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var b))return 0;
        return b*(m.Groups[2].Value.ToUpperInvariant() switch {"M"=>.001,"T"=>1000,_=>1});
    }
    public string Date(bool changed) {
        var at=changed?Updated:Created;
        return at==default?"日期未知":at.ToLocalTime().ToString("yyyy-MM-dd")+(changed?" 更新":" 创建");
    }
    public int Tier(Machine h) {
        if(B<=0)return 2;
        double need=B*.64+Math.Max(1.5,B*.18);
        if(need>h.Budget || B*.62>h.Disk)return 3;
        if(need>h.Budget*.75 || h.Shared && B>10)return 1;
        return 0;
    }
    public string ScaleLabel=>B<=0?"待查文件":$"约 {B:0.##}B";
    public double Score(Machine h) {
        double days=Created==default?730:Math.Max(0,(DateTime.UtcNow-Created).TotalDays);
        double tradeoff=B<=0?0:Math.Abs(Math.Log(B/(h.Shared?4.5:8),2));
        double popular=Math.Min(7,Math.Log10(Downloads+1.0));
        double source=Regex.IsMatch(Author,@"(?i)^(unsloth|ggml-org|liquidai|openbmb|nvidia|ibm-granite|nanbeige|qwen|lmstudio-community|google|openai|mistralai|tencent)$")?6:0;
        if(Regex.IsMatch(Id,@"(?i)uncensored|heretic|abliterated|aggressive|dealig[n]|ternary|prism-ml|artemis|dflash"))source-=12;
        return 19*Math.Exp(-days/104)+popular+Math.Log10(1.0+Likes)*1.5+source-Tier(h)*6-tradeoff-(Downloads<5?10:0);
    }
}
record Listings(List<MarketItem> Items,string Next);

static class MarketApi {
    // This is the only system-routed client. Only fixed HTTPS Hub JSON API requests
    // are accepted. There is no file path, arbitrary URL, cookie or redirect support.
    const string Root="https://huggingface.co/api/models";
    static readonly HttpClient hub=new(new SocketsHttpHandler{
        UseProxy=true,UseCookies=false,AllowAutoRedirect=false,MaxResponseDrainSize=0,
        ConnectTimeout=TimeSpan.FromSeconds(9),AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate|DecompressionMethods.Brotli
    }){Timeout=TimeSpan.FromSeconds(18),MaxResponseContentBufferSize=1024*1024};
    public static bool MetadataOnly(Uri u)=>u.IsAbsoluteUri && u.Scheme=="https" && u.Port==443 && u.IdnHost=="huggingface.co" && u.UserInfo=="" && u.Fragment=="" &&
        (u.AbsolutePath=="/api/models" || u.AbsolutePath.StartsWith("/api/models/",StringComparison.Ordinal) && Model.ValidRepo(u.AbsolutePath[12..]));
    static async Task<(JsonDocument doc,string next)> Read(string repo,string query,CancellationToken ct,int depth=0) {
        if(repo!=""&&!Model.ValidRepo(repo))throw new IOException("无效的仓库名。");
        var uri=new Uri(Root+(repo==""?"":"/"+repo)+"?"+query);
        if(!MetadataOnly(uri))throw new IOException("目录接口拒绝访问文件地址。");
        using var req=new HttpRequestMessage(HttpMethod.Get,uri);
        req.Headers.UserAgent.ParseAdd("QiMo/1.8");req.Headers.Accept.ParseAdd("application/json");
        using var resp=await hub.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if(repo!="" && (int)resp.StatusCode is 301 or 302 or 307 or 308 && resp.Headers.Location!=null && depth<2){
            var dest=new Uri(uri,resp.Headers.Location);
            if(MetadataOnly(dest) && dest.AbsolutePath.Equals(uri.AbsolutePath,StringComparison.OrdinalIgnoreCase))
                return await Read(dest.AbsolutePath[12..],query,ct,depth+1).ConfigureAwait(false);
        }
        if(resp.StatusCode!=HttpStatusCode.OK)
            throw new IOException("Hugging Face 目录返回 HTTP "+(int)resp.StatusCode+"，请检查仓库、访问权限或稍后重试。");
        int max=repo==""?512*1024:1024*1024;
        if(resp.Content.Headers.ContentType?.MediaType!="application/json" || resp.Content.Headers.ContentLength>max)
            throw new IOException("目录只接受限量 JSON，已阻止非预期响应。");
        string next="";
        if(resp.Headers.TryGetValues("Link",out var links)){
            var m=Regex.Match(string.Join(",",links),@"[?&]cursor=([^&> ]{1,4096})");
            if(m.Success)next=Uri.UnescapeDataString(m.Groups[1].Value);
        }
        using var stream=await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var data=new MemoryStream();
        var buffer=new byte[16384];
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(12000);
        while(true){
            int n=await stream.ReadAsync(buffer,timeout.Token).ConfigureAwait(false);
            if(n==0)break;
            if(data.Length+n>max)throw new IOException("目录数据超出限制，已中止。");
            data.Write(buffer,0,n);
        }
        return (JsonDocument.Parse(data.ToArray()),next);
    }
    static string Str(JsonElement j,string name)=>j.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.String?v.GetString():"";
    static long Num(JsonElement j,string name)=>j.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.Number && v.TryGetInt64(out long x)?Math.Max(0,x):0;
    static bool Locked(JsonElement j,string name)=>j.TryGetProperty(name,out var v) && (v.ValueKind==JsonValueKind.True || v.ValueKind==JsonValueKind.String&&v.GetString()!="false");
    static DateTime When(JsonElement j,string name)=>DateTime.TryParse(Str(j,name),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out var v)?v:default;
    static MarketItem Parse(JsonElement j,bool scope) {
        string id=Str(j,"id");
        if(!Model.ValidRepo(id) || Locked(j,"gated") || Locked(j,"private") || Locked(j,"disabled"))return null;
        string task=Str(j,"pipeline_tag");
        if(scope && j.TryGetProperty("tasks",out var tasks)&&tasks.ValueKind==JsonValueKind.Array&&tasks.GetArrayLength()>0)task=tasks[0].ToString();
        if(task!="" && task is not ("image-text-to-text" or "text-generation" or "text2text-generation" or "chat" or "conversational" or "any-to-any" or "multimodal-dialogue" or "text-generation-inference" or "question-answering" or "text-generation-chat" or "text-generation-completion"))return null;
        if(Regex.IsMatch(id,@"(?i)(embedding|embed-|rerank|whisper|stable-diffusion|img2img|[-_.]tts[-_.]|mmproj|dflash|[-_.]mtp[-_.]|-draft-|lora-gguf|flux[.-]|[-_.]asr[-_.]|-diffusion-|MiniMax-H3|VoxCPM|stable.audio|wan[-_.]?2[._][12]|z[-_]image|umt5-xxl|sdxl[-_])"))return null;
        double scale=MarketItem.Scale(id);
        if(scale==0 && scope && Num(j,"params")>1000000000)scale=Math.Round(Num(j,"params")/1e9,2);
        return new(id,scope?"MS":"HF",When(j,scope?"created_at":"createdAt"),When(j,scope?"last_modified":"lastModified"),Num(j,"downloads"),Num(j,"likes"),scale,task);
    }
    public static async Task<Listings> Search(string text,string sort,string provider,string cursor,Adapter a,CancellationToken ct) {
        text=text.Trim();
        if(text.Length>160)throw new IOException("搜索词过长。");
        if(provider=="MS"){
            using var d=new Direct(a);
            int page=int.TryParse(cursor,out int p)?p:1;
            using var doc=await d.SearchScope(text,sort,page,ct).ConfigureAwait(false);
            var data=doc.RootElement.GetProperty("data");
            var items=data.GetProperty("models").EnumerateArray().Select(j=>Parse(j,true)).Where(x=>x!=null).ToList();
            return new(items,Num(data,"total_count")>page*50?(page+1).ToString():"");
        }
        string order=sort switch{"最新上架"=>"createdAt","最近更新"=>"lastModified","下载最多"=>"downloads",_=>"trendingScore"};
        int limit=sort=="为我推荐" && text==""?240:80;
        var args="filter=gguf&limit="+limit+"&sort="+order+"&direction=-1&expand[]=createdAt&expand[]=lastModified&expand[]=downloads&expand[]=likes&expand[]=gated&expand[]=pipeline_tag";
        if(text!="")args+="&search="+Uri.EscapeDataString(text);
        if(cursor!="")args+="&cursor="+Uri.EscapeDataString(cursor);
        var result=await Read("",args,ct).ConfigureAwait(false);
        using var list=result.doc;
        return new(list.RootElement.EnumerateArray().Select(j=>Parse(j,false)).Where(x=>x!=null).ToList(),result.next);
    }
    public static List<Model> Rank(IEnumerable<Model> models)=>models
        .OrderBy(m=>m.Quant switch {"Q4_K_M"=>0,"UD-Q4_K_M"=>1,"UD-Q4_K_XL"=>2,"Q4_K_S"=>3,"Q4_0"=>4,_=>5})
        .ThenBy(m=>m.Size).DistinctBy(m=>m.File,StringComparer.OrdinalIgnoreCase).Take(100).ToList();
    public static async Task<List<Model>> HuggingFiles(string repo,CancellationToken ct) {
        var r=await Read(repo,"blobs=true",ct).ConfigureAwait(false);
        using var doc=r.doc;
        var j=doc.RootElement;
        if(!Str(j,"id").Equals(repo,StringComparison.OrdinalIgnoreCase)||Locked(j,"gated")||Locked(j,"private")||Locked(j,"disabled"))
            throw new IOException("仅支持公开、免登录且未受限的仓库。");
        repo=Str(j,"id");
        var rev=Str(j,"sha");var files=new List<Model>();
        foreach(var file in j.GetProperty("siblings").EnumerateArray()){
            if(!file.TryGetProperty("lfs",out var lfs)||lfs.ValueKind!=JsonValueKind.Object)continue;
            var m=Model.FromRepo(repo,Str(file,"rfilename"),Num(lfs,"size"),Str(lfs,"sha256"),"HF",rev);
            if(m!=null)files.Add(m);
        }
        if(files.Count==0)throw new IOException("未发现带 SHA-256 的单文件 GGUF 主模型。分卷、辅助组件与其他格式已过滤。");
        return Rank(files);
    }
    public static Model Twin(Model hf,IEnumerable<Model> magic)=>magic.FirstOrDefault(x=>x.Via=="MS" && hf.Same(x) && x.File.Equals(hf.File,StringComparison.OrdinalIgnoreCase));
    public static (string repo,string provider) Address(string text,string provider){
        var s=text.Trim().TrimEnd('/');
        if(Model.ValidRepo(s))return (s,provider);
        if(!s.Contains("://"))return ("",provider);
        if(Uri.TryCreate(s,UriKind.Absolute,out var u) && u.Scheme=="https" && u.Port==443 && u.UserInfo==""){
            var parts=u.AbsolutePath.Trim('/').Split('/');
            if(u.IdnHost is "huggingface.co" or "www.huggingface.co" && parts.Length>=2 && Model.ValidRepo(parts[0]+"/"+parts[1]))
                return (parts[0]+"/"+parts[1],"HF");
            if(u.IdnHost is "modelscope.cn" or "www.modelscope.cn" && parts.Length>=3 && parts[0]=="models" && Model.ValidRepo(parts[1]+"/"+parts[2]))
                return (parts[1]+"/"+parts[2],"MS");
        }
        throw new IOException("只接受 Hugging Face 或魔搭模型主页，也可以直接输入作者/仓库名。");
    }
}

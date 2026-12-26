global using System;
global using System.IO;
global using System.Collections.Generic;
global using System.Linq;
global using System.Diagnostics;
global using System.Net;
global using System.Net.Http;
global using System.Net.Sockets;
global using System.Net.NetworkInformation;
global using System.Text;
global using System.Text.Json;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Security.Cryptography;
global using Microsoft.Win32;
using System.Net.Http.Headers;
namespace QiMo;

record Adapter(string Id, string Name, string Description, int Index, IPAddress IP) {
    public static Adapter[] Detect() {
        var hardware = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
        foreach (string key in root.GetSubKeyNames().Where(k => int.TryParse(k,out _))) {
            try {
                using var r = root.OpenSubKey(key);
                var id = r?.GetValue("NetCfgInstanceId") as string;
                var device = r?.GetValue("ComponentId") as string ?? "";
                if (id!=null && (Convert.ToInt32(r.GetValue("Characteristics",0))&4)!=0 &&
                   (device.StartsWith("PCI\\",StringComparison.OrdinalIgnoreCase) || device.StartsWith("USB\\",StringComparison.OrdinalIgnoreCase)))
                    hardware.Add(id);
            } catch {}
        }
        var all=new List<Adapter>();
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces()) {
            if(!hardware.Contains(n.Id) || n.OperationalStatus!=OperationalStatus.Up ||
               !(n.NetworkInterfaceType==NetworkInterfaceType.Ethernet || n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)) continue;
            try {
                var x=n.GetIPProperties();
                if(!x.GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork)) continue;
                var ip=x.UnicastAddresses.FirstOrDefault(a=>a.Address.AddressFamily==AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))?.Address;
                if(ip!=null) all.Add(new(n.Id,n.Name,n.Description,x.GetIPv4Properties().Index,ip));
            } catch {}
        }
        return all.ToArray();
    }
    public static bool Tunnel()=>NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.OperationalStatus==OperationalStatus.Up &&
        (n.Description.Contains("Tunnel",StringComparison.OrdinalIgnoreCase) || n.Name.Equals("Meta",StringComparison.OrdinalIgnoreCase) || n.Description.Contains("Wintun",StringComparison.OrdinalIgnoreCase)));
}

record Transfer(long Done, long Size, double Speed, string Stage);
sealed class NetworkMeter {
    readonly Dictionary<string,(string name,long value)> start=new();
    public NetworkMeter(Adapter card) {
        try{
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces())
                if(n.OperationalStatus==OperationalStatus.Up && (n.Id==card.Id || n.Name=="Meta" || n.Description.Contains("Tunnel",StringComparison.OrdinalIgnoreCase)))
                    start[n.Id]=(n.Name,n.GetIPv4Statistics().BytesReceived);
        }catch{}
    }
    public string Read() {
        try{
            var result=new List<string>();
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()) {
                if(!start.TryGetValue(n.Id,out var s))continue;
                var change=n.GetIPv4Statistics().BytesReceived-s.value;
                if(change>=0)result.Add(s.name+"  +"+(change>=1000000000?$"{change/1e9:0.00} GB":$"{change/1e6:0.00} MB"));
            }
            return result.Count>0?"同期全机接收量    "+string.Join("      ",result)+"\n含其他程序的流量，仅供核对。实际计费请以服务商记录为准。":"";
        }catch{return "";}
    }
}
sealed class Direct : IDisposable {
    public readonly Adapter Card;
    readonly HttpClient dns, files;
    public string Endpoint {get;private set;}="";
    public readonly List<string> Trace=new();
    public Direct(Adapter a) {
        Card=a ?? throw new IOException("没有可用的物理网卡。请连接 Wi-Fi 或网线，再刷新检测。");
        dns=Client(true); files=Client(false);
    }
    HttpClient Client(bool resolve) => new(new SocketsHttpHandler {
        UseProxy=false, AllowAutoRedirect=false, UseCookies=false,
        ConnectTimeout=TimeSpan.FromSeconds(13),MaxResponseDrainSize=0,
        PooledConnectionLifetime=resolve?TimeSpan.FromMinutes(1):TimeSpan.Zero,
        ConnectCallback=(c,ct)=>Connect(c.DnsEndPoint,resolve,ct)
    }) {Timeout=TimeSpan.FromSeconds(40),MaxResponseContentBufferSize=resolve?65536:4*1024*1024};
    void Check() {
        if(!Adapter.Detect().Contains(Card)) throw new IOException("物理网卡或地址已改变，已停止。请刷新后续传。");
    }
    public static bool IsPublic(IPAddress ip) {
        if(ip.AddressFamily!=AddressFamily.InterNetwork) return false;
        var b=ip.GetAddressBytes(); var a=b[0]; var d=b[1];
        return a>0 && a<224 && a!=10 && a!=127 && !(a==100 && d>=64 && d<=127)
            && !(a==169 && d==254) && !(a==172 && d>=16 && d<=31)
            && !(a==192 && (d==168 || d==0)) && !(a==198 && (d==18 || d==19 || d==51 && b[2]==100))
            && !(a==203 && d==0 && b[2]==113);
    }
    static bool HostIs(string host,string root)=>host==root || host.EndsWith("."+root,StringComparison.OrdinalIgnoreCase);
    static bool HfHost(string h)=>h=="huggingface.co" || h=="cdn-lfs.huggingface.co" || HostIs(h,"hf.co");
    public static bool Allowed(Uri u,string route=null) {
        if(u.Scheme!="https" || u.Port!=443 || u.UserInfo!="" || u.HostNameType!=UriHostNameType.Dns)return false;
        string h=u.IdnHost;
        return route switch {
            "MS"=>HostIs(h,"modelscope.cn"),
            "HF"=>HfHost(h),
            "Mirror"=>HfHost(h)||h=="hf-mirror.com",
            null=>HostIs(h,"modelscope.cn")||HfHost(h)||h=="hf-mirror.com",
            _=>false
        };
    }
    public async Task<JsonDocument> SearchScope(string query,string sort,int page,CancellationToken ct) {
        Check();
        string order=sort=="最近更新"?"last_modified":"downloads";
        string url="https://modelscope.cn/openapi/v1/models?filter.library=gguf&sort="+order+"&page_size=50&page_number="+Math.Max(1,page)+"&search="+Uri.EscapeDataString(query);
        using var res=await files.GetAsync(url,ct).ConfigureAwait(false);
        if(res.StatusCode!=HttpStatusCode.OK)throw new IOException("魔搭搜索返回 HTTP "+(int)res.StatusCode+"。");
        return JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
    }
    public async Task<List<Model>> Repository(string input,CancellationToken ct) {
        string repo=Model.RepoName(input);
        Check();
        var url="https://modelscope.cn/api/v1/models/"+repo+"/repo/files?Revision=master&Recursive=true";
        using var r=await files.GetAsync(url,ct).ConfigureAwait(false);
        if(r.StatusCode!=HttpStatusCode.OK)throw new IOException("无法读取该公开仓库，请核对名称。HTTP "+(int)r.StatusCode);
        using var json=JsonDocument.Parse(await r.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        if(!json.RootElement.TryGetProperty("Data",out var data)||data.ValueKind!=JsonValueKind.Object || !data.TryGetProperty("Files",out var arr)||arr.ValueKind!=JsonValueKind.Array)
            throw new IOException("没找到仓库文件，请核对作者和仓库名称。");
        var list=new List<Model>();
        foreach(var ent in arr.EnumerateArray()){
            if(!ent.TryGetProperty("Path",out var path) || !ent.TryGetProperty("Size",out var size) || !ent.TryGetProperty("Sha256",out var hash)
                || path.ValueKind!=JsonValueKind.String || hash.ValueKind!=JsonValueKind.String || !size.TryGetInt64(out long bytes))continue;
            var candidate=Model.FromRepo(repo,path.GetString(),bytes,hash.GetString());
            if(candidate!=null)list.Add(candidate);
        }
        if(list.Count==0)throw new IOException("未找到带 SHA-256 的单文件 GGUF 主模型。已排除分卷和常见辅助文件。");
        return MarketApi.Rank(list);
    }
    async Task<IPAddress[]> Resolve(string host,CancellationToken ct) {
        using var res=await dns.GetAsync("https://dns.alidns.com/resolve?name="+Uri.EscapeDataString(host)+"&type=A",ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        using var data=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        if(data.RootElement.TryGetProperty("Answer",out var arr)){
            var ips=arr.EnumerateArray().Where(e=>e.GetProperty("type").GetInt32()==1)
                .Select(e=>IPAddress.Parse(e.GetProperty("data").GetString())).Where(IsPublic).Distinct().Take(4).ToArray();
            if(ips.Length!=0)return ips;
        }
        throw new IOException("直连 DNS 没有返回有效的公网 IPv4 地址。");
    }
    async ValueTask<Stream> Connect(DnsEndPoint ep,bool resolving,CancellationToken ct) {
        Check();
        if(ep.Port!=443 || (resolving ? ep.Host!="dns.alidns.com" : !Allowed(new Uri("https://"+ep.Host)))) throw new IOException("已阻止非预期下载地址。");
        var ips=resolving ? new[]{IPAddress.Parse("223.5.5.5"),IPAddress.Parse("223.6.6.6")} : await Resolve(ep.Host,ct).ConfigureAwait(false);
        Exception last=null;
        foreach(var ip in ips) {
            ct.ThrowIfCancellationRequested();
            var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            try {
                // IP_UNICAST_IF takes an interface index in network byte order on Windows.
                s.SetSocketOption(SocketOptionLevel.IP,(SocketOptionName)31,IPAddress.HostToNetworkOrder(Card.Index));
                s.Bind(new IPEndPoint(Card.IP,0));
                using var lim=CancellationTokenSource.CreateLinkedTokenSource(ct);
                lim.CancelAfter(6000);
                await s.ConnectAsync(new IPEndPoint(ip,443),lim.Token).ConfigureAwait(false);
                int iface=(int)s.GetSocketOption(SocketOptionLevel.IP,(SocketOptionName)31);
                if((iface!=Card.Index && IPAddress.NetworkToHostOrder(iface)!=Card.Index) ||
                   !((IPEndPoint)s.LocalEndPoint).Address.Equals(Card.IP) || !((IPEndPoint)s.RemoteEndPoint).Address.Equals(ip))
                    throw new IOException("网卡绑定校验失败。");
                var line=$"{Card.Name} #{Card.Index} · {Card.IP} → {ep.Host} ({ip})";
                Trace.Add(line); if(!resolving)Endpoint=line;
                return new NetworkStream(s,true);
            } catch(Exception e) {last=e;s.Dispose();}
        }
        ct.ThrowIfCancellationRequested();
        throw new IOException("无法通过所选物理网卡连接 "+ep.Host+"。未切换到代理。",last);
    }
    async Task<HttpResponseMessage> Open(Model m,long offset,long? end,CancellationToken ct) {
        Uri uri=new Uri(m.Url);
        for(int i=0;i<6;i++) {
            Check();
            if(!Allowed(uri,m.Via))throw new IOException("跳转超出所选来源的 HTTPS 域名范围，已阻止。");
            using var req=new HttpRequestMessage(HttpMethod.Get,uri);
            req.Headers.UserAgent.ParseAdd("QiMo/1.2");
            req.Headers.Range=new RangeHeaderValue(offset,end);
            req.Headers.AcceptEncoding.ParseAdd("identity");
            var r=await files.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
            try {
                if((int)r.StatusCode>=300 && (int)r.StatusCode<400 && r.Headers.Location!=null) {
                    uri=new Uri(uri,r.Headers.Location);r.Dispose();continue;
                }
                if(!r.IsSuccessStatusCode)throw new IOException(m.Source+" 返回 HTTP "+(int)r.StatusCode+"，请稍后重试。");
                var cr=r.Content.Headers.ContentRange;
                if(r.StatusCode==HttpStatusCode.PartialContent) {
                    if(cr==null || cr.Unit!="bytes" || cr.Length!=m.Size || cr.From!=offset || cr.To!=(end??(m.Size-1)))
                        throw new IOException("文件长度或续传位置与目录不符，已中止。");
                } else if(r.StatusCode!=HttpStatusCode.OK || offset!=0 || end.HasValue ||
                    (r.Content.Headers.ContentLength!=m.Size && !(VoicePack.Files.Contains(m) && r.Content.Headers.ContentLength==null)))
                    throw new IOException("服务器不支持本次分段请求，已停止以避免重复下载。");
                if(r.Content.Headers.ContentLength is long len && len!=(end??(m.Size-1))-offset+1)
                    throw new IOException("响应大小异常，已停止。");
                return r;
            } catch {r.Dispose();throw;}
        }
        throw new IOException("重定向次数过多，已停止。");
    }
    public async Task<string> Probe(Model m,CancellationToken ct) {
        using var r=await Open(m,0,4095,ct).ConfigureAwait(false);
        using var stream=await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buf=new byte[4096];
        using var lim=CancellationTokenSource.CreateLinkedTokenSource(ct);lim.CancelAfter(15000);
        await stream.ReadExactlyAsync(buf,lim.Token).ConfigureAwait(false);
        if(m.File.EndsWith(".safetensors",StringComparison.OrdinalIgnoreCase)){
            long header=BitConverter.ToInt64(buf);
            if(header<2 || header>100000000 || header>m.Size-8 || buf[8]!=123)
                throw new IOException("不是有效的 Safetensors 权重文件，下载已停止。");
            Check();return "Safetensors";
        }
        if(Encoding.ASCII.GetString(buf,0,4)!="GGUF" || BitConverter.ToUInt32(buf,4) is not (2 or 3))throw new IOException("未返回受支持的 GGUF 文件。");
        Check();
        int p=Encoding.ASCII.GetString(buf).IndexOf("general.architecture",StringComparison.Ordinal);
        if(p>=0 && p+100<buf.Length && BitConverter.ToUInt32(buf,p+20)==8) {
            long length=BitConverter.ToInt64(buf,p+24);
            if(length>0 && length<=60) {
                string arch=Encoding.ASCII.GetString(buf,p+32,(int)length);
                if(System.Text.RegularExpressions.Regex.IsMatch(arch,@"\A[A-Za-z0-9_.-]+\z"))return arch;
            }
        }
        return "";
    }
    public static async Task Verify(Model m,string path,CancellationToken ct) {
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,262144,true);
        if (f.Length!=m.Size || !Convert.ToHexString(await SHA256.HashDataAsync(f,ct).ConfigureAwait(false)).Equals(m.Hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 校验不匹配。");
    }
    public async Task Download(Model m,string folder,IProgress<Transfer> progress,CancellationToken ct) {
        var path=Path.Combine(folder,m.File);var part=path+".part";
        if(File.Exists(path))throw new IOException("已存在同名文件，未覆盖。");
        Directory.CreateDirectory(folder);
        if(File.Exists(part) && new FileInfo(part).Length>m.Size)throw new IOException("临时文件过大，请先移走 "+part);
        long off=File.Exists(part)?new FileInfo(part).Length:0;
        if(new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace < (m.Size-off)+536870912L)throw new IOException("磁盘空间不足，请更换目录。");
        progress?.Report(new(off,m.Size,0,"验证直连"));
        if(off<m.Size) {
            // The pinned ASR vocabulary may be served as a single, unframed HTTPS response.
            if(!VoicePack.Files.Contains(m))await Probe(m,ct).ConfigureAwait(false);
            using var r=await Open(m,off,null,ct).ConfigureAwait(false);
            using var input=await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var output=new FileStream(part,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read,262144,true);
            if(output.Length!=off)throw new IOException("临时文件已改变，请重试。");
            output.Position=off;
            var b=new byte[262144];long total=off,prev=off;
            var watch=Stopwatch.StartNew();var check=Stopwatch.StartNew();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            while(total<m.Size) {
                timeout.CancelAfter(30000);
                int n=await input.ReadAsync(b.AsMemory(0,(int)Math.Min(b.Length,m.Size-total)),timeout.Token).ConfigureAwait(false);
                if(n==0)throw new IOException("下载中断，已保存进度，可继续。");
                if(total==0 && n>=4 && m.File.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase) && Encoding.ASCII.GetString(b,0,4)!="GGUF")throw new IOException("GGUF 文件头错误。");
                await output.WriteAsync(b.AsMemory(0,n),ct).ConfigureAwait(false);total+=n;
                if(watch.ElapsedMilliseconds>500){
                    progress?.Report(new(total,m.Size,(total-prev)/watch.Elapsed.TotalSeconds,"正在直连下载"));
                    watch.Restart();prev=total;
                }
                if(check.ElapsedMilliseconds>3000){ Check();check.Restart(); }
            }
            if(r.Content.Headers.ContentLength==null && await input.ReadAsync(b.AsMemory(0,1),timeout.Token)!=0)
                throw new IOException("响应超出文件的预期长度。");
            await output.FlushAsync(ct).ConfigureAwait(false);
        }
        progress?.Report(new(m.Size,m.Size,0,"正在校验 SHA-256"));
        try{ await Verify(m,part,ct).ConfigureAwait(false); }
        catch(InvalidDataException){ File.Move(part,part+".invalid-"+DateTime.Now.Ticks); throw new IOException("SHA-256 不符，已隔离本次文件，请重新下载。"); }
        ct.ThrowIfCancellationRequested();File.Move(part,path);
    }
    public void Dispose(){files.Dispose();dns.Dispose();}
}

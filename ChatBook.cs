namespace QiMo;

sealed class Session {
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Name {get;set;}="";
    public string ModelFile {get;set;}="";
    public DateTime Updated {get;set;}
    public List<LineItem> Messages {get;set;}=new();
    public string Title()=>Name.Length>0?Name:Messages.FirstOrDefault()?.Body.ReplaceLineEndings(" ").Trim() is string s?
        (s.Length>32?s[..32]+"…":s):"新对话";
    public bool Matches(string query)=>Title().Contains(query,StringComparison.OrdinalIgnoreCase) ||
        Messages.Any(m=>m.Body.Contains(query,StringComparison.OrdinalIgnoreCase)||m.Model.Contains(query,StringComparison.OrdinalIgnoreCase));
    public List<Turn> Context(string question) {
        var messages=new List<Turn>();
        for(int i=0;i+1<Messages.Count;i++){
            var user=Messages[i];var bot=Messages[i+1];
            if(user.Role!="user" || bot.Role!="assistant" || bot.Interrupted)continue;
            messages.Add(new("user",user.Body));messages.Add(new("assistant",bot.Body));
        }
        return messages.TakeLast(12).Append(new Turn("user",question)).ToList();
    }
}
record LineItem(string Role,string Body,string Model="",bool Interrupted=false);

// One encrypted file per conversation. Never expose text in filenames, logs or the settings index.
sealed class ChatBook {
    readonly string dir;
    public List<Session> Items {get;}=new();
    public string Warning {get;private set;}="";
    public ChatBook(string folder){dir=folder;}
    string FileFor(Guid id)=>Path.Combine(dir,id.ToString("N")+".qchat");
    public void Load(){
        Items.Clear();Warning="";
        if(!Directory.Exists(dir))return;
        try{
            foreach(string path in Directory.EnumerateFiles(dir,"*.qchat")){
                try{
                    if(new FileInfo(path).Length>64*1024*1024)throw new InvalidDataException();
                    var data=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                    Session item;
                    try{item=JsonSerializer.Deserialize<Session>(data);}
                    finally{CryptographicOperations.ZeroMemory(data);}
                    if(item==null || item.Name==null || item.ModelFile==null || item.Messages==null ||
                        item.Messages.Any(m=>m==null || m.Body==null || m.Model==null || m.Role is not ("user" or "assistant")) ||
                        !string.Equals(path,FileFor(item.Id),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                    Items.Add(item);
                }catch{Warning="部分记录无法解密或已损坏，原文件已保留。";}
            }
            Items.Sort((a,b)=>b.Updated.CompareTo(a.Updated));
        }catch{Warning="无法读取本机记录目录。";}
    }
    public void Save(Session item){
        if(item.Messages.Count==0)return;
        item.Updated=DateTime.UtcNow;
        Items.RemoveAll(x=>x.Id==item.Id);Items.Insert(0,item);
        Directory.CreateDirectory(dir);
        var path=FileFor(item.Id);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        byte[] plain=JsonSerializer.SerializeToUtf8Bytes(item);
        try{
            if(plain.Length>60*1024*1024)throw new IOException("本会话过长，请新建对话。");
            var encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(encrypted);file.Flush(true);
            }
            File.Move(temp,path,true);
        }finally{
            CryptographicOperations.ZeroMemory(plain);
            if(File.Exists(temp))File.Delete(temp);
        }
    }
    public void Delete(Session item){
        File.Delete(FileFor(item.Id));
        Items.RemoveAll(x=>x.Id==item.Id);
    }
}

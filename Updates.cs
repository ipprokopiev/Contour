using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

sealed record Release(string Version,string Sha256,long Size,string Signature){
    const string Root="https://github.com/ipprokopiev/Contour/releases/";
    const string PublicKey="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjStj6xOoVOMgosQjZh3QGo1YVvQTh3bf5hEnMOlXqp6z8dT5QRKvhYLus/gSYxp1Qpcagwpe7AYu8H/nIZ33SA==";
    static readonly HttpClient client=new(){Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=16384};
    public static readonly Version Current=new(typeof(Contour).Assembly.GetName().Version.ToString(3));
    public Version Number=>System.Version.Parse(Version);
    public static Release Parse(byte[] bytes){
        var r=JsonSerializer.Deserialize<Release>(bytes)??throw new InvalidDataException();
        if(!System.Version.TryParse(r.Version,out var v)||v.Build<0||v.ToString(3)!=r.Version||
           r.Size is <1024 or >150_000_000||r.Sha256?.Length!=64||string.IsNullOrEmpty(r.Signature))
            throw new InvalidDataException();
        using var key=ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey),out _);
        var payload=Encoding.UTF8.GetBytes(FormattableString.Invariant($"Contour-win-x64\n{r.Version}\n{r.Sha256}\n{r.Size}"));
        if(!key.VerifyData(payload,Convert.FromBase64String(r.Signature),HashAlgorithmName.SHA256))
            throw new InvalidDataException("Невалиден подпис.");
        return r;
    }
    public static async Task<Release> Latest(){
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        return Parse(await client.GetByteArrayAsync(Root+"latest/download/Contour.json",limit.Token));
    }
    public void Verify(string path){
        using var stream=File.OpenRead(path);
        if(stream.Length!=Size||Convert.ToHexString(SHA256.HashData(stream))!=Sha256)
            throw new InvalidDataException("Невалиден файл.");
        var info=FileVersionInfo.GetVersionInfo(path);
        if(new System.Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)!=Number)
            throw new InvalidDataException("Версията не съвпада.");
    }
    public async Task Download(string path){
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var response=await client.GetAsync(Root+$"download/v{Version}/Contour.exe",HttpCompletionOption.ResponseHeadersRead,limit.Token);
        response.EnsureSuccessStatusCode();
        using var source=await response.Content.ReadAsStreamAsync(limit.Token);
        await using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)){
            var buffer=new byte[81920];
            int n;
            while((n=await source.ReadAsync(buffer,limit.Token))>0){
                if(file.Length+n>Size)throw new InvalidDataException();
                await file.WriteAsync(buffer.AsMemory(0,n),limit.Token);
            }
        }
        Verify(path);
    }
}

partial class Contour {
    SoftButton updateButton;
    Label updateLabel;
    string updateMessage="Автоматична проверка при старт";
    bool checking;
    Release available;
    void AddUpdateControls(Panel bar,Control load){
        updateLabel=Caption("",300,40);
        updateLabel.TextAlign=ContentAlignment.MiddleRight;
        updateLabel.AutoEllipsis=true;
        updateButton=ActionButton("Провери за обновления","\uE72C",220,()=>_=CheckRelease(false),false,false);
        bar.Controls.AddRange([updateLabel,updateButton]);
        void Place(){
            updateButton.Location=new(load.Left-updateButton.Width-8,11);
            updateLabel.Bounds=new Rectangle(164,11,Math.Max(1,updateButton.Left-178),40);
        }
        bar.Resize+=(_,_)=>Place();
        Place();RefreshUpdate();
    }
    void RefreshUpdate(){
        if(updateButton==null||updateButton.IsDisposed)return;
        updateLabel.Text=$"v{Release.Current}    ·    {updateMessage}";
        updateButton.Text=checking?"Моля, изчакайте…":available!=null?$"Обнови до {available.Version}":"Провери за обновления";
        updateButton.Enabled=!checking;
        updateButton.Chosen=available!=null&&!checking;
        help.SetToolTip(updateLabel,updateLabel.Text);
        help.SetToolTip(updateButton,available==null?"Проверка за нова версия в GitHub":"Инсталиране и рестартиране със запазване на скицата");
    }
    async Task CheckRelease(bool automatic){
        if(checking||IsDisposed)return;
        checking=true;
        string staged=null;
        try{
            if(available==null){
                updateMessage="Проверка в GitHub…";RefreshUpdate();
                var latest=await Release.Latest();
                if(latest.Number<=Release.Current){updateMessage="Имате последната версия";return;}
                available=latest;
                updateMessage="Има нова версия";
                if(!automatic||started)return;
            }
            if(!home.Visible||!Enabled||IsDisposed)return;
            if(!Path.GetFileName(Environment.ProcessPath).Equals("Contour.exe",StringComparison.OrdinalIgnoreCase)){
                updateMessage="Файлът трябва да е Contour.exe";return;
            }
            updateMessage=$"Изтегляне на v{available.Version}…";RefreshUpdate();
            staged=Path.Combine(AppContext.BaseDirectory,$"Contour-{Guid.NewGuid():N}.update.exe");
            await available.Download(staged);
            // Opening a drawing or a modal dialog takes precedence over a restart.
            if(IsDisposed||!home.Visible||!Enabled||automatic&&started){
                updateMessage="Има нова версия";return;
            }
            updateMessage="Рестартиране…";RefreshUpdate();
            if(!await InstallUpdate(staged,automatic))updateMessage="Обновяването е отложено";
        }catch(Exception e){
            updateMessage=e switch{
                HttpRequestException or TaskCanceledException=>"Няма връзка с GitHub",
                UnauthorizedAccessException=>"Няма достъп за запис в папката",
                InvalidDataException or CryptographicException or JsonException or FormatException=>"Невалидно обновление",
                _=>"Неуспешно обновяване"
            };
            available=null;
        }finally{
            if(staged!=null&&!IsDisposed)RemoveStage(staged);
            checking=false;
            if(!IsDisposed)RefreshUpdate();
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Only a version number is cached. Installation always fetches fresh metadata from the fixed repository.
internal static class Updates {
    internal const string Repository="https://github.com/Akulaepta13/Krusofiya-ScreenPick";
    // Repository and asset IDs survive a rename. Never follow a repository redirect.
    const string Releases="https://api.github.com/repositories/1508581719/releases/";
    internal static readonly Version Current=new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

    [DataContract] sealed class Release {
        [DataMember(IsRequired=true)] public string tag_name {get;set;}
        [DataMember(IsRequired=true)] public bool draft {get;set;}
        [DataMember(IsRequired=true)] public bool prerelease {get;set;}
        [DataMember(IsRequired=true)] public Asset[] assets {get;set;}
    }
    [DataContract] sealed class Asset {
        [DataMember] public string name {get;set;}
        [DataMember] public string state {get;set;}
        [DataMember] public string digest {get;set;}
        [DataMember] public long id {get;set;}
        [DataMember] public long size {get;set;}
    }
    internal sealed class Package {
        internal Version Version;
        internal string Hash;
        internal long Size,AssetId;
        internal string Name {get{return "Krusofiya-ScreenPick-"+Version+"-x64-Setup.exe";}}
        internal string Url {get{return Releases+"assets/"+AssetId;}}
    }
    internal static Version ParseVersion(string value){
        Version number;
        return Version.TryParse(value,out number) && number.Build>=0 && number.Revision<0 &&
            number.ToString()==value?number:null;
    }
    internal static Package Parse(Stream json){
        var release=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
        if(release==null || release.draft || release.prerelease || string.IsNullOrEmpty(release.tag_name) ||
            release.tag_name[0]!='v' || release.assets==null)throw new InvalidDataException();
        var file=new Package{Version=ParseVersion(release.tag_name.Substring(1))};
        if(file.Version==null)throw new InvalidDataException();
        foreach(var a in release.assets){
            if(a==null || a.name!=file.Name)continue;
            if(file.Hash!=null || a.id<=0 || a.state!="uploaded" || a.size<=0 || a.size>64*1024*1024 ||
                a.digest==null || a.digest.Length!=71 || !a.digest.StartsWith("sha256:",StringComparison.Ordinal))
                throw new InvalidDataException();
            file.Hash=a.digest.Substring(7);
            foreach(char c in file.Hash)if(!Uri.IsHexDigit(c))throw new InvalidDataException();
            file.Size=a.size;file.AssetId=a.id;
        }
        if(file.Hash==null)throw new InvalidDataException();
        return file;
    }
    internal static bool AssetHost(Uri address){
        return address!=null && address.IsAbsoluteUri && address.Scheme=="https" && address.IsDefaultPort &&
            address.UserInfo.Length==0 && address.Host=="release-assets.githubusercontent.com";
    }
    static void Fetch(string url,Stream output,long limit,bool download){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var address=new Uri(url);
        var clock=Stopwatch.StartNew();
        for(int hop=0;hop<2;hop++){
            var request=(HttpWebRequest)WebRequest.Create(address);
            request.UserAgent="Krusofiya-ScreenPick/"+Current;
            request.AllowAutoRedirect=false;
            if(hop==0 && download)request.Accept="application/octet-stream";
            request.Timeout=request.ReadWriteTimeout=12000;
            request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(download && hop==0 && response.StatusCode==HttpStatusCode.Found){
                    if(!Uri.TryCreate(response.Headers["Location"],UriKind.Absolute,out address) || !AssetHost(address))
                        throw new InvalidDataException();
                    continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)throw new InvalidDataException();
                using(var body=response.GetResponseStream()){
                    var buf=new byte[65536];
                    int count;
                    while((count=body.Read(buf,0,buf.Length))>0){
                        if(count>limit)throw new InvalidDataException();
                        if(clock.Elapsed.TotalSeconds>45)throw new TimeoutException();
                        output.Write(buf,0,count);limit-=count;
                    }
                }
                return;
            }
        }
        throw new InvalidDataException();
    }
    internal static Package LatestPackage(){
        using(var json=new MemoryStream()){
            Fetch(Releases+"latest",json,1024*1024,false);
            json.Position=0;
            return Parse(json);
        }
    }

    internal static Version Pending(string cache){
        try{
            if(new FileInfo(cache).Length>40)return null;
            var version=ParseVersion(File.ReadAllText(cache));
            return version!=null && version>Current?version:null;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    internal static void Remember(string cache,Version version){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            File.WriteAllText(cache,version.ToString());
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static bool Due(string profile,string cache){
        if(!File.Exists(profile))return false;
        var flags=File.ReadAllLines(profile);
        if(Array.IndexOf(flags,"guide=1")<0 || Array.IndexOf(flags,"updates=0")>=0)return false;
        var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(cache);
        return age.TotalHours>=24 || age.TotalHours<0;
    }
    internal static void CheckInBackground(string profile,string cache){
        try{
            if(!Due(profile,cache))return;
            var previous=Path.Combine(Path.GetDirectoryName(cache),"Updates",new Package{Version=Current}.Name);
            try{File.Delete(previous);}catch(IOException){}catch(UnauthorizedAccessException){}
            var file=LatestPackage();
            if(Due(profile,cache))Remember(cache,file.Version);
        }catch(Exception){ /* Network failure leaves the last successful check intact. */ }
    }

    internal static bool Matches(Stream source,Package file){
        if(source.Length!=file.Size)return false;
        using(var sha=SHA256.Create())
            return string.Equals(BitConverter.ToString(sha.ComputeHash(source)).Replace("-",""),file.Hash,StringComparison.OrdinalIgnoreCase);
    }
    [ComImport,Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAttachmentExecute {
        void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
        void SetClientGuid(ref Guid id);
        void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)]string path);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string name);
        void SetSource([MarshalAs(UnmanagedType.LPWStr)]string source);
        void SetReferrer([MarshalAs(UnmanagedType.LPWStr)]string uri);
        void CheckPolicy();
        void Prompt(IntPtr window,int prompt,out int action);
        void Save();
    }
    static void RegisterDownload(string path,string url){
        var cls=Type.GetTypeFromCLSID(new Guid("4125DD96-E03A-4103-8F70-E0597D803B9C"),true);
        var service=(IAttachmentExecute)Activator.CreateInstance(cls);
        try{
            service.SetLocalPath(path);
            service.SetSource(url);
            service.Save();
        }finally{Marshal.FinalReleaseComObject(service);}
    }
    // IAttachmentExecute is a local COM interface. Keep it on an STA, off the UI thread.
    internal static Task<string> DownloadAsync(Package file,string directory){
        var done=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(delegate(){
            try{done.SetResult(Download(file,directory));}
            catch(Exception ex){done.SetException(ex);}
        }){IsBackground=true};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return done.Task;
    }
    static string Download(Package file,string directory){
        if(file.Version<=Current)throw new InvalidDataException();
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,file.Name);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                Fetch(file.Url,output,file.Size,true);
                output.Position=0;
                if(!Matches(output,file))throw new InvalidDataException();
            }
            if(File.Exists(path))File.Delete(path);
            File.Move(temp,path);
            RegisterDownload(path,file.Url);
            return path;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    internal static bool HasVersion(string path,Version version){
        var info=FileVersionInfo.GetVersionInfo(path);
        return info.FileMajorPart==version.Major && info.FileMinorPart==version.Minor &&
            info.FileBuildPart==version.Build && info.FilePrivatePart==0;
    }
    // Setup announces readiness before the old process releases the global AppMutex.
    internal static Process Launch(string path,Package file,string token){
        using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(file.Version<=Current || !Matches(source,file) ||
                !HasVersion(path,file.Version))throw new InvalidDataException();
            return Process.Start(new ProcessStartInfo(path,"/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SCREENPICKUPDATE="+token) {
                UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)
            });
        }
    }
    internal static bool Ready(string token){
        Mutex ready;
        if(!Mutex.TryOpenExisting(@"Local\Krusofiya.ScreenPick.Ready."+token,out ready))return false;
        ready.Dispose();
        return true;
    }
}

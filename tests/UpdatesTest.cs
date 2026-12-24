using System;
using System.IO;
using System.Text;

static class UpdatesTest {
    const string Hash="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static Updates.Package Parse(string text){
        using(var data=new MemoryStream(Encoding.UTF8.GetBytes(text)))return Updates.Parse(data);
    }
    static void Reject(string text){
        try{Parse(text);}catch(InvalidDataException){return;}
        throw new Exception("Unsafe release accepted");
    }
    [MTAThread] static void Main(string[] args){
        string root=Path.Combine(Path.GetTempPath(),"ScreenPick-Test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string profile=Path.Combine(root,"settings.ini"),cache=Path.Combine(root,"last");
            var sample="{\"tag_name\":\"v1.10.2\",\"draft\":false,\"prerelease\":false,\"assets\":[{"+
                "\"id\":4294967297,\"name\":\"Krusofiya-ScreenPick-1.10.2-x64-Setup.exe\",\"state\":\"uploaded\",\"size\":3,"+
                "\"browser_download_url\":\"https://example.org/other.exe\",\"digest\":\"sha256:"+Hash+"\"}]}";
            var package=Parse(sample);
            Check(package.Version>new Version("1.9.9") && package.Url==
                "https://api.github.com/repositories/1508581719/releases/assets/4294967297","pinned asset ID");
            Reject(sample.Replace("4294967297","0"));
            Reject(sample.Replace("4294967297","-1"));
            Reject(sample.Replace("\"id\":4294967297,",""));
            Reject(sample.Replace("false","true"));
            Reject(sample.Replace("1.10.2","1.10.2-alpha"));
            Reject(sample.Replace("1.10.2","01.10.2"));
            Reject(sample.Replace("1.10.2","1.10.2.1"));
            Reject(sample.Replace("x64","arm64"));
            Reject(sample.Replace("uploaded","new"));
            Reject(sample.Replace("size\":3","size\":777777777"));
            Reject(sample.Replace(Hash,"0"));
            Reject(sample.Replace(Hash,new string('Z',64)));
            foreach(string address in new[]{"http://release-assets.githubusercontent.com/a",
                "https://release-assets.githubusercontent.com.example.org/b","https://example.com/","https://localhost/c"})
                Check(!Updates.AssetHost(new Uri(address)),"external redirect");
            using(var stream=new MemoryStream(Encoding.ASCII.GetBytes("abc"))){
                Check(Updates.Matches(stream,package),"valid download");
                stream.Position=1;stream.WriteByte(0);stream.Position=0;
                Check(!Updates.Matches(stream,package),"tamper");
            }
            Check(Updates.Pending(cache)==null && !Updates.Due(profile,cache),"no profile");
            File.WriteAllText(profile,"guide=1\nsnip=1");
            Check(Updates.Due(profile,cache),"existing profile");
            Updates.Remember(cache,Updates.Current);
            Check(Updates.Pending(cache)==null && !Updates.Due(profile,cache),"same version and daily cooldown");
            Updates.Remember(cache,new Version("99.1.0"));
            Check(Updates.Pending(cache)!=null,"badge");
            File.SetLastWriteTimeUtc(cache,DateTime.UtcNow.AddHours(-25));
            Check(Updates.Due(profile,cache),"next day");
            File.AppendAllText(profile,"\nupdates=0");
            Check(!Updates.Due(profile,cache),"disabled checks");
            Updates.Remember(cache,new Version("0.0.0"));
            Check(Updates.Pending(cache)==null,"no rollback");
            try{Updates.DownloadAsync(new Updates.Package{Version=Updates.Current},root).GetAwaiter().GetResult();throw new Exception("reinstall");}
            catch(InvalidDataException){}
            Console.WriteLine("PASS stable channel, fixed URL, digest, size, opt-out, cooldown and rollback guard");
            if(Array.IndexOf(args,"--download")>=0){
                var live=Updates.LatestPackage();
                Console.WriteLine("GitHub "+live.Name+" "+live.Hash);
                string path=Updates.DownloadAsync(live,root).GetAwaiter().GetResult();
                using(var stream=File.OpenRead(path))Check(Updates.Matches(stream,live),"download");
                Check(Updates.HasVersion(path,live.Version) && !Updates.HasVersion(path,new Version("0.0.0")),"Setup version");
                Console.WriteLine("PASS live package, Windows attachment check and version, no launch");
                File.Delete(path);
            }
            File.Delete(profile);File.Delete(cache);
        }finally{if(Directory.GetFileSystemEntries(root).Length==0)Directory.Delete(root);}
    }
}

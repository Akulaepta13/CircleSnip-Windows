using System;
using System.IO;
using System.Text;
using Microsoft.Web.WebView2.Core;

internal static class GoogleLens {
    internal const string Upload="https://lens.google.com/upload?hl=ru";
    internal const string Manual="https://www.google.com/imghp?hl=ru";

    internal static bool Allowed(string url) {
        Uri uri;
        if(!Uri.TryCreate(url,UriKind.Absolute,out uri) || uri.Scheme!="https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length!=0)return false;
        switch(uri.IdnHost) {
            case "lens.google.com": case "www.google.com": case "consent.google.com":
            case "accounts.google.com": case "sorry.google.com": return true;
            default: return false;
        }
    }

    internal static bool IsResult(string url) {
        if(!Allowed(url))return false;
        var uri=new Uri(url);
        if(uri.AbsolutePath!="/search" || uri.Query.Length<=1)return false;
        if(uri.IdnHost=="lens.google.com")return true;
        if(uri.IdnHost!="www.google.com")return false;
        foreach(string part in uri.Query.Substring(1).Split('&'))
            if((part.StartsWith("vsrid=",StringComparison.Ordinal) && part.Length>6) ||
               (part.StartsWith("lns_mode=",StringComparison.Ordinal) && part.Length>9))return true;
        return false;
    }

    internal static MemoryStream Body(byte[] png,string boundary) {
        if(png==null || png.Length<24 || png[0]!=137 || png[1]!=80 || png[2]!=78 || png[3]!=71 ||
           png[4]!=13 || png[5]!=10 || png[6]!=26 || png[7]!=10)
            throw new ArgumentException("Нужен фрагмент в формате PNG.","png");
        byte[] before=Encoding.ASCII.GetBytes("--"+boundary+"\r\n"+
            "Content-Disposition: form-data; name=\"encoded_image\"; filename=\"fragment.png\"\r\n"+
            "Content-Type: image/png\r\n\r\n");
        byte[] after=Encoding.ASCII.GetBytes("\r\n--"+boundary+"--\r\n");
        var stream=new MemoryStream(checked(before.Length+png.Length+after.Length));
        stream.Write(before,0,before.Length);
        stream.Write(png,0,png.Length);
        stream.Write(after,0,after.Length);
        stream.Position=0;
        return stream;
    }

    internal static void Post(CoreWebView2 core,byte[] png) {
        string boundary="----CircleSnip"+Guid.NewGuid().ToString("N");
        // WebView2 may consume the stream after this method returns.
        var request=core.Environment.CreateWebResourceRequest(Upload,"POST",Body(png,boundary),
            "Content-Type: multipart/form-data; boundary="+boundary+"\r\n");
        core.NavigateWithWebResourceRequest(request);
    }
}

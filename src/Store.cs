using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Security.Cryptography;

namespace Updater {
    internal enum UpdateSource { Official, Store }

    internal static class SourcePreference {
        static string FileName {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChatGPT-Update-Helper", "source.txt"); }
        }
        internal static UpdateSource Load() {
            try { return Parse(File.ReadAllText(FileName).Trim()); }
            catch(FileNotFoundException) { return UpdateSource.Official; }
            catch(DirectoryNotFoundException) { return UpdateSource.Official; }
        }
        internal static UpdateSource Parse(string value) {
            if(value=="Store") return UpdateSource.Store;
            if(value=="Official") return UpdateSource.Official;
            throw new InvalidDataException("来源设置无法识别，请重新选择更新源。");
        }
        internal static void Save(UpdateSource source) {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            File.WriteAllText(FileName,source.ToString());
        }
    }

    // Trust metadata only from the Microsoft catalog over HTTPS.
    internal static class Store {
        const string ProductId="9PLM9XGG6VKS";
        const string Family="OpenAI.Codex_2p2nqsd0c76g0";
        const string Catalog="https://displaycatalog.mp.microsoft.com/v7.0/products/"+ProductId+"?market=US&languages=en-US";
        sealed class Response { public Product Product {get;set;} }
        sealed class Product {
            public string ProductId {get;set;}
            public Listing[] DisplaySkuAvailabilities {get;set;}
        }
        sealed class Listing { public Sku Sku {get;set;} }
        sealed class Sku { public Properties Properties {get;set;} }
        sealed class Properties { public Package[] Packages {get;set;} }
        sealed class Fulfillment { public string WuCategoryId {get;set;} }
        sealed class Package {
            public string PackageFullName {get;set;}
            public string PackageFamilyName {get;set;}
            public string PackageFormat {get;set;}
            public string HashAlgorithm {get;set;}
            public string Hash {get;set;}
            public long MaxDownloadSizeInBytes {get;set;}
            public Fulfillment FulfillmentData {get;set;}
        }

        internal static Release Parse(string json,string arch) {
            if(arch!="x64" && arch!="arm64") throw new NotSupportedException();
            var data=new JavaScriptSerializer {MaxJsonLength=2097152,RecursionLimit=64}.Deserialize<Response>(json);
            if(data==null || data.Product==null || data.Product.ProductId!=ProductId || data.Product.DisplaySkuAvailabilities==null)
                throw new InvalidDataException("微软目录未返回指定的 ChatGPT 产品。");
            Release found=null;
            foreach(var listing in data.Product.DisplaySkuAvailabilities) {
                if(listing==null || listing.Sku==null || listing.Sku.Properties==null || listing.Sku.Properties.Packages==null) continue;
                foreach(var p in listing.Sku.Properties.Packages) {
                    if(p==null || p.PackageFamilyName!=Family || p.PackageFullName==null ||
                        !String.Equals("Msix",p.PackageFormat,StringComparison.OrdinalIgnoreCase)) continue;
                    var parts=p.PackageFullName.Split('_');
                    Version v;
                    if(parts.Length!=5 || parts[0]!="OpenAI.Codex" || parts[2]!=arch || parts[3]!="" ||
                        parts[4]!="2p2nqsd0c76g0" || !Version.TryParse(parts[1],out v) || v.Revision<0 ||
                        v.ToString()!=parts[1] || v.Major>65535 || v.Minor>65535 || v.Build>65535 || v.Revision>65535) continue;
                    if(p.MaxDownloadSizeInBytes<=0 || p.MaxDownloadSizeInBytes>4294967296L ||
                        p.HashAlgorithm!="SHA256" || p.Hash==null || !Regex.IsMatch(p.Hash,@"\A[A-Za-z0-9+/]{43}=\z") ||
                        Convert.ToBase64String(Convert.FromBase64String(p.Hash))!=p.Hash)
                        throw new InvalidDataException("微软目录中的安装包大小或 SHA-256 无效。");
                    if(found!=null && found.Number==v && (found.Hash!=p.Hash || found.Size!=p.MaxDownloadSizeInBytes))
                        throw new InvalidDataException("微软目录中同版本的文件信息不一致。");
                    if(found!=null && found.Number>=v) continue;
                    Guid category=Guid.Empty;
                    if(p.FulfillmentData!=null) Guid.TryParse(p.FulfillmentData.WuCategoryId,out category);
                    found=new Release {Source=UpdateSource.Store,Number=v,Arch=arch,Hash=p.Hash,
                        Size=p.MaxDownloadSizeInBytes,Moniker=p.PackageFullName,Category=category};
                }
            }
            if(found==null) throw new InvalidDataException("微软目录没有提供适用于 "+arch+" 的 ChatGPT 正式版。");
            return found;
        }

        internal static Release Fetch(CancellationToken token) {
            return Parse(Request(Catalog,null,null,2097152,token),Local.Architecture);
        }

        internal static string Request(string url,string body,string type,int limit,CancellationToken token) {
            token.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect=false;
            req.AutomaticDecompression=DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.UserAgent="ChatGPT-Update-Helper/1.1 (Windows)";
            req.Timeout=req.ReadWriteTimeout=20000;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(token.Register(req.Abort)) {
                try {
                    if(body!=null) {
                        req.Method="POST";
                        req.ContentType=type;
                        var bytes=Encoding.UTF8.GetBytes(body);
                        req.ContentLength=bytes.Length;
                        using(var stream=req.GetRequestStream()) stream.Write(bytes,0,bytes.Length);
                    }
                    using(var res=(HttpWebResponse)req.GetResponse())
                    using(var input=res.GetResponseStream())
                    using(var output=new MemoryStream()) {
                        if(res.StatusCode!=HttpStatusCode.OK || res.ContentLength>limit)
                            throw new InvalidDataException("商店元数据响应异常。");
                        var buffer=new byte[16384];
                        int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0) {
                            token.ThrowIfCancellationRequested();
                            if(output.Length+n>limit) throw new InvalidDataException("商店元数据超出大小限制。");
                            output.Write(buffer,0,n);
                        }
                        return Encoding.UTF8.GetString(output.ToArray()).TrimStart('\uFEFF');
                    }
                } catch(WebException e) {
                    if(e.Response!=null) e.Response.Close();
                    token.ThrowIfCancellationRequested();
                    throw;
                }
            }
        }

        internal static bool Allowed(string value) {
            Uri u;
            return value!=null && value.Length<=4096 && Uri.TryCreate(value,UriKind.Absolute,out u) &&
                (u.Scheme=="https" || u.Scheme=="http") && u.IsDefaultPort && u.UserInfo=="" && u.Fragment=="" &&
                (u.Host=="tlu.dl.delivery.mp.microsoft.com" || u.Host=="dl.delivery.mp.microsoft.com") &&
                Regex.IsMatch(u.AbsolutePath,@"\A/filestreamingservice/files/[a-fA-F0-9-]{36}\z");
        }
        internal static void Verify(Stream input,Release r,CancellationToken token) {
            if(input.Length!=r.Size) throw new InvalidDataException("商店包大小与微软目录不一致，已停止安装。");
            using(var sha=SHA256.Create()) {
                byte[] buf=new byte[131072];
                int n;
                while((n=input.Read(buf,0,buf.Length))>0) {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buf,0,n,null,0);
                }
                sha.TransformFinalBlock(buf,0,0);
                if(Convert.ToBase64String(sha.Hash)!=r.Hash)
                    throw new InvalidDataException("商店包 SHA-256 与微软目录不一致，已停止安装。");
            }
            input.Position=0;
        }
    }
}

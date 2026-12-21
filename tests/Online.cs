using System;
using System.Threading;
using System.IO;
using System.Net;
namespace Updater {
    class Online {
        static int Main(string[] args) {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            bool store=args.Length>0 && args[0]=="store";
            if(store) args=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Skip(args,1));
            var r=Release.Fetch(store?UpdateSource.Store:UpdateSource.Official,CancellationToken.None);
            Console.WriteLine("Source="+r.Source);
            if(args.Length==1 && args[0]=="link") {
                Console.WriteLine("Download host: "+new Uri(r.Resolve(CancellationToken.None)).Host);
                return 0;
            }
            Console.WriteLine("installed={0} latest={1} arch={2}",Local.Installed(),r.Number,r.Arch);

            if(args.Length==2 && args[0]=="resume") {
                var target=new Pair(AppDomain.CurrentDomain.BaseDirectory,r.Arch);
                bool package=false,license=false;
                try {
                    using(var input=File.OpenRead(args[1]))
                    using(var output=new FileStream(target.Package,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        package=true;
                        var data=new byte[131072];
                        long prefix=input.Length-262144;
                        while(output.Position<prefix) {
                            int n=input.Read(data,0,(int)Math.Min(data.Length,prefix-output.Position));
                            if(n==0) throw new EndOfStreamException();
                            output.Write(data,0,n);
                        }
                        Release.Transfer(r.Resolve(CancellationToken.None),output,4294967296L,null,CancellationToken.None);
                        if(output.Length!=input.Length) throw new IOException("Unexpected length");
                        Console.WriteLine("Resumed: "+prefix+" -> "+output.Length);
                    }
                    using(var xml=new FileStream(target.License,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        license=true;
                        Release.Transfer(Release.License,xml,1048576,null,CancellationToken.None);
                    }
                    target.Verified(r,()=>{Console.WriteLine("PASS signature, identity and license");return 0;});
                    return 0;
                } catch(Exception ex){Console.WriteLine(ex);return 1;}
                finally {
                    Console.WriteLine("Clean package: "+Pair.Remove(target.Package,package));
                    Console.WriteLine("Clean license: "+Pair.Remove(target.License,license));
                }
            }
            if(args.Length!=1 || args[0]!="verify") return 0;
            var files=new Pair(AppDomain.CurrentDomain.BaseDirectory,r.Arch);
            try {
                int last=-1;
                files.Download(r,(n,t,s)=>{ int m=(int)(n/104857600); if(m!=last) {Console.WriteLine("{0} of {1}",n,t);last=m;} },CancellationToken.None);
                files.Verified(r,()=>{Console.WriteLine("WinVerifyTrust, package identity, architecture, version and license format OK");return 0;});
            } catch(Exception ex) {Console.WriteLine(ex);return 1;}
            finally {Console.WriteLine("Cleanup: "+files.Clean());}
            return 0;
        }
    }
}


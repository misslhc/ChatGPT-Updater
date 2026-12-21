using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace Updater {
    // Resolve a single catalog package on demand. No Windows Update service,
    // account token, third party index, or cached temporary URL is involved.
    internal static class RetailLinks {
        const string Endpoint="https://tas01.cwsapp.update.microsoft.com/ClientWebService/client.asmx";
        const string Service="http://www.microsoft.com/SoftwareDistribution/Server/ClientWebService";
        static readonly XNamespace Soap="http://www.w3.org/2003/05/soap-envelope";
        static readonly XNamespace Address="http://www.w3.org/2005/08/addressing";
        static readonly XNamespace Security="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
        static readonly XNamespace Utility="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
        static readonly XNamespace Auth="http://schemas.microsoft.com/msus/2014/10/WindowsUpdateAuthorization";
        static readonly XNamespace Ns=Service;
        // Retail catalog prerequisite categories, not machine-specific update history.
        const string Baseline="1 2 3 11 19 544 549 2359974 2359977 5169044 8788830 23110993 23110994 54341900 54343656 59830006 59830007 59830008 60484010 62450018 62450019 62450020 66027979 66053150 97657898 98822896 98959022 98959023 98959024 98959025 98959026 104433538 104900364 105489019 117765322 129905029 130040031 132387090 132393049 133399034 138537048 140377312 143747671 158941041 158941042 158941043 158941044 159123858 159130928 164836897 164847386 164848327 164852241 164852246 164852252 164852253";

        static string Timestamp(DateTime time) {
            return time.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",System.Globalization.CultureInfo.InvariantCulture);
        }
        static XElement Read(string xml) {
            var settings=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304};
            using(var reader=XmlReader.Create(new StringReader(xml),settings)) return XElement.Load(reader);
        }
        static XElement Call(string method,CancellationToken token,params object[] args) {
            var now=DateTime.UtcNow;
            string url=Endpoint+(method=="GetExtendedUpdateInfo2"?"/secured":"");
            var header=new XElement(Soap+"Header",
                new XElement(Address+"Action",new XAttribute(Soap+"mustUnderstand",1),Service+"/"+method),
                new XElement(Address+"MessageID","urn:uuid:"+Guid.NewGuid()),
                new XElement(Address+"To",new XAttribute(Soap+"mustUnderstand",1),url),
                new XElement(Security+"Security",new XAttribute(Soap+"mustUnderstand",1),
                    new XElement(Utility+"Timestamp",new XElement(Utility+"Created",Timestamp(now)),
                        new XElement(Utility+"Expires",Timestamp(now.AddMinutes(5)))),
                    new XElement(Auth+"WindowsUpdateTicketsToken",new XAttribute(Utility+"id","ClientMSA"),
                        new XElement("TicketType",new XAttribute("Name","MSA"),new XAttribute("Version","1.0"),
                            new XAttribute("Policy","MBI_SSL"),new XElement("User")))));
            var request=new XElement(Soap+"Envelope",new XAttribute(XNamespace.Xmlns+"s",Soap),
                new XAttribute(XNamespace.Xmlns+"a",Address),new XAttribute(XNamespace.Xmlns+"w",Auth),
                new XAttribute(XNamespace.Xmlns+"o",Security),new XAttribute(XNamespace.Xmlns+"b",Utility),
                header,new XElement(Soap+"Body",new XElement(Ns+method,args)));
            var xml=Store.Request(url,request.ToString(SaveOptions.DisableFormatting),
                "application/soap+xml; charset=utf-8",4194304,token);
            return Read(xml);
        }

        static XElement Fragment(XElement item) {
            return Read("<root>"+(string)item.Element(Ns+"Xml")+"</root>");
        }
        internal static XElement MatchPackage(XElement sync,Release r,out string digest) {
            foreach(var update in sync.Descendants(Ns+"Update")) {
                string id=(string)update.Element(Ns+"ID");
                if(String.IsNullOrEmpty(id)) continue;
                var xml=(string)update.Element(Ns+"Xml");
                if(xml==null || !xml.Contains(r.Moniker)) continue;
                foreach(var file in Fragment(update).Descendants("File")) {
                    if((string)file.Attribute("InstallerSpecificIdentifier")!=r.Moniker ||
                       !((string)file.Attribute("FileName")??"").EndsWith(".msix",StringComparison.OrdinalIgnoreCase) ||
                       !file.Elements("AdditionalDigest").Any(d=>(string)d.Attribute("Algorithm")=="SHA256" && d.Value==r.Hash))
                        continue;
                    var info=sync.Descendants(Ns+"UpdateInfo").FirstOrDefault(n=>(string)n.Element(Ns+"ID")==id);
                    if(info==null) continue;
                    var identity=Fragment(info).Element("UpdateIdentity");
                    Guid guid;
                    int rev;
                    if(identity==null || !Guid.TryParse((string)identity.Attribute("UpdateID"),out guid) ||
                        !Int32.TryParse((string)identity.Attribute("RevisionNumber"),out rev) || rev<0) continue;
                    digest=(string)file.Attribute("Digest");
                    if(String.IsNullOrEmpty(digest)) continue;
                    return new XElement(Ns+"UpdateIdentity",new XElement(Ns+"UpdateID",guid),new XElement(Ns+"RevisionNumber",rev));
                }
            }
            throw new InvalidDataException("微软商店暂未提供匹配此版本和摘要的零售包，请稍后重新检查。");
        }
        internal static string PickUrl(XElement links,string digest) {
            foreach(var file in links.Descendants(Ns+"FileLocation")) {
                if((string)file.Element(Ns+"FileDigest")!=digest) continue;
                string url=(string)file.Element(Ns+"Url");
                if(Store.Allowed(url)) return url;
            }
            throw new InvalidDataException("未获取到匹配的微软下载地址，请重新检查。");
        }
        internal static string Resolve(Release r,CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if(r.Category==Guid.Empty) throw new InvalidDataException("微软目录缺少更新类别。");
            string attrs="App=WU_STORE;OSSkuId=48;FlightRing=Retail;OSArchitecture="+(r.Arch=="x64"?"AMD64":"ARM64")+
                ";OSVersion="+Environment.OSVersion.Version+";InstallationType=Client;DeviceFamily=Windows.Desktop;IsFlightingEnabled=0;";
            var cookie=Call("GetCookie",token,new XElement(Ns+"oldCookie"),
                new XElement(Ns+"lastChange","2015-10-21T17:01:07.1472913Z"),
                new XElement(Ns+"currentTime",Timestamp(DateTime.UtcNow)),new XElement(Ns+"protocolVersion","1.40"))
                .Descendants(Ns+"GetCookieResult").FirstOrDefault();
            if(cookie==null || cookie.Element(Ns+"Expiration")==null || cookie.Element(Ns+"EncryptedData")==null)
                throw new InvalidDataException("微软更新服务未返回有效的临时会话。");
            var sync=Call("SyncUpdates",token,new XElement(Ns+"cookie",cookie.Element(Ns+"Expiration"),cookie.Element(Ns+"EncryptedData")),
                new XElement(Ns+"parameters",
                    new XElement(Ns+"ExpressQuery",false),
                    new XElement(Ns+"InstalledNonLeafUpdateIDs",Baseline.Split(' ').Select(id=>new XElement(Ns+"int",id))),
                    new XElement(Ns+"OtherCachedUpdateIDs"),new XElement(Ns+"SkipSoftwareSync",false),
                    new XElement(Ns+"NeedTwoGroupOutOfScopeUpdates",true),
                    new XElement(Ns+"FilterAppCategoryIds",new XElement(Ns+"CategoryIdentifier",new XElement(Ns+"Id",r.Category))),
                    new XElement(Ns+"TreatAppCategoryIdsAsInstalled",true),new XElement(Ns+"AlsoPerformRegularSync",false),
                    new XElement(Ns+"ComputerSpec"),
                    new XElement(Ns+"ExtendedUpdateInfoParameters",
                        new XElement(Ns+"XmlUpdateFragmentTypes",new XElement(Ns+"XmlUpdateFragmentType","Extended")),
                        new XElement(Ns+"Locales",new XElement(Ns+"string","en-US"))),
                    new XElement(Ns+"ProductsParameters",new XElement(Ns+"SyncCurrentVersionOnly",false),
                        new XElement(Ns+"DeviceAttributes",attrs),new XElement(Ns+"CallerAttributes","Interactive=1;"),new XElement(Ns+"Products"))));
            string digest;
            var identity=MatchPackage(sync,r,out digest);
            var result=Call("GetExtendedUpdateInfo2",token,new XElement(Ns+"updateIDs",identity),
                new XElement(Ns+"infoTypes",new XElement(Ns+"XmlUpdateFragmentType","FileUrl")),new XElement(Ns+"deviceAttributes",attrs));
            return PickUrl(result,digest);
        }
    }
}

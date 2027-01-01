using System;
using System.IO;
using System.Net;
using System.Text;
using System.Globalization;

static partial class Recorder {
    const string Service="https://auctionhouse.tk.gg/api/m/";
    const string Client="Darnast Better Price Tracker Recorder";
    const string Contact="https://darnast.vercel.app/darnast-addons/better-price-tracker/recorder/";
    const int Limit=64*1024*1024;
    static string ReadResponse(Stream stream){
        using(var reader=new StreamReader(stream,new UTF8Encoding(false,true))){
            var data=new StringBuilder();
            var buffer=new char[32768];int n;
            while((n=reader.Read(buffer,0,buffer.Length))>0){
                Require(data.Length+n<=Limit,"Auction House response too large.");
                data.Append(buffer,0,n);
            }
            return data.ToString();
        }
    }
    static HttpWebRequest Request(string path,string tag){
        var req=(HttpWebRequest)WebRequest.Create(Service+MarketKey+path);
        Uri proxy;
        if(Uri.TryCreate(Environment.GetEnvironmentVariable("HTTPS_PROXY"),UriKind.Absolute,out proxy) &&
            proxy.Scheme==Uri.UriSchemeHttp)req.Proxy=new WebProxy(proxy);
        req.UserAgent="Darnast-BetterPriceTracker/"+Release;
        req.Headers["X-Client-Name"]=Client;
        req.Headers["X-Contact-Details"]=Contact;
        if(!String.IsNullOrEmpty(tag))req.Headers[HttpRequestHeader.IfNoneMatch]=tag;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        req.AllowAutoRedirect=false;
        req.Timeout=30000;req.ReadWriteTimeout=30000;
        return req;
    }
    delegate string Fetch(string path,string tag,out string nextTag);
    static string Download(string path,string tag,out string nextTag){
#if BPT_TEST
        throw new WebException("Offline test.");
#else
        nextTag=null;
        try{
            using(var resp=(HttpWebResponse)Request(path,tag).GetResponse()){
                Require(resp.StatusCode==HttpStatusCode.OK,"Unexpected Auction House response.");
                nextTag=resp.Headers["ETag"];
                return ReadResponse(resp.GetResponseStream());
            }
        }catch(WebException ex){
            var response=ex.Response as HttpWebResponse;
            if(response==null || response.StatusCode!=HttpStatusCode.NotModified || String.IsNullOrEmpty(tag))throw;
            response.Close();return null;
        }
#endif
    }
    static bool NeedsDay(Day current,long date,long stamp){
        if(current==null)return true;
        if(date<stamp/24)return !current.Complete;
        // Do not keep requesting the same provider-side gap. A new gap
        // created by the recorder going offline still triggers catch-up.
        for(long h=Math.Max(date*24,current.CheckedThrough+1);h<stamp;h++)
            if(!current.Hours.ContainsKey(h))return true;
        return false;
    }
    static void SyncMarket(){SyncMarket(Download);}
    static void SyncMarket(Fetch fetch){
        CheckOutput();PrepareArchive();
        var index=ReadIndex();
        bool have=index!=null && File.Exists(FileFor(index.Stamp/24));
        string etag;
        string json=fetch("/latest",have?index.ETag:null,out etag);
        if(json!=null){
            SnapshotIndex latest;
            var snapshot=new Feed(json).Latest(Hour,out latest);
            Require(index==null || latest.Stamp>=index.Stamp,"Provider returned an older snapshot.");
            var current=ReadDay(snapshot.Date,true)??new Day{Date=snapshot.Date};
            current.Merge(snapshot);
            SaveDay(current);
            latest.ETag=etag;SaveIndex(latest);
            index=latest;
        }
        Require(index!=null,"Missing market index.");
        json=null;
        long stamp=index.Stamp;
        long first=Math.Max(index.First,(stamp-ActiveHours+1)/24);
        int fetched=0, unavailable=0;
        // Start with recent dates. Checkpoint each completed day and recover
        // the rest on a later check if offline or interrupted.
        for(long d=Math.Min(index.Last,stamp/24);d>=first;d--){
            if(Stop.WaitOne(0))break;
            var existing=ReadDay(d,d==stamp/24);
            if(!NeedsDay(existing,d,stamp))continue;
            report=Label+"  /  Auction House\r\nRecovering "+DateName(d)+" UTC for all items. "+
                fetched+" dates downloaded.\r\nThe previous import stays available until the update finishes.";
#if !BPT_TEST
            if(Stop.WaitOne(1500+jitter.Next(1500)))break;
#endif
            string data;
            try{
                data=fetch("/day/"+DateName(d),null,out etag);
            }catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                if(response==null || response.StatusCode!=HttpStatusCode.NotFound || response.Headers["Retry-After"]!=null)
                    throw;
                response.Close();
                unavailable++;continue;
            }
            var day=new Feed(data).History(d,stamp);
            if(existing!=null){
                var merged=ReadDay(d,true);
                merged.Merge(day);day=merged;
            }
            SaveDay(day);
            fetched++;
        }
        if(Stop.WaitOne(0))return;
        // Do not replace a previous import if a response fails validation.
        Publish(stamp);
        TrimHistory(stamp);
        if(unavailable>0)issue=unavailable+" UTC dates unavailable. Gaps will be checked later.";
        if(stamp<Hour-2)issue="No recent snapshot. Displaying the last available prices.";
        Status("Latest full snapshot  "+Local(stamp)+"\r\n"+coverage+
            "\r\n"+fetched+" dates recovered on this check."+(issue!=null?"\r\n"+issue:""));
    }
}

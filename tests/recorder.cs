// All fixtures use isolated profiles and generated provider data. Neither
// mode launches the recorder UI, contacts a provider or touches WoW.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;

class TestRecorder {
    public static readonly string Temp=Path.GetFullPath(Path.Combine("dist","BPT-"+Guid.NewGuid().ToString("N").Substring(0,16)));
    public static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Directory.CreateDirectory(Temp);
        try{
            Recorder.Test(args.Length==1 && args[0]=="--benchmark");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{Directory.Delete(Temp,true);}
    }
}

static partial class Recorder {
    static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Reject(Action action){
        try{action();}catch(Exception){return;}
        throw new Exception("Expected rejection.");
    }
    const string Fields="\"f\":[\"added\",\"ask2\",\"listed\",\"ask\",\"depth5\",\"sold\",\"sure\"]";
    static string PriceData(long hour,string row,string delta="3600000"){
        return "\"t\":"+(hour*3600000+12000)+",\"dt\":"+delta+",\"items\":{\"13463\":[["+row+"],[[42,1,1]]]}";
    }
    static string LatestData(long hour,string row){
        return "{\"key\":\""+MarketKey+"\","+PriceData(hour,row)+","+Fields+",\"days\":{\"first\":\""+
            DateName(hour/24)+"\",\"last\":\""+DateName(hour/24)+"\"},\"book\":{\"13463\":[[111,22,3]]}}";
    }
    static string HistoryData(long hour,string row){
        return "{\"key\":\""+MarketKey+"\",\"day\":\""+DateName(hour/24)+"\",\"complete\":true,"+Fields+
            ",\"hours\":[{"+PriceData(hour,row)+"}]}";
    }
    static void SetUp(string region,int house){
        SetMarket(region,house);
        PrepareArchive();
        SelectDestination(Directory.CreateDirectory(Path.Combine(Home,"WoW","Interface","AddOns")).FullName);
        CheckOutput();ProbeOutput();
    }
    sealed class Throttle : WebResponse {
        readonly WebHeaderCollection headers=new WebHeaderCollection{{"Retry-After","7200"}};
        public override WebHeaderCollection Headers {get{return headers;}}
        public override void Close(){}
    }
    static void Cases(){
        Assert(BookIcon.Width>0 && BookIcon.Height>0,"book icon");
        using(var guard=OpenArchiveLock()){
            Assert(guard!=null,"lock available");
            using(var duplicate=OpenArchiveLock())Assert(duplicate==null,"duplicate launch");
        }
        using(var guard=OpenArchiveLock())Assert(guard!=null,"restart");
        Reject(delegate{SetMarket("eu",116);});Reject(delegate{SetMarket("us",112);});
        Reject(delegate{SetMarket("cn",113);});
        long day=Hour/24-2,h=day*24;
        const string row="2,5000,500,3000,2,8,7";
        foreach(string region in new[]{"eu","us"})foreach(var market in Markets)
        foreach(int id in new[]{market.Alliance,market.Horde}){
            SetUp(region,id);
            string body=LatestData(h,row);
            SnapshotIndex index;
            var a=new Feed(body).Latest(h,out index);
            Assert(a.Hours[h][0].Isolated && a.Hours[h][0].Ask==3000 && a.Hours[h][0].Sold==9 &&
                a.Hours[h][0].Sure==8 && a.Hours[h][0].Stock==501,"fields by name");
            SaveDay(a);SaveIndex(index);Publish(h);
            string output=File.ReadAllText(DataFile);
            Assert(output.Contains("source=\"tk\",region=\""+region+"\",house="+id+",stamp="+h+","),"identity");
            Assert(output.Contains("[13463]=\"vW49C1PJIB\","),"packed observation");
            Assert(File.ReadAllText(Toc)==Manifest && Directory.GetFiles(DataDir).Length==2,"dedicated import");
            Assert(ReadIndex().Stamp==h && !NeedsDay(ReadDay(day,true),day,h+1),"next hour");
            Assert(NeedsDay(ReadDay(day,true),day,h+2),"resume after missed hour");
        }
        Assert(MarketFolders().Length==16,"all supported markets");
        SetUp("eu",113);
        Assert(MarketKey=="eu-2-113","EU PvP Horde");
        var req=Request("/latest","\"x\"");
        Assert(req.Address.Host=="auctionhouse.tk.gg" && req.Address.AbsolutePath=="/api/m/eu-2-113/latest" &&
            req.Headers["X-Client-Name"]==Client && req.Headers["X-Contact-Details"]==Contact &&
            req.Headers["If-None-Match"]=="\"x\"" && !req.AllowAutoRedirect,"identity, host, conditional request");
        string valid=LatestData(h,row);
        SnapshotIndex meta;
        foreach(string invalid in new[]{valid.Replace(MarketKey,"us-2-113"),valid.Replace(MarketKey,"eu-2-110"),
            valid.Replace("13463","-4"),valid.Replace("13463","1;unsafe()"),valid.Replace(row,"2,5000,500,3000,2,8,9"),
            valid.Replace("3000,2","-55,2"),valid.Replace("3000,2","100000000000,2"),
            valid.Replace("\"ask\"","\"renamed\""),valid.Substring(0,valid.Length-2),valid+"}"})
            Reject(delegate{new Feed(invalid).Latest(h,out meta);});
        Reject(delegate{new Feed(valid).Latest(h-1,out meta);});
        Reject(delegate{new Feed(HistoryData(h,row)).History(day+1,h);});
        var flat=new Feed(LatestData(h,"0,2,8,2,1,0")).Latest(h,out meta).Hours[h][0];
        Assert(!flat.Isolated && flat.Sold==1 && flat.Sure==0,"measured zero and short stats");
        var empty=new Feed(LatestData(h,"0,null,0,null,0,8,0")).Latest(h,out meta).Hours[h][0];
        Assert(empty.Ask==0 && empty.Stock==1 && empty.Sold==9,"sold out");
        var missing=new Feed(valid.Replace("\"dt\":3600000","\"dt\":null")).Latest(h,out meta);
        Assert(missing.Hours[h][0].Sold==0 && missing.Hours[h][0].Sure==0,"upstream gap");
        var twoHours=new Feed(valid.Replace("\"dt\":3600000","\"dt\":7200000")).Latest(h,out meta);
        Assert(twoHours.Hours[h][0].Sold==0 && twoHours.Hours[h][0].Sure==0,"multi-hour flows excluded");
        var none=new Feed(LatestData(h,"0,null,0,0,0,8,0")).Latest(h,out meta);
        Assert(none.Hours[h][0].Ask==0 && none.Hours[h][0].Sold==9,"zero price for sold out");
        var today=new Feed(HistoryData(h,row)).History(day,h);
        Assert(!today.Complete && NeedsDay(today,day,h+24),"current UTC date never finalized early");
        var delayed=new Feed(HistoryData(h,row)).History(day,h+3);
        delayed.Merge(new Feed(LatestData(h+3,row)).Latest(h+3,out meta));
        Assert(NeedsDay(delayed,day,h+4),"catch up the lagging end of a current date");
        var blankHour=HistoryData(h,row).Replace(PriceData(h,row),
            "\"t\":"+(h*3600000+12000)+",\"dt\":3600000,\"items\":{}");
        Reject(delegate{today.Merge(new Feed(blankHour).History(day,h));});
        Assert(today.Hours[h][0].Ask==3000,"empty response preserves good hour");
        var complete=new Feed(HistoryData(h,row)).History(day,h+24);
        Assert(complete.Complete && !NeedsDay(complete,day,h+24),"complete date with holes");
        SaveDay(complete);
        Assert(ReadDay(day,false).Means[13463]==3000,"daily mean");
        var packed=new Packed();packed.Add(0);packed.Add(31);packed.Add(32);packed.Add(719);packed.Add(100000000000);
        Assert(Encoding.ASCII.GetString(packed.Data,0,6)=="AfgBvW","varint boundaries");
        var old=Path.Combine(Root,"Hourly.lua");
        File.WriteAllText(old,"previous history");File.WriteAllText(Path.Combine(Root,"Items.txt"),"123");
        var backup=BackupProfile();
        Assert(File.ReadAllText(Path.Combine(backup,Key,"Hourly.lua"))=="previous history" &&
            File.Exists(Path.Combine(backup,Key,Path.GetFileName(Cold),Path.GetFileName(FileFor(day)))),"backup both formats");
        var before=File.ReadAllText(DataFile);
        File.WriteAllText(DataFile,"unexpected");
        Reject(CheckOutput);Assert(File.ReadAllText(DataFile)=="unexpected","preserve unrelated file");
        File.WriteAllText(DataFile,"Darnast_BPTData={schema=1,\r\n}");
        CheckOutput();
        File.WriteAllText(DataFile,before);
        File.WriteAllBytes(FileFor(day),new byte[]{1,2,3});
        Reject(delegate{Publish(h);});
        Assert(File.ReadAllText(DataFile)==before,"corruption keeps good import");
        SaveDay(complete);
        string expired=FileFor(day-400);File.WriteAllText(expired,"stale");
        var keep=Path.Combine(Cold,"Demand113-v2.csv.gz");File.WriteAllText(keep,"old");
        TrimHistory(h);Assert(!File.Exists(expired) && File.Exists(keep),"expire only own archive");
        int calls=0;
        SyncMarket(delegate(string path,string tag,out string next){
            next="\"one\"";calls++;
            Assert(path=="/latest","no per-item endpoint");
            return LatestData(h+24,row);
        });
        Assert(calls==1 && ReadIndex().Stamp==h+24 && File.ReadAllText(DataFile).Contains("},daily={"),"increment");
        SyncMarket(delegate(string path,string tag,out string next){
            next=null;calls++;Assert(tag=="\"one\"","ETag reused");return null;
        });
        Assert(calls==2 && File.ReadAllText(old)=="previous history","304 and archive separation");
        before=File.ReadAllText(DataFile);
        Reject(delegate{SyncMarket(delegate(string path,string tag,out string next){
            next="\"stale\"";return LatestData(h+26,row).Replace("eu-2-113","us-2-113");
        });});
        Assert(File.ReadAllText(DataFile)==before && ReadIndex().Stamp==h+24,"bad latest preserves import");
        SyncMarket(delegate(string path,string tag,out string next){
            next="\"two\"";
            return path=="/latest"?LatestData(h+26,row):HistoryData(h+25,row).Replace("eu-2-113","us-2-113");
        });
        Assert(File.ReadAllText(DataFile).Contains("stamp="+(h+26)+",") && coverage.Contains("3 of 720") &&
            report.Contains("Partial history") && !ReadDay(day+1,true).Hours.ContainsKey(h+25),
            "bad recovery file skipped, latest and cache published");
        SyncMarket(delegate(string path,string tag,out string next){
            next=null;
            if(path=="/latest"){Assert(tag=="\"two\"","resumed ETag");return null;}
            Assert(path=="/day/"+DateName(day+1),"resume one day");
            return HistoryData(h+25,row);
        });
        Assert(ReadDay(day+1,true).Hours.Count==3 && coverage.Contains("4 of 720"),"resumed after a gap");
        long start=Now;
        int tries=0;
        SyncMarket(delegate(string path,string tag,out string next){
            next="\"three\"";tries++;
            if(path=="/latest")return LatestData(h+27,row).Replace("\"first\":\""+DateName(day+1)+"\"",
                "\"first\":\""+DateName(day-3)+"\"");
            Assert(path=="/day/"+DateName(day-1),"first missing old day");
            throw new WebException("Throttle",null,WebExceptionStatus.ProtocolError,new Throttle());
        });
        Assert(tries==2 && nextCheck>=start+7200 && report.Contains("Partial history") &&
            coverage.Contains("5 of 720") && File.ReadAllText(DataFile).Contains("stamp="+(h+27)+","),
            "throttle stops recovery and publishes fresh data");
        nextCheck=0;Check();
        Assert(nextCheck>Now+3600 && issue==null,"provider budget survives restarts");
        // Simulate the next scheduled check. One bad historical file cannot
        // block the next hour or an earlier, valid archive.
        nextCheck=Now+3600;
        issue=null;
        SyncMarket(delegate(string path,string tag,out string next){
            next="\"four\"";
            if(path=="/latest")return LatestData(h+28,row).Replace("\"first\":\""+DateName(day+1)+"\"",
                "\"first\":\""+DateName(day-2)+"\"");
            if(path=="/day/"+DateName(day-1))return "{\"bad\":1}";
            Assert(path=="/day/"+DateName(day-2),"remaining historical date");
            return HistoryData(h-48,row);
        });
        Assert(report.Contains("Partial history") && coverage.Contains("7 of 720") &&
            File.ReadAllText(DataFile).Contains("stamp="+(h+28)+",") && ReadDay(day-1,false)==null &&
            ReadDay(day-2,false).Complete,"skip invalid older date without blocking recovery");
        issue=null;
        SyncMarket(delegate(string path,string tag,out string next){
            next=null;
            if(path=="/latest")return null;
            Assert(path=="/day/"+DateName(day-1),"only retry missing date");
            return HistoryData(h-24,row);
        });
        Assert(!report.Contains("Partial history") && coverage.Contains("8 of 720"),"old day recovered");
        Console.WriteLine("PASS partial recovery, retained latest, throttle persistence and resumption");
        Console.WriteLine("PASS 16 markets, independent backups, locks, conditional GET, validation, gaps, sales, daily means, flags, import safety and restart");
    }
    internal static void Test(bool bench){
        if(!bench){Cases();return;}
        Benchmark();
    }

    // Synthetic traffic with non-constant price, stock and estimated sales.
    // Include all 14 API stats and extra trades. No private data or network.
    const int Population=6191;
    static long stampForTest;
    static long rawBytes;
    static int requests;
    static long generatorTicks;
    static string Generate(string path,string tag,out string etag){
        var watch=Stopwatch.StartNew();
        requests++;etag="\"demo\"";
        bool latest=path=="/latest";
        long d=latest?stampForTest/24:ParseDate(path.Substring(5));
        var b=new StringBuilder(latest?1024*1024:16*1024*1024);
        b.Append("{\"key\":\"").Append(MarketKey).Append("\",\"f\":[\"ask\",\"ask2\",\"listed\",\"listings\",\"depth5\",\"median\",\"sold\",\"value\",\"hi\",\"lo\",\"added\",\"cancelled\",\"expired\",\"sure\"],");
        if(latest)b.Append("\"days\":{\"first\":\"").Append(DateName(stampForTest/24-30)).Append("\",\"last\":\"").Append(DateName(d)).Append("\"},");
        else b.Append("\"day\":\"").Append(DateName(d)).Append("\",\"complete\":").Append(d<stampForTest/24?"true":"false").Append(",\"hours\":[");
        long start=latest?stampForTest:d*24,end=latest?stampForTest:Math.Min(stampForTest,d*24+23);
        var random=new Random((int)start);
        for(long h=start;h<=end;h++){
            if(h!=start)b.Append(',');
            if(!latest)b.Append('{');
            b.Append("\"t\":").Append(h*3600000+60000).Append(",\"dt\":3600000,\"items\":{");
            for(int i=0;i<Population;i++){
                int item=10000+i,price=100+(i*1297)%200000+random.Next(800),sold=random.Next(56);
                if(i!=0)b.Append(',');
                b.Append('"').Append(item).Append("\":[[").Append(price).Append(',').Append(price+1)
                    .Append(',').Append(random.Next(2000)+80).Append(",17,32,").Append(price+3000).Append(',')
                    .Append(sold).Append(',').Append(sold*price).Append(',').Append(price).Append(',').Append(price)
                    .Append(",1,2,3,").Append(sold/2).Append(']');
                if(i%5==0)b.Append(",[[110,2,1]]");
                b.Append(']');
            }
            b.Append('}');if(!latest)b.Append('}');
        }
        if(!latest)b.Append(']');
        string result=b.Append('}').ToString();
        rawBytes+=result.Length;
        generatorTicks+=watch.ElapsedTicks;
        return result;
    }
    static void Phase(string name){
        rawBytes=0;requests=0;generatorTicks=0;
        var proc=Process.GetCurrentProcess();var cpu=proc.TotalProcessorTime;
        var watch=Stopwatch.StartNew();SyncMarket(Generate);watch.Stop();proc.Refresh();
        Console.WriteLine("{0} | {1} requests | JSON {2:N0} bytes | {3:F2}s incl fixture / {4:F2}s excluding generator | CPU {5:F2}s incl fixture | peak working set {6:F1} MiB | Data.lua {7:N0} bytes | {8}",
            name,requests,rawBytes,watch.Elapsed.TotalSeconds,watch.Elapsed.TotalSeconds-generatorTicks/(double)Stopwatch.Frequency,
            (proc.TotalProcessorTime-cpu).TotalSeconds,proc.PeakWorkingSet64/1048576.0,new FileInfo(DataFile).Length, coverage);
    }
    static void Benchmark(){
        SetUp("eu",113);
        stampForTest=(Hour/24-1)*24+22;
        Phase("Cold");
        Assert(requests==32 && coverage.StartsWith("6191 items  /  720 of 720"),"initial catch-up");
        stampForTest++;
        Phase("Increment");
        Assert(requests==1 && coverage.StartsWith("6191 items  /  720 of 720"),"one fetch only");
        var dir=Directory.CreateDirectory("dist/benchmark");
        File.Copy(DataFile,Path.Combine(dir.FullName,"Data.lua"),true);
        Console.WriteLine("Local whole-market archives: {0:N0} bytes",Directory.GetFiles(Cold).Sum(x=>new FileInfo(x).Length));
    }
}

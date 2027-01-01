// Recorder v3 uses an independent daily archive. Never reinterpret
// previous versions' market values as Auction House lowest asks.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Text.RegularExpressions;

static partial class Recorder {
    static string FileFor(long day){return Path.Combine(Cold,"tk-"+DateName(day)+".bin.gz");}
    static string IndexPath {get{return Path.Combine(Root,"AuctionHouseIndex.txt");}}
    static SnapshotIndex ReadIndex(){
        if(!File.Exists(IndexPath))return null;
        NoLink(IndexPath);
        var parts=File.ReadAllLines(IndexPath);
        long first,stamp,last;
        Require(parts.Length==5 && parts[0]==MarketKey,"Unexpected market index.");
        Require(long.TryParse(parts[1],out first) && first>=0,"Invalid archive date.");
        Require(long.TryParse(parts[2],out stamp) && stamp>=719 && stamp<=Hour && first<=stamp/24,
            "Invalid snapshot time. Check your Windows clock.");
        Require(long.TryParse(parts[3],out last) && last>=first && last<=Hour/24,"Invalid last archive date.");
        return new SnapshotIndex{Stamp=stamp,First=first,Last=last,ETag=parts[4]};
    }
    static void SaveIndex(SnapshotIndex index){
        string etag=index.ETag??"";
        if(etag.Length>256 || etag.Contains("\n") || etag.Contains("\r"))etag="";
        WriteText(IndexPath,MarketKey+"\n"+index.First+"\n"+index.Stamp+"\n"+index.Last+"\n"+etag+"\n");
    }
    static void TrimHistory(long stamp){
        var cutoff=DateTimeOffset.FromUnixTimeSeconds(stamp*3600).AddMonths(-12).Date;
        foreach(string path in Directory.EnumerateFiles(Cold,"tk-*.bin.gz")){
            string name=Path.GetFileName(path);
            if(!Regex.IsMatch(name,@"\Atk-[0-9]{4}-[0-9]{2}-[0-9]{2}\.bin\.gz\z"))continue;
            DateTime date;
            if(DateTime.TryParseExact(name.Substring(3,10),"yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.None,out date) && date<cutoff){
                NoLink(path);File.Delete(path);
            }
        }
    }
    struct Mean {
        internal long Total, Count;
    }
    static void SaveDay(Day day){
        var sums=new Dictionary<int,Mean>();
        foreach(var hour in day.Hours)foreach(Quote x in hour.Value)if(x.Ask>0){
            Mean sum;
            sums.TryGetValue(x.Id,out sum);sum.Total+=x.Ask;sum.Count++;
            sums[x.Id]=sum;
        }
        Atomic(FileFor(day.Date),delegate(System.IO.Stream stream){
            using(var gzip=new GZipStream(stream,CompressionLevel.Fastest))
            using(var w=new BinaryWriter(new BufferedStream(gzip,65536))){
                w.Write(0x42505433);w.Write(MarketKey);w.Write(day.Date);
                w.Write(day.Complete);w.Write(day.CheckedThrough);
                w.Write(sums.Count);
                foreach(var pair in sums){
                    w.Write(pair.Key);w.Write((pair.Value.Total+pair.Value.Count/2)/pair.Value.Count);
                }
                w.Write(day.Hours.Count);
                foreach(var p in day.Hours){
                    w.Write(p.Key);w.Write(p.Value.Length);
                    foreach(var x in p.Value){
                        w.Write(x.Id);w.Write(x.Ask);w.Write(x.Stock);
                        w.Write(x.Sold);w.Write(x.Sure);w.Write(x.Isolated);
                    }
                }
                w.Write(0x454E4433);
            }
        });
    }
    static Day ReadDay(long date,bool details){
        string path=FileFor(date);
        if(!File.Exists(path))return null;
        NoLink(path);
        using(var f=File.OpenRead(path))
        using(var gzip=new GZipStream(f,CompressionMode.Decompress))
        using(var r=new BinaryReader(new BufferedStream(gzip,65536))){
            Require(r.ReadInt32()==0x42505433 && r.ReadString()==MarketKey && r.ReadInt64()==date,
                "Wrong Auction House archive.");
            var d=new Day{Date=date,Complete=r.ReadBoolean(),CheckedThrough=r.ReadInt64()};
            int totals=r.ReadInt32();
            Require(totals>=0 && totals<=MaxItems,"Invalid daily data.");
            for(int i=0;i<totals;i++){
                int id=r.ReadInt32();long mean=r.ReadInt64();
                Require(id>0 && id<=MaxId && mean>0 && mean<=MaxValue,"Invalid daily price.");
                d.Means.Add(id,mean);
            }
            if(!details)return d;
            int count=r.ReadInt32();
            Require(count>=0 && count<=24,"Invalid snapshot count.");
            for(int i=0;i<count;i++){
                long h=r.ReadInt64();int n=r.ReadInt32();
                Require(h/24==date && n>=0 && n<=MaxItems,"Invalid archived hour.");
                var entries=new Quote[n];var ids=new HashSet<int>();
                for(int j=0;j<n;j++){
                    var x=new Quote{Id=r.ReadInt32(),Ask=r.ReadInt64(),Stock=r.ReadInt64(),
                        Sold=r.ReadInt64(),Sure=r.ReadInt64(),Isolated=r.ReadBoolean()};
                    x.Validate();
                    Require(ids.Add(x.Id),"Duplicate item in archive.");
                    entries[j]=x;
                }
                d.Hours.Add(h,entries);
            }
            Require(r.ReadInt32()==0x454E4433 && r.BaseStream.ReadByte()==-1,"Incomplete archive.");
            return d;
        }
    }
}

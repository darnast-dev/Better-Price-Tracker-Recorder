// Schema 2 is item-indexed. Store the packed ASCII as bytes until writing
// each line, rather than retaining millions of separate strings in memory.
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;

static partial class Recorder {
    const string Manifest="## Interface: 16001\r\n## Title: Better Price Tracker - Local Data\r\n## Author: Darnast\r\n## Version: 2.0.0\r\n## Notes: Local market data for Better Price Tracker\r\n\r\nData.lua\r\n";
    static string DataDir {get{return Path.Combine(AddOns,"Darnast_BPTData");}}
    static string DataFile {get{return Path.Combine(DataDir,"Data.lua");}}
    static string Toc {get{return Path.Combine(DataDir,"Darnast_BPTData.toc");}}
    static void ProbeOutput(){
        string temp=Path.Combine(DataDir,".test-"+Guid.NewGuid().ToString("N")+".tmp");
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose))f.WriteByte(0);
        if(File.Exists(DataFile))Require((File.GetAttributes(DataFile)&FileAttributes.ReadOnly)==0,"Data.lua is read-only.");
    }
    static void CheckOutput(){
        Require(Directory.Exists(AddOns),"The selected AddOns folder is missing.");
        Directory.CreateDirectory(DataDir);
        NoLink(DataDir);
        if(File.Exists(Toc)){
            NoLink(Toc);
            Require(File.ReadAllText(Toc)==Manifest,"Unexpected Darnast_BPTData manifest. Check that folder before continuing.");
        }
        if(File.Exists(DataFile)) {
            NoLink(DataFile);
            using(var f=File.OpenText(DataFile)){
                string header=f.ReadLine();
                Require(header=="Darnast_BPTData={schema=1," || header=="Darnast_BPTData={schema=2,",
                    "Unexpected Data.lua in the import folder.");
            }
        }
    }
    static void Atomic(string path,Action<Stream> write){
        if(File.Exists(path))NoLink(path);
        string tmp=Path.Combine(Path.GetDirectoryName(path),".bpt-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536)){
                write(f);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        } finally {
            if(File.Exists(tmp))File.Delete(tmp);
        }
    }
    static void WriteText(string path,string text){
        Atomic(path,delegate(Stream stream){
            using(var w=new StreamWriter(stream,new UTF8Encoding(false)))w.Write(text);
        });
    }
    const string Alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    sealed class Packed {
        internal byte[] Data=new byte[128];
        internal int Length;
        internal void Add(long n){
            if(Length+8>Data.Length)Array.Resize(ref Data,Data.Length<4096?Data.Length*2:Data.Length+2048);
            while(n>=32){
                Data[Length++]=(byte)Alphabet[(int)(n&31)+32];
                n>>=5;
            }
            Data[Length++]=(byte)Alphabet[(int)n];
        }
    }
    sealed class Table : Dictionary<int,Packed> {
        internal Packed Get(int id){
            Packed a;
            if(!TryGetValue(id,out a))Add(id,a=new Packed());
            return a;
        }
        internal void Write(StreamWriter w){
            var ids=new List<int>(Keys);ids.Sort();
            foreach(int id in ids){
                var a=this[id];
                w.Write("[");w.Write(id);w.Write("]=\"");
                w.Write(Encoding.ASCII.GetString(a.Data,0,a.Length));
                w.WriteLine("\",");
            }
        }
    }
    static string coverage;
    static void Publish(long stamp){
        CheckOutput();
        var items=new Table();var days=new Table();
        long first=stamp-ActiveHours+1;
        char[] mask=new string('0',ActiveHours).ToCharArray();
        int count=0,completed=0;
        for(long d=stamp/24-90;d<=stamp/24;d++){
            bool recent=d>=first/24;
            Day day=ReadDay(d,recent);
            if(day==null)continue;
            if(day.Complete && d<stamp/24){
                foreach(var pair in day.Means){
                    Packed a=days.Get(pair.Key);a.Add(d);a.Add(pair.Value);
                }
                completed++;
            }
            if(!recent)continue;
            foreach(var p in day.Hours){
                if(p.Key<first || p.Key>stamp)continue;
                mask[p.Key-first]='1';count++;
                foreach(var x in p.Value){
                    Packed a=items.Get(x.Id);
                    a.Add(p.Key-first);a.Add(x.Ask);a.Add(x.Stock);
                    a.Add(x.Sold);a.Add(x.Sure);a.Add(x.Isolated?1:0);
                }
            }
        }
        Require(mask[ActiveHours-1]=='1' && items.Count>0,"Missing latest market file. Keeping the previous import.");
        if(!File.Exists(Toc))WriteText(Toc,Manifest);
        Atomic(DataFile,delegate(Stream stream){
            using(var w=new StreamWriter(stream,Encoding.ASCII,65536)){
                w.WriteLine("Darnast_BPTData={schema=2,");
                w.WriteLine("source=\"tk\",region=\""+Region+"\",house="+House+",stamp="+stamp+",hours=\""+new string(mask)+"\",items={");
                items.Write(w);w.WriteLine("},daily={");days.Write(w);w.WriteLine("}}");
            }
        });
        coverage=items.Count+" items  /  "+count+" of 720 hours  /  "+completed+" completed UTC dates.";
    }
}

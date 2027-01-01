// Auction House /latest and /day share the same named hourly fields.
// Only checked numbers can reach the archive. Unknown payload sections such
// as the order book and trades are skipped without building object graphs.
using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;

static partial class Recorder {
    const int MaxItems=100000, MaxId=10000000;
    const long MaxValue=99999999999;
    struct Quote {
        internal int Id;
        internal long Ask, Stock, Sold, Sure; // zero = unknown, counts use +1
        internal bool Isolated;
        internal void Validate(){
            Require(Id>0 && Id<=MaxId && Ask>=0 && Ask<=MaxValue && Stock>=0 && Stock<=MaxValue+1 &&
                Sold>=0 && Sold<=MaxValue+1 && Sure>=0 && Sure<=Sold && (!Isolated || Ask>0),
                "Invalid Auction House values.");
        }
    }
    sealed class Day {
        internal long Date,CheckedThrough=-1;
        internal bool Complete;
        internal readonly Dictionary<int,long> Means=new Dictionary<int,long>();
        internal readonly SortedDictionary<long,Quote[]> Hours=new SortedDictionary<long,Quote[]>();
        internal void Merge(Day other){
            Require(other.Date==Date,"Wrong recovery day.");
            foreach(var p in other.Hours)Hours[p.Key]=p.Value;
            Complete|=other.Complete;
            CheckedThrough=Math.Max(CheckedThrough,other.CheckedThrough);
        }
    }
    static string DateName(long date){
        return DateTimeOffset.FromUnixTimeSeconds(date*86400).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    }
    static long ParseDate(string s){
        return DateTimeOffset.ParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds()/86400;
    }
    sealed class SnapshotIndex {
        internal long First, Last, Stamp;
        internal string ETag;
    }
    // A narrow cursor over the documented numeric format. Read each UTC
    // day independently. No per-number boxing or dictionaries per item.
    sealed class Feed {
        readonly string s;
        int p;
        int ask,ask2,listed,depth,sold,sure;
        internal Feed(string json){s=json;}
        void Space(){
            while(p<s.Length && (s[p]==' '||s[p]=='\r'||s[p]=='\n'||s[p]=='\t'))p++;
        }
        bool Eat(char c){
            Space();
            if(p>=s.Length || s[p]!=c)return false;
            p++;return true;
        }
        void Expect(char c){Require(Eat(c),"Invalid Auction House JSON.");}
        string Name(){
            Expect('"');int a=p;
            while(p<s.Length && s[p]!='"' && s[p]!='\\' && s[p]>=32)p++;
            Require(p-a<=256 && p<s.Length && s[p]=='"',"Invalid market key.");
            return s.Substring(a,p++-a);
        }
        long Integer(long max){
            int start=p;long v=0;
            while(p<s.Length && s[p]>='0' && s[p]<='9'){
                v=10*v+s[p++]-'0';
                if(v>max)throw new InvalidDataException("Market number out of range.");
            }
            Require(p>start && (p==start+1 || s[start]!='0'),"Invalid market number.");
            return v;
        }
        bool Token(string t){
            Space();
            if(String.CompareOrdinal(s,p,t,0,t.Length)!=0)return false;
            p+=t.Length;return true;
        }
        long Value(){
            Space();
            if(p<s.Length && s[p]=='n' && Token("null"))return -1;
            return Integer(MaxValue);
        }
        void Skip(){
            Space();
            Require(p<s.Length,"Missing value.");
            if(s[p]!='[' && s[p]!='{' && s[p]!='"'){
                int start=p;
                while(p<s.Length && s[p]!=',' && s[p]!=']' && s[p]!='}' && s[p]>' ')p++;
                Require(p>start,"Missing field.");
                return;
            }
            int nest=0;
            do {
                Require(p<s.Length,"Incomplete market file.");
                char c=s[p++];
                if(c=='"'){
                    while(p<s.Length && s[p]!='"'){if(s[p]=='\\')p++;p++;}
                    Require(p<s.Length,"Incomplete string.");p++;
                } else if(c=='[' || c=='{'){
                    if(++nest>32)throw new InvalidDataException("Market response nested too deeply.");
                } else if(c==']'||c=='}')nest--;
            }while(nest>0);
        }
        sealed class Fields : Dictionary<string,int> {
            internal int End;
        }
        // Resolve columns and check the market before visiting any items,
        // even if a server changes the order of object members.
        Fields Index(){
            var keys=new Fields();
            Expect('{');
            do {
                string key=Name();Expect(':');Space();
                Require(keys.Count<256,"Too many market fields.");
                keys.Add(key,p);Skip();
            }while(Eat(','));
            Expect('}');keys.End=p;return keys;
        }
        string Text(Fields o,string field){
            p=o[field];string v=Name();Boundary();return v;
        }
        long UtcDay(Fields o,string field){
            p=o[field];
            if(s[p]=='"')return ParseDate(Text(o,field));
            long ms=Integer(9999999999999);Boundary();
            Require(ms%86400000==0,"Incorrect UTC market date.");
            return ms/86400000;
        }
        void Boundary(){
            Space();
            Require(p<s.Length && (s[p]==',' || s[p]=='}'),"Invalid field ending.");
        }
        Fields RootFields(){
            var o=Index();Space();
            Require(p==s.Length && Text(o,"key")==MarketKey,"Incorrect market or trailing data.");
            p=o["f"];Expect('[');
            var names=new List<string>();
            do{
                string name=Name();
                Require(names.Count<128 && !names.Contains(name),"Invalid field list.");
                names.Add(name);
            }while(Eat(','));
            Expect(']');Boundary();
            ask=names.IndexOf("ask");ask2=names.IndexOf("ask2");
            listed=names.IndexOf("listed");depth=names.IndexOf("depth5");
            sold=names.IndexOf("sold");sure=names.IndexOf("sure");
            Require(ask>=0 && listed>=0 && sold>=0,"Unknown hourly format.");
            return o;
        }
        Quote Item(bool flows){
            Expect('"');int id=(int)Integer(MaxId);Expect('"');Expect(':');Expect('[');Expect('[');
            long a=-1,b=-1,q=-1,d=-1,v=-1,c=-1;
            int i=0;
            do{
                if(i==ask)a=Value();
                else if(i==ask2)b=Value();
                else if(i==listed)q=Value();
                else if(i==depth)d=Value();
                else if(i==sold)v=Value();
                else if(i==sure)c=Value();
                else Skip();
                if(++i>128)throw new InvalidDataException("Unexpected hourly fields.");
            }while(Eat(','));
            Expect(']');
            while(Eat(','))Skip();
            Expect(']');
            Require(i>ask && i>listed,"Malformed price observation.");
            if(q==0)a=0;
            // A thin, cheap listing can be real. Flag the point, never replace it.
            var x=new Quote{Id=id,Ask=Math.Max(0,a),Stock=q+1,Sold=flows?v+1:0,Sure=flows?c+1:0,
                Isolated=a>0 && b*10>a*11 && d>0 && d*20<q};
            x.Validate();return x;
        }
        long Snapshot(Fields o,Day day,long max){
            p=o["t"];
            long ms=Integer(9999999999999),h=ms/3600000;Boundary();
            Require(h>=719 && h<=max && h/24==day.Date,"Snapshot time out of range.");
            p=o["dt"];
            long dt=Value();Boundary();
            // Distinguish a measured zero from a comparison spanning multiple hours.
            bool flows=dt>=1800000 && dt<=5400000 && (ms-dt)/3600000==h-1;
            var ids=new HashSet<int>();
            var quotes=new List<Quote>(8192);
            p=o["items"];Expect('{');
            if(!Eat('}')){
                do {
                    var x=Item(flows);
                    Require(ids.Add(x.Id) && ids.Count<=MaxItems,"Invalid or repeated item ID.");
                    quotes.Add(x);
                }while(Eat(','));
                Expect('}');
            }
            Boundary();
            // An empty market response cannot supersede a good cached hour.
            Require(quotes.Count>0,"Empty auction snapshot.");
            day.Hours.Add(h,quotes.ToArray());p=o.End;return h;
        }
        internal Day Latest(long now,out SnapshotIndex index){
            Fields o=RootFields();
            p=o["t"];long h=Integer(9999999999999)/3600000;
            var day=new Day{Date=h/24};
            Snapshot(o,day,now);
            p=o["days"];Fields dates=Index();
            index=new SnapshotIndex{Stamp=h,First=UtcDay(dates,"first"),Last=UtcDay(dates,"last")};
            Require(index.First<=day.Date && index.First<=index.Last && index.Last<=now/24,"Incorrect market date range.");
            return day;
        }
        internal Day History(long date,long stamp){
            Fields o=RootFields();
            Require(UtcDay(o,"day")==date,"Wrong market date.");
            p=o["complete"];
            bool done=Token("true");
            Require(done || Token("false"),"Invalid completion flag.");Boundary();
            var day=new Day{Date=date,Complete=done && date<stamp/24,CheckedThrough=stamp};
            p=o["hours"];Expect('[');
            long prev=0;
            if(!Eat(']')){
                do{
                    Fields hour=Index();
                    long h=Snapshot(hour,day,Math.Max(stamp,Hour));
                    Require(h>prev,"Unordered hourly data.");prev=h;
                }while(Eat(','));
                Expect(']');
            }
            Boundary();
            // The current-day file can lag behind /latest. Retry its tail
            // next hour while leaving gaps inside the returned range alone.
            if(date==stamp/24)day.CheckedThrough=Math.Min(stamp,prev<0?date*24-1:prev);
            return day;
        }
    }
}

// Build with tests/windows_upgrade.py. No live profiles, networking or actual startup.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
class TestRecorder {
    public static readonly string Temp=Path.GetFullPath("Mock");
    [STAThread] static void Main(){Recorder.Fixture();}
}
static partial class Recorder {
    static void CheckThat(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Reject(Action a){try{a();}catch{return;}throw new Exception("Expected rejection");}
#if OLD
    static string TestSnapshot(long hour,int price){
        return "{\"region\":\"eu\",\"house\":113,\"faction\":\"horde\",\"set\":\"A\",\"label\":\"PvP\",\"ts\":"+(hour*3600)+",\"fields\":[\"id\",\"mkt\",\"bkey\",\"qty\"],\"rows\":[[13463,"+price+",\"\",7],[11176,98,\"\",12]]}";
    }
    static void Populate(){
        Directory.CreateDirectory(Home);
        var dest=Directory.CreateDirectory(Path.GetFullPath("Wow/Interface/AddOns")).FullName;
        SetMarket("eu",113);SelectDestination(dest);CheckOutput();ProbeOutput();FirstArchive(null);
        File.WriteAllLines(Path.Combine(Home,"setup.txt"),new[]{Region,House.ToString(),dest},Encoding.UTF8);
        File.AppendAllText(Path.Combine(Root,"Items.txt"),"\r\n8000001\r\n");
        Load(Hour);Full(Parse(TestSnapshot(Hour-1,120)),Hour);Save();ExportPrices();ExportDemand(new Book(),Hour);
        CheckThat(File.ReadAllText(DataFile).Contains(",13463:120:7,"),"old export");
        File.WriteAllText(Path.Combine(Root,"RecorderStatus.txt"),"Stopped yesterday\r\nLast check\r\nBetter Price Tracker 2.4.0   /   EU PvP Horde");
    }
    internal static void Fixture(){
        CheckThat(Home==Path.GetFullPath("Mock"),"old isolated");
        Populate();
    }
#else
    static bool ClickWelcome(SignIn shown,bool existing,bool cancel,out bool enabled){
        using(var timer=new Timer{Interval=100}){
            timer.Tick+=delegate{
                timer.Stop();
                Form f=Application.OpenForms[0];
                CheckThat(f.Text.Contains(Release),"caption");
                var box=f.Controls.OfType<CheckBox>().Single();
                CheckThat(box.Checked==(shown.FileName!=null),"opt-in default");
                if(cancel)f.CancelButton.PerformClick();else f.AcceptButton.PerformClick();
            };
            timer.Start();return Welcome(shown,existing,out enabled);
        }
    }
    // Drive the regular entry point with real setup forms. The fixture uses
    // only its own profile and Start folder. Suppress provider polls and shell UI.
    static void RunFlow(string mode){
        bool silent=mode=="background",fresh=mode=="install";
        nextCheck=long.MaxValue;
        string welcome="Start at Windows sign-in";
        int step=silent?2:0,ticks=0;
        if(!silent && !fresh){
            CheckThat(Setup(true,false),"load old profile");
            Directory.CreateDirectory(StartupFolder);
            MakeLink(Path.GetFullPath("Downloads/2.4.0 (1)/BPTRecorder.exe"));
        }
        using(var pulse=new Timer{Interval=90}){
            pulse.Tick+=delegate{
                CheckThat(++ticks<80,"hung "+mode+" "+step);
                if(step==2){
                    if(tray==null||tray.ContextMenuStrip==null)return;
                    CheckThat(Application.OpenForms.Count==0 && !NeedsWelcome(),"no extra wizard");
                    CheckThat(ReadSignIn().Current && File.Exists(Path.Combine(Root,"Hourly.lua"))==!fresh,"applied selection");
                    CheckThat(fresh || Directory.GetDirectories(BackupFolder).Length==1,"one backup");
                    step=3;pulse.Stop();
                    tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(x=>x.Text=="Exit recorder").PerformClick();
                    return;
                }
                if(Application.OpenForms.Count==0)return;
                Form f=Application.OpenForms[0];
                if(step==0){
                    var box=f.Controls.OfType<CheckBox>().Single(x=>x.Text==welcome);
                    CheckThat(box.Checked==!fresh,"preselection");
                    box.Checked=true;
                    step=fresh?4:1;
                }else if(step==4){
                    f.Controls.OfType<TextBox>().Single().Text=Directory.CreateDirectory(Path.GetFullPath("Wow/Interface/AddOns")).FullName;
                    var markets=f.Controls.OfType<ComboBox>().Single();
                    CheckThat(markets.Items.Count==16 && markets.Items.Cast<string>().Distinct().Count()==16,"all 16 market choices");
                    foreach(string region in new[]{"EU","US"})foreach(string market in new[]{"RP Alliance (119)","RP Horde (120)","RP-PvP Alliance (123)","RP-PvP Horde (124)"})
                        CheckThat(markets.Items.Contains(region+" "+market),"roleplay market "+region+" "+market);
                    markets.SelectedItem="US RP-PvP Horde (124)";
                    step=1;
                }else{
                    CheckThat(f.Controls.OfType<Label>().Any(x=>x.Text.Contains("On for this recorder")),"confirmation");
                    step=2;
                }
                f.AcceptButton.PerformClick();
            };
            pulse.Start();
            CheckThat(Main(new[]{silent?"/background":"/welcome"})==0 && step==3,"full session");
            CheckThat(Setup(true,false) && Key==(fresh?"US124":"EU113"),"saved market after wizard");
        }
        Console.WriteLine("PASS integrated "+mode+" wizard, sign-in, tray exit");
    }
    static void MakeLink(string target){
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic old=shell.CreateShortcut(OldLink);
        old.TargetPath=target;
        old.WorkingDirectory=Root;
        old.Arguments="/background";
        old.Description="Darnast Better Price Tracker - Umbral Market";
        old.Save();
    }
    internal static void Fixture(){
        CheckThat(Home==Path.GetFullPath("Mock") && StartupFolder==Path.GetFullPath("Mock/Test Startup") &&
            BackupFolder==Path.GetFullPath("Mock/Test Backups"),"confined");
        string[] args=Environment.GetCommandLineArgs();
        if(args.Length>1){RunFlow(args[1]);return;}
        Directory.CreateDirectory(Home);Directory.CreateDirectory(StartupFolder);
        bool enabled;
        if(!ExistingProfile()){
            CheckThat(BackupProfile()==null,"fresh has no backup");
            CheckThat(ClickWelcome(ReadSignIn(),false,false,out enabled)&&!enabled,"new install");
            using(var timer=new Timer{Interval=100}){
                timer.Tick+=delegate{
                    timer.Stop();
                    Form f=Application.OpenForms[0];
                    f.Controls.OfType<TextBox>().Single().Text=Directory.CreateDirectory(Path.GetFullPath("Wow/Interface/AddOns")).FullName;
                    f.Controls.OfType<ComboBox>().Single().SelectedIndex=0;
                    f.AcceptButton.PerformClick();
                };
                timer.Start();CheckThat(Setup(false,false)&&Key=="EU110","clean wizard");
            }
            ApplySignIn(ReadSignIn(),enabled);
            CheckThat(!File.Exists(ManagedLink)&&Setup(true,false),"clean restart");
            ApplySignIn(ReadSignIn(),true);
            CheckThat(ReadSignIn().Current,"fresh opt in");
            ApplySignIn(ReadSignIn(),false);
            CheckThat(!File.Exists(ManagedLink),"opt out");
            Console.WriteLine("PASS fresh wizard, market, opt-in, opt-out, quiet restart");return;
        }
        CheckThat(Setup(true,false) && Key=="EU113" && SavedVersion()=="2.4.0","saved setup");
        string oldPrices=Path.Combine(Root,"Hourly.lua");
        var saved=File.ReadAllBytes(oldPrices);
        var cfg=File.ReadAllBytes(Path.Combine(Home,"setup.txt"));
        var Lists=new[]{"Items.txt","Alchemy.txt","Enchanting.txt"};
        var lists=Lists.Select(x=>File.ReadAllText(Path.Combine(Root,x))).ToArray();
        CheckThat(ClickWelcome(ReadSignIn(),true,false,out enabled)&&!enabled,"preserve off");
        using(var guard=AcquireProfile(false)){
            CheckThat(guard!=null && AcquireProfile(false)==null,"locked");
        }
        using(var guard=AcquireProfile(false)){
            CheckThat(guard!=null,"retry");
            string old=Path.GetFullPath("Downloads/2.4.0 (1)/BPTRecorder.exe");
            MakeLink(old);
            byte[] original=File.ReadAllBytes(OldLink);
            SignIn state=ReadSignIn();
            CheckThat(!state.Current && state.Version=="2.4.0" && state.Target==old,"identify 2.4");
            CheckThat(!ClickWelcome(state,true,true,out enabled),"cancel");
            CheckThat(ClickWelcome(state,true,false,out enabled)&&enabled,"preserve on");
            File.WriteAllText(BackupFolder,"blocked");
            Reject(delegate{ BackupProfile(); });File.Delete(BackupFolder);
            CheckThat(original.SequenceEqual(File.ReadAllBytes(OldLink)) && !File.Exists(ManagedLink),"cancel and failed backup");
            string other=Directory.CreateDirectory(Path.Combine(Home,"US110","BPT-History-US110")).FullName;
            File.WriteAllText(Path.Combine(other,"BPT110-502000.csv.gz"),"cold");
            File.WriteAllText(Path.Combine(Home,"US110","DailyPrices-v1.bin"),"daily");
            File.WriteAllText(Path.Combine(Home,"US110","PriorityGroups.txt"),"priority");
            var copy=BackupProfile();
            CheckThat(File.ReadAllBytes(Path.Combine(copy,Key,"Hourly.lua")).SequenceEqual(saved),"backup hours");
            CheckThat(File.ReadAllText(Path.Combine(copy,"US110","BPT-History-US110","BPT110-502000.csv.gz"))=="cold" &&
                File.ReadAllText(Path.Combine(copy,"US110","PriorityGroups.txt"))=="priority" &&
                File.ReadAllText(Path.Combine(copy,"US110","DailyPrices-v1.bin"))=="daily","all markets");
            ApplySignIn(state,enabled);
            CheckThat(!File.Exists(OldLink) && ReadSignIn().Current && Directory.GetFiles(StartupFolder).Length==1,"transfer once");
            CheckThat(ReadSignIn().Target==Application.ExecutablePath,"permanent folder");
            Reject(delegate{ ApplySignIn(state,false); });
            File.Move(old,old+".removed");
            CheckThat(ReadSignIn().Current && Setup(true,false) && File.Exists(oldPrices),"no Downloads dependency");
            ApplySignIn(ReadSignIn(),false);
            MakeLink(old);
            CheckThat(ReadSignIn().Version==null,"missing old exe");
            ApplySignIn(ReadSignIn(),false);
            MakeLink(Path.GetFullPath("Unrelated.exe"));
            Reject(delegate{ReadSignIn();});CheckThat(File.Exists(OldLink),"foreign link");
            File.Delete(OldLink);
            string portable=Path.GetFullPath("Downloads/2.5.0 Portable/BPTRecorder.exe");
            MakeLink(portable);
            CheckThat(ReadSignIn().Version=="2.5.0","portable");
            ApplySignIn(ReadSignIn(),true);
            CheckThat(ReadSignIn().Current && !File.Exists(OldLink),"portable upgrade");
            Console.WriteLine("PASS 2.4.0 and Portable links, cancel, blocked backup, archive lock, two markets, deleted Downloads, changed/foreign shortcuts");
            CheckThat(File.ReadAllText(Path.Combine(Root,"Items.txt")).Contains("8000001"),"original list");
            CheckThat(saved.SequenceEqual(File.ReadAllBytes(oldPrices)) && cfg.SequenceEqual(File.ReadAllBytes(Path.Combine(Home,"setup.txt"))),"profile preservation");
            var day=new Day{Date=Hour/24};
            day.Hours.Add(Hour,new[]{new Quote{Id=13463,Ask=130,Stock=8}});
            SaveDay(day);Publish(Hour);
            var output=File.ReadAllText(DataFile);
            CheckThat(output.StartsWith("Darnast_BPTData={schema=2,") && output.Contains("[13463]=") &&
                saved.SequenceEqual(File.ReadAllBytes(oldPrices)),"new game export preserves older archive");
            CheckThat(lists.SequenceEqual(Lists.Select(x=>File.ReadAllText(Path.Combine(Root,x)))),"custom list");
            using(var timer=new Timer{Interval=100}){
                timer.Tick+=delegate{timer.Stop();var f=Application.OpenForms[0];
                    CheckThat(f.Controls.OfType<Label>().Any(x=>x.Text.Contains("All listed items")),"confirmation");f.AcceptButton.PerformClick();};
                timer.Start();ShowStarted(copy);
            }
            Console.WriteLine("PASS previous archives, settings, new simulated market hour, schema 2 import, confirmation");
        }
    }
#endif
}

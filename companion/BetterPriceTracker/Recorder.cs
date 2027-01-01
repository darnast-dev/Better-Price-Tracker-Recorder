// Better Price Tracker 3.0.0 - standalone .NET Framework 4.8 companion.
// Market data by https://auctionhouse.tk.gg/data/
using System;
using System.IO;
using System.Text;
using System.Net;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;

[assembly:System.Reflection.AssemblyVersion("3.0.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("3.0.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("3.0.0")]
[assembly:System.Reflection.AssemblyProduct("Better Price Tracker")]
[assembly:System.Reflection.AssemblyCompany("Darnast")]
[assembly:System.Reflection.AssemblyDescription("Windows recorder for Better Price Tracker")]

static partial class Recorder {
    const string Title="Better Price Tracker";
    const int ActiveHours=720;
    static string Health {get{return Path.Combine(Root,"RecorderStatus.txt");}}
    static string Cold {get{return Path.Combine(Root,"BPT-History-"+Key);}}
    static long nextCheck;
    static readonly Random jitter=new Random();
    static readonly System.Threading.ManualResetEvent Stop=new System.Threading.ManualResetEvent(false);
    static volatile string report="Checking Auction House...",issue;
    static NotifyIcon tray;
    // The app owns one copy for the lifetime of the tray and its dialogs.
    static Icon bookIcon;
    static Icon BookIcon {
        get {
            if(bookIcon==null){
                using(var data=typeof(Recorder).Assembly.GetManifestResourceStream("BetterPriceTracker.ico"))
                using(var icon=new Icon(data,SystemInformation.SmallIconSize))
                    bookIcon=(Icon)icon.Clone();
            }
            return bookIcon;
        }
    }
    static FileStream OpenArchiveLock(){
        try{
            return new FileStream(Path.Combine(Home,"Recorder.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }catch(IOException ex){
            int code=ex.HResult&65535;
            if(code!=32 && code!=33)throw;
            return null;
        }
    }
    static bool busy;
    static long Now { get {return DateTimeOffset.UtcNow.ToUnixTimeSeconds();} }
    static long Hour { get {return Now/3600;} }
    static string Local(long h){return DateTimeOffset.FromUnixTimeSeconds(h*3600).ToLocalTime().ToString("dd MMM HH:mm");}
    static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
    static void Backoff(WebException error){
        var reply=error.Response;
        if(reply==null)return;
        using(reply){
            int seconds;
            DateTimeOffset date;
            string header=reply.Headers["Retry-After"];
            if(int.TryParse(header,out seconds))nextCheck=Math.Max(nextCheck,Now+seconds);
            else if(DateTimeOffset.TryParse(header,out date))nextCheck=Math.Max(nextCheck,date.ToUnixTimeSeconds());
        }
    }
    static void Status(string message){
        report=Title+" "+Release+"   /   "+Label+"   /   "+DateTime.Now.ToString("dd MMM HH:mm:ss")+
            "\r\n"+message+"\r\nNext check around "+DateTimeOffset.FromUnixTimeSeconds(nextCheck).ToLocalTime().ToString("dd MMM HH:mm")+
            "\r\nPrices and estimated sales by auctionhouse.tk.gg. Times above are local."+
            "\r\nAll items sync automatically. Use /reload after sync. Earlier price archives stay separate.";
        try{WriteText(Health,report);}catch(Exception e){issue=e.Message;report+="\r\nCannot save status. "+issue;}
    }
    static string TimerPath {get{return Path.Combine(Root,"AuctionHouseRetry.txt");}}
    static void Check(){
        issue=null;
        try{
            long after;
            if(File.Exists(TimerPath)){
                NoLink(TimerPath);
                Require(long.TryParse(File.ReadAllText(TimerPath),out after) && after>=0 && after<253402300799L,
                    "Invalid Auction House timer. Check your archive.");
                if(after>Now){
                    nextCheck=after;
                    var last=ReadIndex();
                    if(last!=null){
                        Publish(last.Stamp);
                        Status("Using cached prices. Latest full snapshot  "+Local(last.Stamp)+"\r\n"+coverage+
                            "\r\nHistory may be partial until the next successful check.");
                    }else Status("Waiting for the next provider check.");
                    return;
                }
            }
            // Save the budget before I/O so closing and restarting cannot over-poll.
            nextCheck=Now+3600+jitter.Next(60);
            WriteText(TimerPath,nextCheck.ToString(CultureInfo.InvariantCulture));
            SyncMarket();
        }catch(Exception ex){
            issue=ex.Message;
            if(ex is WebException)Backoff((WebException)ex);
            nextCheck=Math.Max(nextCheck,Now+3600);
            try{WriteText(TimerPath,nextCheck.ToString(CultureInfo.InvariantCulture));}
            catch(Exception){issue+=" Could not record the next check.";}
            Status("Sync paused. "+issue+"\r\nLast successful import retained.");
        }
    }
    static async void Sync(){
        if(busy || Now<nextCheck || Stop.WaitOne(0))return;
        busy=true;tray.Text=Title+" - updating";
        try{await Task.Run((Action)Check);}
        catch(Exception ex){issue=ex.Message;report="Update failed. "+issue;}
        busy=false;
        if(Stop.WaitOne(0)){Application.Exit();return;}
        tray.Text=Title+(issue==null?" - recording":" - check status");
    }
    static void ShowStatus(){
        using(var window=new Form{Icon=BookIcon,Text=Title+" "+Release+" - Recorder status",Width=680,Height=410,StartPosition=FormStartPosition.CenterScreen}){
            string signIn="Windows sign-in shortcut: "+StartupLabel()+"\r\n";
            var box=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Text=signIn+report,Font=SystemFonts.MessageBoxFont};
            box.Select(0,0);
            window.Controls.Add(box);
            using(var pulse=new Timer{Interval=2000}){
                pulse.Tick+=delegate{string s=signIn+report;if(box.Text!=s){box.Text=s;box.Select(0,0);}};
                pulse.Start();window.ShowDialog();
            }
        }
    }
    [STAThread] static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        bool once=args.Length>0 && args[0]=="/once";
        bool silent=args.Length>0 && args[0]=="/background";
        try{
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Directory.CreateDirectory(Home);NoLink(Home);
            using(var guard=AcquireProfile(!once && !silent)){
                if(guard==null)return once?2:0;
                bool guide=!once && !silent && (NeedsWelcome() || (args.Length>0 && args[0]=="/welcome"));
                string backup=null;
                SignIn previous=null;
                bool enabled=false;
                if(guide){
                    previous=ReadSignIn();
                    if(!Welcome(previous,ExistingProfile(),out enabled))return 0;
                    try{backup=BackupProfile();}
                    catch(Exception ex){throw new IOException("Backup failed. Your original profile and startup are unchanged. Free up space or check permissions and reopen from Start.\r\n"+ex.Message,ex);}
                }
                if(!Setup(once || silent,args.Length>0 && args[0]=="/setup"))return once || silent ? 1 : 0;
                if(guide){
                    ApplySignIn(previous,enabled);
                    File.WriteAllText(WelcomeFile,Release);
                }
                if(once){
                    Check();
                    return issue==null?0:1;
                }
                using(tray=new NotifyIcon()){
                    var menu=new ContextMenuStrip();
                    menu.Items.Add("Status and coverage",null,delegate{ShowStatus();});
                    menu.Items.Add("Open market archive",null,delegate{System.Diagnostics.Process.Start(Root);});
                    menu.Items.Add("Change market or AddOns folder...",null,delegate{
                        if(MessageBox.Show("Stop this session and reopen setup? Your existing market archive will be kept.",Title,MessageBoxButtons.OKCancel)==DialogResult.OK){
                            changeSettings=true;Stop.Set();if(!busy)Application.Exit();else tray.Text=Title+" - saving";
                        }
                    });
                    menu.Items.Add("Data by Auction House",null,delegate{System.Diagnostics.Process.Start("https://auctionhouse.tk.gg/data/");});
                    var startup=menu.Items.Add("Start at Windows sign-in",null,delegate{ToggleStartup();}) as ToolStripMenuItem;
                    menu.Opening+=delegate{
                        startup.Text="Start at Windows sign-in";
                        try{
                            var state=ReadSignIn();
                            startup.Checked=state.Current;
                            if(!state.Current && state.FileName!=null)startup.Text="Review previous sign-in shortcut...";
                        }catch{startup.Checked=false;startup.Text="Check sign-in problem...";}
                    };
                    menu.Items.Add("Exit recorder",null,delegate{Stop.Set();if(!busy)Application.Exit();else tray.Text=Title+" - saving";});
                    tray.Icon=BookIcon;tray.Text=Title+" - checking";
                    tray.ContextMenuStrip=menu;
                    tray.DoubleClick+=delegate{ShowStatus();};

                    tray.Visible=true;
                    using(var timer=new Timer{Interval=silent?jitter.Next(15000,120000):1000}){
                        timer.Tick+=delegate{timer.Interval=30000;Sync();};
                        timer.Start();
                        if(guide)ShowStarted(backup);
                        else if(!silent)tray.ShowBalloonTip(5000,Title,issue??(Release+" is running. Double-click the green book for status."),ToolTipIcon.Info);
                        if(!Stop.WaitOne(0) || busy)Application.Run();
                    }
                    tray.Visible=false;
                    try{WriteText(Health,"Stopped "+DateTime.Now+"\r\nLast check\r\n"+report);}catch(IOException){}
                }
            }
            if(changeSettings)System.Diagnostics.Process.Start(Application.ExecutablePath,"/setup");
            return 0;
        }catch(Exception ex){
            if(!once && !silent)MessageBox.Show("Recorder setup could not finish. Reopen Better Price Tracker Recorder from Start to retry.\r\n"+ex.Message,Title);
            return 2;
        }finally{if(bookIcon!=null)bookIcon.Dispose();}
    }
}




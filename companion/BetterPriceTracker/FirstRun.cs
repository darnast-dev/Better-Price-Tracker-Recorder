using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Text;

static partial class Recorder {
    const string Release="3.0.0";
    const string LinkNote="Darnast Better Price Tracker Recorder";
    const string LegacyLinkNote="Darnast Better Price Tracker - Umbral Market";
#if BPT_TEST
    static string StartupFolder { get { return Path.Combine(Home,"Test Startup"); } }
    static string BackupFolder { get { return Path.Combine(Home,"Test Backups"); } }
#else
    static string StartupFolder { get { return Environment.GetFolderPath(Environment.SpecialFolder.Startup); } }
    static string BackupFolder { get { return Path.Combine(Path.GetDirectoryName(Home),"BetterPriceTracker-Backups"); } }
#endif
    static string ManagedLink { get { return Path.Combine(StartupFolder,"Darnast Better Price Tracker Recorder.lnk"); } }
    static string OldLink { get { return Path.Combine(StartupFolder,"Darnast Better Price Tracker.lnk"); } }
    static string WelcomeFile { get { return Path.Combine(Home,"WindowsSetup.txt"); } }
    static bool NeedsWelcome(){
        return !File.Exists(WelcomeFile) || File.ReadAllText(WelcomeFile).Trim()!=Release;
    }
    sealed class SignIn {
        internal string FileName,Target,Version;
        internal bool Current;
        internal string Description {
            get {
                if(Current)return "On for this recorder";
                if(FileName==null)return "Off";
                return "Points to "+(Version ?? "an earlier copy");
            }
        }
    }
    static SignIn InspectLink(string path){
        NoLink(path);
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(path);
        string target=link.TargetPath;
        const string conflict="An unrecognized startup shortcut was left alone. Check the shortcut in your Windows Startup folder first.";
        Require(!String.IsNullOrEmpty(target) && Regex.IsMatch(target,@"^[a-zA-Z]:\\") &&
            Path.GetFileName(target).Equals("BPTRecorder.exe",StringComparison.OrdinalIgnoreCase) &&
            (string)link.Arguments=="/background" && ((string)link.Description==LinkNote || (string)link.Description==LegacyLinkNote),conflict);
        var state=new SignIn{FileName=path,Target=target};
        bool same=string.Equals(target,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);
        state.Current=same && path==ManagedLink;
        if(same)state.Version=Release;
        else if(File.Exists(target)){
            NoLink(target);
            var info=FileVersionInfo.GetVersionInfo(target);
            Require(info.ProductName==Title && info.CompanyName=="Darnast" && (info.FileMajorPart==2 || info.FileMajorPart==3),conflict);
            Require(new Version(info.FileVersion)<=new Version(Release+".0"),"This shortcut belongs to a newer recorder. Open that version instead.");
            state.Version=new Version(info.FileVersion).ToString(3);
        }
        return state;
    }
    static SignIn ReadSignIn(){
        Require(Path.IsPathRooted(StartupFolder),"Windows Startup folder is unavailable.");
        bool old=File.Exists(OldLink),current=File.Exists(ManagedLink);
        Require(!old || !current,"There are two recorder shortcuts in Windows Startup. Check both before changing sign-in.");
        return old ? InspectLink(OldLink) : current ? InspectLink(ManagedLink) : new SignIn();
    }
    // Called only after the user has reviewed the current target and confirmed.
    static void ApplySignIn(SignIn shown,bool enabled){
        var state=ReadSignIn();
        Require(state.FileName==shown.FileName && state.Target==shown.Target,
            "Windows startup changed during setup. Reopen the recorder and review it again.");
        if(!enabled){
            if(state.FileName!=null)File.Delete(state.FileName);
            return;
        }
        if(state.Current)return;
        Directory.CreateDirectory(StartupFolder);
        string temp=Path.Combine(Home,"Shortcut-"+Guid.NewGuid().ToString("N")+".lnk");
        try{
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=shell.CreateShortcut(temp);
            link.TargetPath=Application.ExecutablePath;
            link.WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath);
            link.Arguments="/background";
            link.Description=LinkNote;
            link.Save();
            Require(InspectLink(temp).Target==Application.ExecutablePath,"Could not verify the new sign-in shortcut.");
            if(state.FileName==ManagedLink)File.Replace(temp,ManagedLink,null);
            else {
                File.Move(temp,ManagedLink);
                try{
                    Require(InspectLink(ManagedLink).Current,"Check the sign-in shortcut.");
                    if(state.FileName!=null)File.Delete(state.FileName);
                }catch{File.Delete(ManagedLink);throw;}
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void ToggleStartup(){
        try{
            var state=ReadSignIn();
            bool want=!state.Current;
            string question=want ? "Start "+Release+" at Windows sign-in?" : "Turn off automatic startup? Recording continues until you exit.";
            if(state.FileName!=null && want)question+="\r\nThis replaces the sign-in shortcut for "+(state.Version??"your earlier recorder")+".";
            if(MessageBox.Show(question,Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            ApplySignIn(state,want);
            MessageBox.Show(want?"Windows sign-in is set up for "+Release+".":"Windows sign-in is off. Open Better Price Tracker Recorder from Start to record.",Title);
        }catch(Exception ex){MessageBox.Show(ex.Message,Title);}
    }
    static string StartupLabel(){
        try{return ReadSignIn().Description;}catch{return "Check the startup shortcut in the tray menu";}
    }
    static string[] MarketFolders(){
        return Array.FindAll(Directory.GetDirectories(Home),p=>KnownMarketKey(Path.GetFileName(p)));
    }
    static bool ExistingProfile(){
        return File.Exists(Path.Combine(Home,"setup.txt")) || MarketFolders().Length>0;
    }
    // Only data owned by the recorder. No junctions, executables, game folders or live locks.
    static string BackupProfile(){
        if(!ExistingProfile())return null;
        NoLink(Home);
        Directory.CreateDirectory(BackupFolder);
        NoLink(BackupFolder);
        string name="Before-"+Release+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
        string final=Path.Combine(BackupFolder,name), stage=final+".partial";
        Directory.CreateDirectory(stage);
        foreach(string file in new[]{"setup.txt","setup.txt.bak","WindowsSetup.txt"}){
            string src=Path.Combine(Home,file);
            if(File.Exists(src))CopySafe(src,Path.Combine(stage,file));
        }
        foreach(string dir in MarketFolders()){
            NoLink(dir);
            string key=Path.GetFileName(dir),dest=Path.Combine(stage,key);
            Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(dir)){
                if(Regex.IsMatch(file,@"\.(lua|txt|bak|bin|gz)$",RegexOptions.IgnoreCase))
                    CopySafe(file,Path.Combine(dest,Path.GetFileName(file)));
            }
            string cold=Path.Combine(dir,"BPT-History-"+key);
            if(!Directory.Exists(cold))continue;
            NoLink(cold);
            string to=Path.Combine(dest,Path.GetFileName(cold));
            Directory.CreateDirectory(to);
            foreach(string file in Directory.GetFiles(cold))
                if(file.EndsWith(".gz",StringComparison.OrdinalIgnoreCase))CopySafe(file,Path.Combine(to,Path.GetFileName(file)));
        }
        Directory.Move(stage,final);
        return final;
    }
    static FileStream AcquireProfile(bool interactive){
        for(;;){
            var guard=OpenArchiveLock();
            if(guard!=null || !interactive)return guard;
            string msg="A recorder is already running. Only one can write your history.\r\n\r\n"+
                "Updating? Right-click the old recorder in the Windows tray (check hidden icons), choose Exit recorder, then Retry. Leave its sign-in setting alone.\r\n\r\n"+
                "Already using this version? Choose Cancel and double-click the green book for status.";
            if(MessageBox.Show(msg,Title+" "+Release,MessageBoxButtons.RetryCancel,MessageBoxIcon.Information)!=DialogResult.Retry)return null;
        }
    }
    static Form Guide(string heading,string description){
        var f=new Form{Text=Title+" Recorder   |   "+Release,Icon=BookIcon,StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new Size(550,310),BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,
            Font=new Font("Segoe UI",10),AutoScaleMode=AutoScaleMode.Dpi,MaximizeBox=false,MinimizeBox=false};
        var header=new Panel{BackColor=Color.FromArgb(20,49,42),Left=0,Top=0,Width=550,Height=72};
        var image=new PictureBox{Left=20,Top=14,Width=44,Height=44,SizeMode=PictureBoxSizeMode.Zoom};
        using(var data=typeof(Recorder).Assembly.GetManifestResourceStream("BetterPriceTracker.ico"))
        using(var icon=new Icon(data,48,48))image.Image=icon.ToBitmap();
        f.Disposed+=delegate{image.Image.Dispose();};
        header.Controls.Add(image);
        header.Controls.Add(new Label{Left=78,Top=18,Width=462,Height=40,Text=heading,Font=new Font("Segoe UI",15,FontStyle.Bold),ForeColor=Color.FromArgb(255,232,180)});
        f.Controls.Add(header);
        f.Controls.Add(new Label{Left=22,Top=89,Width=506,Height=82,Text=description,UseMnemonic=false});
        return f;
    }
    static Button GuideButton(Form f,string text,DialogResult result,int x,int width){
        var button=new Button{Text=text,Left=x,Top=257,Width=width,Height=34,DialogResult=result,UseVisualStyleBackColor=true};
        f.Controls.Add(button);
        return button;
    }
    static string SavedVersion(){
        string config=Path.Combine(Home,"setup.txt");
        if(!File.Exists(config))return "";
        string[] saved=File.ReadAllLines(config);
        if(saved.Length!=3)return "";
        string key=saved[0].ToUpperInvariant()+saved[1];
        if(!KnownMarketKey(key))return "";
        string path=Path.Combine(Home,key,"RecorderStatus.txt");
        if(!File.Exists(path))return "";
        using(var reader=File.OpenText(path)){
            string line;
            for(int i=0;i<3 && (line=reader.ReadLine())!=null;i++){
                var match=Regex.Match(line,@"^Better Price Tracker ([23]\.\d+\.\d+(?: Portable)?)\s");
                if(match.Success)return match.Groups[1].Value;
            }
        }
        return "";
    }
    static bool Welcome(SignIn previous,bool existing,out bool enabled){
        string old=previous.FileName==null?"Windows sign-in is currently off.":previous.Current?"Windows already starts this version.":
            "Windows points to "+(previous.Version??"an earlier copy")+". Confirm below to replace its shortcut.";
        string prompt=existing?"Your earlier data stays separate. We’ll back it up before starting the new Auction House archive. Update the addon before using this version.":"Next, choose your WoW Forever AddOns folder and market.";
        string from=existing?SavedVersion():"";
        string header=from!="" && from!=Release?"Update "+from+" to "+Release:existing?"Set up "+Release:"Set up your recorder";
        using(var f=Guide(header,prompt+"\r\n"+old)){
            var box=new CheckBox{Left=22,Top=171,Width=500,Height=30,Font=new Font("Segoe UI",11,FontStyle.Bold),
                Text="Start at Windows sign-in",Checked=previous.FileName!=null};
            var hint=new Label{Left=42,Top=205,Width=483,Height=46};
            EventHandler update=delegate{
                hint.Text=box.Checked?"Run in the tray when you sign in, even with WoW closed.":
                    (previous.FileName!=null?"Remove the recorder shortcut. ":"")+"Open the recorder from Start after signing in to resume recording.";
            };
            box.CheckedChanged+=update;update(null,null);
            f.Controls.Add(box);f.Controls.Add(hint);
            f.AcceptButton=GuideButton(f,existing?"Update and start":"Continue",DialogResult.OK,244,170);
            f.CancelButton=GuideButton(f,"Cancel",DialogResult.Cancel,422,106);
            bool ok=f.ShowDialog()==DialogResult.OK;
            enabled=box.Checked;
            return ok;
        }
    }
    static void ShowStarted(string backup){
        string note=Label+"     |     Sign-in shortcut: "+StartupLabel()+"\r\n"+
            "All listed items sync automatically. Check status for coverage." +
            "\r\n"+(backup!=null?"Your previous recorder data was backed up.":"Your settings are saved in your Windows profile.");
        using(var f=Guide("Recorder "+Release+" is running",note)){
            var status=new Label{Left=22,Top=172,Width=510,Height=74};
            Action refresh=delegate{
                status.Text=(issue!=null?"Price feed needs attention. Open Status and coverage.":"Double-click the green book in the tray to check the latest sync.")+
                    "\r\nClosing this window keeps recording in the background.";
            };
            refresh();f.Controls.Add(status);
            if(backup!=null){
                var open=GuideButton(f,"Open backup",DialogResult.None,22,148);
                open.Click+=delegate{try{Process.Start(backup);}catch(Exception ex){MessageBox.Show(ex.Message,Title);}};
            }
            var details=GuideButton(f,"Status and coverage",DialogResult.None,198,184);
            details.Click+=delegate{ShowStatus();};
            f.AcceptButton=f.CancelButton=GuideButton(f,"Done",DialogResult.OK,392,136);
            using(var pulse=new Timer{Interval=1000}){
                pulse.Tick+=delegate{refresh();};pulse.Start();f.ShowDialog();
            }
        }
    }
}

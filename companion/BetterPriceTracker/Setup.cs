using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

static partial class Recorder {
    static string AddOns,Root,Region;
    static int House;
    static bool changeSettings;
#if BPT_TEST
    static string Home {get{return TestRecorder.Temp;}}
#else
    static string Home {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Darnast","BetterPriceTracker");}}
#endif
    // Keep this list aligned with https://auctionhouse.tk.gg/data/ market keys.
    // Both roleplay Alliance IDs are higher than the original Horde IDs.
    // Keep an explicit allowlist. Group 3 and neutral houses are not supported.
    sealed class RealmMarket {
        public readonly string Name;
        public readonly int Alliance,Horde;
        public RealmMarket(string name,int alliance,int horde){
            Name=name;Alliance=alliance;Horde=horde;
        }
        public string Describe(string region,int house){
            return region.ToUpperInvariant()+" "+Name+" "+(house==Alliance?"Alliance":"Horde")+" ("+house+")";
        }
    }
    static readonly RealmMarket[] Markets={
        new RealmMarket("PvP",110,113),
        new RealmMarket("Normal",111,114),
        new RealmMarket("RP",119,120),
        new RealmMarket("RP-PvP",123,124)
    };
    static RealmMarket selectedMarket;
    static bool KnownMarketKey(string key){
        if(key.Length!=5 || (key.Substring(0,2)!="EU" && key.Substring(0,2)!="US"))return false;
        string id=key.Substring(2);
        return Array.Exists(Markets,m=>id==m.Alliance.ToString() || id==m.Horde.ToString());
    }
    static string Key {get{return Region.ToUpperInvariant()+House;}}
    static string Label {get{return selectedMarket.Describe(Region,House);}}
    static string MarketKey {get{return Region+"-2-"+House;}}
    static void SetMarket(string region,int house){
        var match=Array.Find(Markets,m=>m.Alliance==house || m.Horde==house);
        Require((region=="eu" || region=="us") && match!=null,"Unsupported market.");
        selectedMarket=match;Region=region;House=house;Root=Path.Combine(Home,Key);
    }
    static void NoLink(string path){
        Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Choose a local, unlinked folder and files.");
    }
    static void SelectDestination(string path){
        Require(!String.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
            !path.StartsWith(@"\\"),"Choose a local WoW Forever AddOns folder.");
        var d=new DirectoryInfo(path);
        Require(d.Exists && d.Name.Equals("AddOns",StringComparison.OrdinalIgnoreCase) && d.Parent!=null &&
             d.Parent.Name.Equals("Interface",StringComparison.OrdinalIgnoreCase),"Choose WoW Forever's Interface\\AddOns folder.");
        NoLink(d.FullName);
        string tree=d.FullName.TrimEnd('\\')+"\\";
        Require(Application.ExecutablePath.IndexOf(@"\Interface\AddOns\",StringComparison.OrdinalIgnoreCase)<0 &&
            !Application.ExecutablePath.StartsWith(tree,StringComparison.OrdinalIgnoreCase) &&
            !Home.StartsWith(tree,StringComparison.OrdinalIgnoreCase),"Keep the recorder outside AddOns.");
        AddOns=d.FullName;
    }
    static void CopySafe(string source,string target){
        NoLink(source);
        File.Copy(source,target,false);
        File.SetAttributes(target,FileAttributes.Normal);
    }
    static void PrepareArchive(){
        Directory.CreateDirectory(Root);
        NoLink(Root);
        Directory.CreateDirectory(Cold);
        NoLink(Cold);
    }
    static string PickFolder(string title,string start){
        using(var d=new FolderBrowserDialog{Description=title,ShowNewFolderButton=false}){
            if(Directory.Exists(start))d.SelectedPath=start;
            return d.ShowDialog()==DialogResult.OK?d.SelectedPath:null;
        }
    }
    static bool Setup(bool quiet,bool force){
        string settings=Path.Combine(Home,"setup.txt");
        string[] saved=File.Exists(settings)?File.ReadAllLines(settings):new string[0];
        if(!force && saved.Length==3){
            try{
                SetMarket(saved[0],int.Parse(saved[1]));
                SelectDestination(saved[2]);
                Require(Directory.Exists(Root),"Local archive missing. Restore it from backup or choose a new market.");
                PrepareArchive();
                CheckOutput();
                return true;
            }catch(Exception ex){
                if(quiet)throw;
                MessageBox.Show(ex.Message,Title);
            }
        }
        if(quiet)throw new InvalidDataException("Run the recorder interactively once to set up a market.");
        var keys=new List<string>();
        using(var f=new Form{Icon=BookIcon,Text=Title+" "+Release+" - Windows recorder",ClientSize=new Size(590,325),
              FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterScreen,AutoScaleMode=AutoScaleMode.Font}){
            var prompt=new Label{Left=18,Top=15,Width=560,Height=39,Text="Select your WoW Forever folder ending in Interface\\AddOns.\r\nOnly the separate Darnast_BPTData import will be written there."};
            var folder=new TextBox{Left=18,Top=58,Width=445,Text=saved.Length==3?saved[2]:""};
            var browse=new Button{Text="Browse...",Left=468,Top=56,Width=100};
            var label=new Label{Left=18,Top=95,Width=545,Text="Which market do you play on?"};
            var market=new ComboBox{Left=18,Top=118,Width=549,DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=16};
            foreach(var region in new[]{"eu","us"})foreach(var realm in Markets)foreach(int house in new[]{realm.Alliance,realm.Horde}){
                market.Items.Add(realm.Describe(region,house));keys.Add(region.ToUpperInvariant()+house);
                if(saved.Length==3 && saved[0]==region && saved[1]==house.ToString())market.SelectedIndex=keys.Count-1;
            }
            var info=new Label{Left=18,Top=157,Width=550,Height=68,Text="Price history and sales estimates are stored in your local Windows profile.\r\nAutomatic recovery covers all available items. Earlier archives stay separate.\r\nChange automatic startup later from the green book in the tray."};
            var credit=new Label{Left=18,Top=229,Width=553,Height=40,Text="Prices and estimated sales by Auction House\r\nhttps://auctionhouse.tk.gg/data/"};
            var apply=new Button{Text="Start recording",Left=326,Top=277,Width=130,Height=30};
            var cancel=new Button{Text="Cancel",Left=467,Top=277,Width=100,Height=30,DialogResult=DialogResult.Cancel};
            f.Controls.AddRange(new Control[]{prompt,folder,browse,label,market,info,credit,apply,cancel});
            f.AcceptButton=apply;f.CancelButton=cancel;
            browse.Click+=delegate{var choice=PickFolder(prompt.Text,folder.Text);if(choice!=null)folder.Text=choice;};
            apply.Click+=delegate{
                try{
                    Require(market.SelectedIndex>=0,"Select a market first.");
                    var k=keys[market.SelectedIndex];
                    SetMarket(k.Substring(0,2).ToLowerInvariant(),int.Parse(k.Substring(2)));
                    SelectDestination(folder.Text.Trim().Trim('"'));
                    apply.Enabled=false;f.UseWaitCursor=true;
                    CheckOutput();
                    ProbeOutput();
                    PrepareArchive();
                    WriteText(settings,String.Join(Environment.NewLine,new[]{Region,House.ToString(),AddOns}));
                    f.DialogResult=DialogResult.OK;
                }catch(Exception ex){MessageBox.Show(ex.Message,Title);}
                finally{apply.Enabled=true;f.UseWaitCursor=false;}
            };
            return f.ShowDialog()==DialogResult.OK;
        }
    }
}

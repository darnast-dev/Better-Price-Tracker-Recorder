# Better Price Tracker Recorder

**Auction history for WoW Forever, even when the game is closed.** This optional Windows tray app by **Darnast** saves price snapshots on your PC. The [Better Price Tracker addon](https://www.curseforge.com/wow/addons/better-price-tracker) reads them when you log in or reload the UI.

[**Download and setup**](https://darnast.vercel.app/darnast-addons/better-price-tracker/recorder/) · [Verify the installer](#verify-the-installer) · [Build from source](#build-from-source) · [Contribute](CONTRIBUTING.md)

Check prices and share charts in the [Better Price Tracker Web App](https://darnast.vercel.app/web-apps/better-price-tracker/). Browse [Darnast’s WoW add-ons](https://darnast.vercel.app/darnast-addons/) for more in-game tools.

## For players

**Update Better Price Tracker to 3.0.0 or later before installing Recorder 3.0.0.** The updated addon can still read Recorder 2.6.0 data. Switching is optional. To upgrade, close WoW and exit the old recorder from the tray, then install the new MSI. Check your market after setup.

1. Install the addon from CurseForge and close WoW. Get the MSI from the [recorder website](https://darnast.vercel.app/darnast-addons/better-price-tracker/recorder/). Check the download before opening it.
2. Choose your AddOns folder and one market. The recorder supports Alliance and Horde in EU and US on PvP, Normal, RP and RP-PvP. Starting at Windows sign-in is optional.
3. Double-click the green book in the tray. Once **Latest full snapshot** has a time, start WoW and enable **Better Price Tracker** and **Better Price Tracker – Local Data**. In `/bpt settings`, open **Price sources** and select **Windows recorder**.
4. Hover over an item and press **H** for its history. If a chart is empty, let the recorder finish syncing and try `/reload` later. Check `/bpt status` to see what the game loaded.

The recorder automatically recovers up to 30 days of hourly prices and estimated sales for every item in your selected market. A price is the lowest listed unit price at that hour. Check the snapshot time before buying. Live listings can change between snapshots. Missing data stays missing. Up to 90 daily averages accumulate from completed UTC dates in the local archive. Earlier price archives and saved lists stay separate. See the [player guide](companion/BetterPriceTracker/README.txt) for updates, market switching, storage and removal.

## What runs on your PC

| Activity | What to inspect |
| --- | --- |
| Market requests | [Sync.cs](companion/BetterPriceTracker/Sync.cs) requests hourly snapshots and missing UTC dates from [Auction House](https://auctionhouse.tk.gg/data/) over HTTPS. It sends the selected market, a public Darnast client name and a contact URL. The provider sees your IP. [Feed.cs](companion/BetterPriceTracker/Feed.cs) reads the named hourly fields. |
| Storage | [Setup.cs](companion/BetterPriceTracker/Setup.cs) and [FirstRun.cs](companion/BetterPriceTracker/FirstRun.cs) handle settings, backups and optional sign-in. [Archive.cs](companion/BetterPriceTracker/Archive.cs) stores compressed dates under `%LOCALAPPDATA%\Darnast\BetterPriceTracker`. |
| Game import | [Export.cs](companion/BetterPriceTracker/Export.cs) writes compact item records for on-demand decoding. The dedicated `Darnast_BPTData` folder contains the import. The recorder does not place orders or need game credentials. |
| Installation | [recorder_msi.py](tools/recorder_msi.py) defines the Windows Installer package, Start menu shortcut and interactive setup. |

## Verify the installer

Download **Better-Price-Tracker-Recorder-3.0.0-Setup.msi** and **SHA256SUMS** from the [v3.0.0 release](https://github.com/darnast-dev/Better-Price-Tracker-Recorder/releases/tag/v3.0.0). The Windows installer is unsigned. Keep Windows protections enabled. If Windows blocks the download or verification fails, stop.

In PowerShell, compare the SHA-256 with the matching line of SHA256SUMS. If you have the GitHub CLI, verify the build attestation too.

```powershell
Get-FileHash .\Better-Price-Tracker-Recorder-3.0.0-Setup.msi -Algorithm SHA256
Get-Content .\SHA256SUMS
gh attestation verify .\Better-Price-Tracker-Recorder-3.0.0-Setup.msi --repo darnast-dev/Better-Price-Tracker-Recorder
```

The checksum identifies the file. An attestation links the build to this repository. Neither guarantees safety. For the earlier installer, see the [2.6.0 verification instructions](https://github.com/darnast-dev/Better-Price-Tracker-Recorder/tree/v2.6.0#verify-the-installer).

## Build from source

Use 64-bit Windows with .NET Framework 4.8 and **64-bit CPython 3.12**. The installer uses the standard library's `msilib` module. No additional Python packages are required. From the repository root, with `python` resolving to that interpreter, run

```powershell
python tools/build_recorder.py --build
python tests/inspect_msi.py
```

The build runs offline tests and writes `dist/BPTRecorder.exe` and an MSI to `dist`. The second command checks the installer database and compares the embedded files without installing the app.

### Benchmark whole-market recovery

After the Windows build, run the offline benchmark.

```powershell
.\dist\RecorderTest3.exe --benchmark
```

This generates a synthetic market with 6,191 items in every hour across a 720-hour window. It exercises the recorder's feed parser, archive, recovery and export, then advances an hour and checks that only one request is needed. It prints elapsed time with and without fixture generation, process peak working set, raw JSON volume and file sizes. The resulting `dist/benchmark/Data.lua` can be used to benchmark the add-on separately. The fixture excludes network latency and request pacing. Measure a live sync and check load time in WoW before distributing a build.

### Compare the original 2.6.0 executable

Build from the original 2.6.0 source snapshot and run this check with the original download. Later recorder versions produce different executables.

```powershell
python tests/compare_260.py "$HOME\Downloads\Better-Price-Tracker-Recorder-2.6.0-Setup.msi"
```

The check first verifies the original MSI and its embedded executable by SHA-256. It then compares the executable with your build, ignoring only the PE timestamp and the compiler-generated module ID in its binary and text forms. The compiler version can affect the result. The comparison covers the executable only. Locally rebuilt MSI files have fresh package metadata and include the licence in the installed guide.

## Licence and credits

The recorder code, build scripts, tests and documentation are [MIT licensed](LICENSE). See [NOTICE](NOTICE) for the icon, brand and third-party data. The in-game addon is distributed separately.

Prices and estimated sales by [Auction House](https://auctionhouse.tk.gg/data/).

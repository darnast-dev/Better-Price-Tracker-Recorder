BETTER PRICE TRACKER RECORDER 3.0.0
Optional Windows recorder by Darnast

The addon works on its own. This free companion adds market snapshots
while WoW is closed or you are away from the Auction House. You choose
one market at a time. Sales are estimates and provider coverage can vary.

QUICK START

1. Install Better Price Tracker for WoW Forever from CurseForge. Close WoW.
   If a recorder is running, choose Exit recorder in its tray menu.
2. Open Better-Price-Tracker-Recorder-3.0.0-Setup.msi and choose Install.
   The app lives in %LOCALAPPDATA%\Programs\Better Price Tracker.
   You can remove the downloaded MSI after setup. No ZIP extraction.
3. Choose whether to Start at Windows sign-in and click Continue. This
   setting is optional and off on new installs. Without it, open Better
   Price Tracker Recorder from Start each time you sign in. The same
   Start menu entry resumes setup if you close the wizard early.
4. Choose your _forever_\Interface\AddOns folder and select your region,
   realm type and faction in the market list. Click Start recording.
   Choose Done to leave the recorder running in the Windows tray.
5. Double-click the green book to check Status and coverage. After the
   first sync, launch or restart WoW. Enable Better Price Tracker and
   Better Price Tracker - Local Data. In /bpt settings choose Auto or
   Imported as the price source and leave TSM mode off.

Use a Better Price Tracker addon that supports the schema 2 import.
Earlier addons cannot read this version's data. Leave the recorder
running until Status and coverage shows a full snapshot. Try /reload
to refresh charts. Check /bpt status to see what the addon loaded.

CHOOSING A MARKET

Select one market at a time.
Both EU and US use the same house IDs for these faction markets.
  PvP           Alliance 110    Horde 113
  Normal        Alliance 111    Horde 114
  RP            Alliance 119    Horde 120
  RP-PvP        Alliance 123    Horde 124

To switch, right-click the green book and choose Change market or AddOns
folder. Your previous archive stays in place. In /bpt settings, Automatic
matches your character's market when possible. If detection fails, click
Import market to select the same market as the recorder. Right-click to
cycle backwards. Once the new export is ready, type /reload. For example,
use /bpt market eu-120 for EU RP Horde, then /reload. Use /bpt market auto
and /reload to restore Automatic. Hardcore and neutral imports are unavailable.

Optional TSM mode uses TradeSkillMaster, its AppHelper addon and a matching
TSM Desktop App sync. It bypasses recorder prices. Untick Use TradeSkillMaster
(TSM) to return to the previous price source.

UPDATING FROM A 2.x RECORDER

1. Close WoW. Right-click the old recorder's tray icon and choose Exit
   recorder. Leave its sign-in setting alone. Run the 3.0.0 MSI. If the
   old recorder is still closing, choose Retry once it exits.
2. Review Start at Windows sign-in. When upgrading from 2.5.1, the older
   MSI may remove its startup shortcut. Tick the box again if you want
   the recorder to open automatically. Choose Update and start.
3. Check the market, sign-in shortcut and active history on the final
   screen. Click Done. Right-click the green book to check that Start
   at Windows sign-in matches your choice. Update the WoW addon separately.

Before activating, the recorder backs up your existing recorder data to
%LOCALAPPDATA%\Darnast\BetterPriceTracker-Backups. Choose Open backup
on the final screen to see it. Existing market archives and lists remain
on disk. The recorder starts a separate price history because 3.0.0
records the lowest listed price, which differs from older market values.
Keep earlier files and backups until you verify the new import.

If you use a 1.x portable recorder, disable its sign-in shortcut and exit
it first. Back up the complete old addon and recorder folder outside
AddOns. Do not combine the two archives or run both recorders.

This release needs Windows and .NET Framework 4.8. It is unsigned.
If Windows blocks a download, stop and keep your protections enabled.
Do not use the withdrawn original 2.5.0 installer. See
https://darnast.vercel.app/darnast-addons/better-price-tracker/recorder/#recovery

PRICES AND ESTIMATED SALES

https://auctionhouse.tk.gg/data/

The recorder checks the selected market about once an hour. It downloads
whole-market snapshots and recovers missed hours for all available items
automatically. No item selection is needed. The first sync can download
over 100 MB on a busy market. It saves each date locally and reuses it
while catching up. Gaps in provider data remain blank.

- Hourly history covers up to 720 hours. The price is the lowest listed
  unit price at each snapshot. A single cheap listing can affect it.
  Estimated sales come from changes between consecutive snapshots.
  They can miss real purchases and are not a record of transactions.
- Daily history includes up to 90 completed UTC dates as the local archive
  grows. Each daily price averages the available hourly lowest prices.
  A new archive usually has fewer days.
- Right-click the green book and choose Status and coverage to see the
  most recent full snapshot, number of items, available hours and dates.
  Open market archive shows the files and RecorderStatus.txt.

PRIVACY AND STORAGE

The recorder sends your selected market and requested dates over HTTPS
to auctionhouse.tk.gg. It identifies the app by its public Darnast name
and recorder website. The provider sees network details such as your IP.
No account, API key or character information is needed. No game credentials,
file paths, addon settings or personal transactions are uploaded. The
recorder does not submit orders or modify auction listings.

Settings, archives and status reports stay in
%LOCALAPPDATA%\Darnast\BetterPriceTracker. Back up that folder while
the recorder is closed. Allow space for up to 12 months of compressed
snapshots in each market, the current import, backups and temporary files.

The recorder only writes a static manifest and a data table under
Interface\AddOns\Darnast_BPTData. It never edits the main addon. It uses
atomic replacement so a failed write leaves the previous import available.
If setup reports a write problem, check the selected folder and its
permissions. Keep your current backups. Do not delete a working archive
to troubleshoot a delayed data source.

UPDATING AND REMOVING

Use the latest MSI for future updates. To uninstall, turn off sign-in,
exit the recorder, close WoW and remove Better Price Tracker Recorder
in Windows Settings > Apps. Your local history and backups remain.
Remove only Darnast_BPTData from AddOns if you no longer need imports.
The main addon works on its own.

CREDITS AND LICENCE

The MIT licence covers the recorder software, build scripts, tests and
documentation. The green book icon (BetterPriceTracker.ico) is separate
Darnast artwork, all rights reserved. You may use the icon for personal
builds and redistribute it as part of an unmodified official package.
For a separately distributed fork, substitute your own icon. The code
licence gives no right to imply endorsement by Darnast.

Prices, quantities and estimated sales use Auction House data
https://auctionhouse.tk.gg/data/
The MIT licence does not cover third-party data, artwork or game assets.
World of Warcraft belongs to Blizzard Entertainment. This project is
independent of Blizzard, CurseForge, Overwolf and the data provider.

MIT License

Copyright (c) 2026 Darnast

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

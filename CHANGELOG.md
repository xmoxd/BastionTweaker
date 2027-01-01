# Changelog

All notable changes to Bastion Tweaker. Versions follow Semantic Versioning, and each release lists what is new, improved and fixed.

## 0.13.0 - 2027-01-01

Bastion Tweaker 0.13.0: see everything you paid, and a calendar in colour.
### New
- Payments shows what you paid today, in the last 7 and 30 days, this year and in all.
- Select a month or search by name to find a payment, and see where the money went.
- An access token in the vault can now be set to never expire.
### Improved
- The calendar fills the window, and every subscription has its own colour.
- Each day shows its total, and a card shows how much of the month is already paid.

## 0.12.0 - 2026-12-31

Bastion Tweaker 0.12.0: free up memory from Optimize, and every Home tile now opens its page.
### New
- Optimize has a Memory page that shows memory in use, available and cached.
- Free up memory asks background apps to give back memory they are not using.
- Close to free more lists the apps using the most memory, with Close or End.
### Fixed
- The Memory, Processes and Details items on Home now open their pages.
- Home in the navigation pane now returns from the Health page.

## 0.11.0 - 2026-12-30

Bastion Tweaker 0.11.0: a new Home dashboard and subscription totals in one currency.
### New
- Home shows storage, memory, processes and startup apps as tiles you can open.
- Recommended lists what to do next, each with its own button.
- Coming up shows the monthly total, the next renewals and vault items that expire soon.
- Quick actions and one Health trends chart with a selector replace the long text on Home.
### Improved
- Subscription totals use your Windows region's currency, such as AED.
- Official fixed rates, such as 1 USD = 3.6725 AED, are filled in for you.

## 0.10.0 - 2026-12-30

Bastion Tweaker 0.10.0: a preview before subscriptions are imported, and readable colours.
### New
- Import opens a preview where missing amounts and due dates are filled in first.
- Rows copied from Excel or Google Sheets can be pasted into the import.
- A template with one example row can be downloaded from the import or the more menu.
### Fixed
- The navigation badge shows white text on a dark accent instead of black.
- Link-style buttons use the text colour instead of the accent.

## 0.9.0 - 2026-12-30

Bastion Tweaker 0.9.0: six more places to clean, with the same measuring and review as before.

### New

- Windows Update leftovers and Delivery Optimization files are cleaned by Windows' own cleanup.
- Error reports, crash dumps and the thumbnail cache can be cleaned.
- The Recycle Bin and browser caches are offered for review and are never ticked by default.
- Temp files that are in use can be removed at the next restart.

### Fixed

- Android emulator rows no longer carry a delete action they never used.

## 0.8.0 - 2026-12-29

Bastion Tweaker 0.8.0: simpler navigation, removable built-in apps and easier backup codes.

### New

- Six main navigation items, with related pages as tabs and the health trends on Home.
- A Built-in Windows apps tab removes apps for every user, and Removed apps brings them back.
- Vault items and folders can be dragged onto a folder.
- Backup codes can be saved on their own, from Add item or from an open password.

### Fixed

- Backup codes pasted or opened from a text file are found again.

## 0.7.0 - 2026-12-29

Bastion Tweaker 0.7.0: folders and backup codes in the vault, and Bastion stays by the clock.

### New

- Vault items can sit in folders, shown as a tree with right-click menus for folders and items.
- Password items can keep two-factor backup codes, and the sample vault now shows both.
- Closing the window keeps Bastion running in the notification area, with its own menu there.
- Bastion's own notifications appear as cards above the clock and stay in a history under the bell.
- Bastion checks GitHub once a day and installs an update only when you choose Install now.

### Improved

- The program is now BastionTweaker.exe, so a taskbar pin to the old Bastion.exe may need redoing.

## 0.6.1 - 2026-12-24

Bastion Tweaker 0.6.1: maintenance release.

### Improved

- Small packaging fixes.
- No functional change.

## 0.6.0 - 2026-12-23

Bastion Tweaker 0.6.0: a setup program, and your vault kept safe.

### New

- A setup program installs Bastion with a Start menu entry and an Installed apps entry.
- Installing over an older version keeps your settings, history and automatic scans.
- Uninstalling never removes your vault or your subscriptions.

### Improved

- The Install card in Settings now points to the setup program.

### Fixed

- Bastion no longer deletes your vault when its settings folder is missing.

## 0.5.1 - 2026-12-23

A fix for a crash at start after upgrading, and safer handling of everything Bastion keeps on your PC.

### Fixed

- **Bastion no longer closes at start after an upgrade.** Settings saved by an earlier version had no game session section, and 0.5.0 closed as soon as it started. Every part of the settings now gets its default when it is missing.
- **Data from every earlier version loads.** Settings, history, clean plans, tweak state, health snapshots, reminders, subscriptions and the vault's own files from 0.1.0 onward are read correctly, including fields that were added later. A tweak applied by an older version can still be undone.
- **A file that cannot be read no longer stops Bastion.** Bastion keeps the file beside the new one, with "unreadable" in its name, starts that part afresh and tells you which data was reset. If the excluded folders were reset, automatic cleaning is turned off until you check them. The vault is never reset or replaced: if its files cannot be read, the Vault page says so and leaves them as they are.
- **Bastion no longer closes while the Startup page loads program icons.** This happened mostly in the first minutes after Windows started, or when a Windows prompt dimmed the screen. Bastion asked Windows for each icon while the window was busy drawing the page, and Windows closed it. Icons are now fetched in the background and only shown in the window. Icons that finish loading after you have moved on, or after a row shows another program, are dropped. The Apps page benefits in the same way.
- **Optional parts start on their own.** Game sessions, health snapshots, automatic scans and the tweak check each start separately. If one fails, Bastion keeps running, notes what happened and tells you at the top of the window.
- **After a crash, Bastion tells you.** The next time it starts, a message says when it happened, with a Copy details button for a bug report. Crash details no longer contain your user folder, email addresses or anything that looks like a password, token or key.

### Good to know

Bastion 0.5.1 saves its files in a newer format. Going back to an older version afterwards is not supported: an older version may not read them.

### Install

Download `BastionTweaker-0.5.1-win-x64.zip` for most PCs, or `BastionTweaker-0.5.1-win-arm64.zip` for ARM PCs. Extract it anywhere and run `Bastion.exe`. Your settings and history are kept. Releases are not code-signed yet, so SmartScreen may warn you the first time. Choose More info, then Run anyway.

## 0.5.0 - 2026-12-21

The first public release of Bastion Tweaker, a free, open-source app that keeps a Windows 11 PC tidy and quick. Nothing changes until you press a button, every change is written down first, and most can be undone from History. Bastion never connects to the internet.

### Clean up storage

- **Scan and clean.** Bastion scans your drives and sorts what it finds into Safe to clean and Review. Choose Quick (build output, package caches and old temporary files), Full (Quick plus NuGet package versions no project has used for 90 days) or Custom (exactly what you tick, with a running total). Before anything is deleted, you see exactly what will happen.
- **Large files.** See the biggest files and folders on the drives you choose, filtered by size and age. Open the folder, move an item to the Recycle Bin, or move it to another drive. A move copies everything, checks every copy, and only then removes the original. A cancelled or failed move leaves the original as it was.
- **Virtual machine checkpoints** are listed with their size and date. Bastion never deletes one.

### Control what runs

- **Startup.** Turn the apps that start when you sign in off and on, the way Task Manager does. Nothing is deleted.
- **Services.** Each third-party service has a recommendation and a reason: Keep, Safe to turn off, Start when needed or Your choice. Windows' own services are shown but never changed.
- **Apps.** Desktop and Microsoft Store apps with their size, install date and last use. Apps you no longer use are marked as suggestions to remove, and each one uninstalls with its own uninstaller.
- **Locked files.** Find out what is holding a file or folder that won't delete, close or stop it, then move the item to the Recycle Bin or delete it.

### Tune Windows

- **Tweaks.** Reversible Windows settings for performance, privacy, annoyances and File Explorer. Each has a plain explanation and a risk label, and Recommended for this PC applies all the safe ones at once. Bastion never offers to turn off Windows Security, Windows Update, memory integrity, User Account Control or the firewall.
- **Game session.** While a game fills the screen, Bastion holds back background programs that get busy. They get a lower priority and efficiency mode, and run on the efficiency cores of processors that have them. Everything is put back when the game closes, and repaired at the next start if Bastion was stopped mid-session. The game itself, anti-cheat, antivirus and drivers are never touched.
- **Graphics advice.** See your graphics card, driver and displays, with recommendations based on Nvidia's and Microsoft's own guidance. Each recommendation shows the current value, the suggested value and the reason. Bastion changes no graphics setting.
- **Health.** Start-up time, running processes, memory in use when idle, startup apps and free space, each with a trend, and a comparison of your first snapshot with today.

### Keep track of things

- **Vault.** An encrypted place for passwords, access tokens, certificates, key files, notes and files, protected by a master password and a recovery key. It can unlock with Windows Hello, locks when you are away, and can find key files and tokens left in your Desktop, Documents and Downloads.
- **Subscriptions.** What you pay for, with totals, upcoming renewals, a calendar and reminders. Import and export as CSV.
- **Home and History.** Your drives and suggestions at a glance, and every change Bastion made, newest first, with Undo where possible.
- **Automatic scans.** Install Bastion from Settings to scan when you sign in and every week. It deletes nothing unless you turn on automatic cleaning.

### Install

Download `BastionTweaker-0.5.0-win-x64.zip` for most PCs, or `BastionTweaker-0.5.0-win-arm64.zip` for ARM PCs. Extract it anywhere and run `Bastion.exe`. Bastion needs Windows 11 and asks for administrator rights when it starts. Releases are not code-signed yet, so SmartScreen may warn you the first time. Choose More info, then Run anyway.

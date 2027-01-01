<p align="center">
  <img src="src/Bastion.App/Assets/BastionLogo.png" alt="Bastion Tweaker logo" width="96" height="96">
</p>

<h1 align="center">Bastion Tweaker</h1>

<p align="center">
  A Windows 11 app that frees disk space, turns off the startup apps, services and installed apps you don't need, applies well-understood Windows tweaks and unlocks files that are in use. It moves big files to another drive, holds back background programs while you play, and tracks how the PC is doing over time. It records every change and lets you undo most of them. It also keeps your passwords, tokens and keys in an encrypted vault, and tracks what your subscriptions cost and when they renew.
</p>

<p align="center">
  <a href="https://github.com/xmoxd/BastionTweaker/actions/workflows/ci.yml"><img src="https://github.com/xmoxd/BastionTweaker/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows%2011-x64-0F6CBD" alt="Windows 11, x64">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-green" alt="MIT licence"></a>
</p>

## Features

- **Clean.** Scans your drives in the background and sorts what it finds into **Safe to clean** and **Review**. Three modes: **Quick** cleans the safe part (build output, package caches and old temporary files), **Full** adds NuGet package versions no project has used in 90 days, and **Custom** cleans exactly what you tick, with a running total. Component store cleanup is a separate item that you tick yourself. Virtual machine checkpoints are listed with their size and date, and Bastion never deletes one. See [how cleaning works](docs/cleaning.md).
- **Large files.** The biggest files and folders on the drives you choose, with their size, type and when they last changed, filtered by size and age. Open the folder, move an item to the Recycle Bin, or move it to another drive: Bastion copies it, checks every copy by size and checksum, and only then deletes the original. A cancelled or failed move leaves the original untouched. System, protected and installed programs' folders are never listed.
- **Startup.** Lists every app that starts when you sign in (Run keys, both Startup folders and scheduled tasks), plus third-party background tasks in their own group. You turn them off and on the way Task Manager does. Nothing is deleted.
- **Services.** Shows third-party services with a recommendation for each: Keep, Safe to turn off, Start when needed or Your choice. You can change a service's start type, start it or stop it. Windows' own services are listed read-only.
- **Apps.** Lists desktop and Microsoft Store apps with their real icons, size, install date and last use. Each one uninstalls with its own uninstaller. Apps you no longer use are marked **Suggested to remove**.
- **Tweaks.** Well-understood, reversible Windows settings in four groups: Performance, Privacy, Annoyances and File Explorer. Each one has a plain explanation, a risk label (Safe or Your choice) and a toggle, and says when a restart is needed. **Recommended for this PC** applies every Safe tweak after showing you the list. When a Windows update puts a tweak back, a banner offers to apply it again. Bastion never offers anything that turns off Windows Security, Windows Update, memory integrity, User Account Control or the firewall.
- **Locked files.** Choose a file or folder that won't delete and Bastion shows what is holding it, usually within a second or two: apps, background processes and services, each with its icon and process number. Close the app, end the process (after a warning about unsaved work) or stop the service, then move it to your Recycle Bin or delete it permanently. Bastion refuses for Windows folders, Program Files, protected folders, drive roots, the antivirus and programs Windows needs to keep running.
- **Automatic scans.** Once Bastion is installed with the setup program, it can scan when you sign in and every week, and tell you what it found in a notification. It deletes nothing unless you turn on **Clean safe items automatically**.
- **Gaming.** A game session holds back busy background programs while a recognised game fills the screen: lower priority and efficiency mode, efficiency cores on processors that have them, and Bastion's own scans paused. Everything is put back when the game closes, and repaired at the next start if Bastion was stopped mid-session. It never touches the game itself, anti-cheat, antivirus or drivers. The page also shows the graphics card, driver and displays, with recommendations from Nvidia's and Microsoft's own guidance; Bastion changes no graphics setting. See [how game sessions work](docs/gaming.md).
- **Memory.** Memory in use, available and cached, measured by Windows. **Free up memory** asks background apps to give back memory they are not using, the way Windows itself trims it when memory runs low, and says how much more is available afterwards; nothing is closed and nothing is lost. **Close to free more** lists the apps using the most memory: an app with a window is asked to close, so it can ask to save first, and a background app is ended only after you confirm. Windows, Bastion, antivirus and anti-cheat programs are never listed.
- **Health.** Start-up time, running processes, memory in use when idle, startup apps and free space, each with a small trend, and a Before and after card that compares the first snapshot with today. Bastion takes a snapshot at its first start, after each change and after Windows restarts. See [where the numbers come from](docs/health.md).
- **History.** Every change from every page, newest first. Startup, service and tweak changes can be undone from here.
- **Vault.** An encrypted store for passwords, access tokens, certificates and key files, secure notes and files, protected by a master password and a recovery key you save once. Every secret is masked until you hold **Show**; **Copy** keeps it out of clipboard history and clears it after 30 seconds. Tokens and certificates show their expiry, and Bastion reminds you 30, 7 and 1 days before; a token can also be set to never expire. **Exposed secrets** looks for key files and plain-text tokens in your Desktop, Documents and Downloads and moves them into the vault. The vault locks when you are away, never uses the network, and can unlock with Windows Hello. See [how it is encrypted](docs/SECURITY.md#the-vault).
- **Subscriptions.** What you pay for, with monthly and yearly totals per currency, what is due in the next 7 days, a colour-coded calendar of renewals, spending by category, and a history of what was paid today, this month and since you started. Mark a charge as paid, skip it, or cancel and keep the subscription until the paid period ends. Reminders appear in the app and on Home, and as Windows notifications when Bastion is installed. Import and export as CSV.
- **Home.** Your drives, running processes and the last clean at a glance, suggestions that link to the page that makes the change, and the subscriptions and vault items due or expiring soon.
- Follows your Windows theme (light or dark) and accent colour, and works in high contrast.

<p align="center">
  <img src="https://raw.githubusercontent.com/xmoxd/BastionTweaker/main/docs/images/home.png" alt="Bastion Tweaker, Home page, showing sample data" width="900">
</p>

## Download

1. Download `BastionTweaker-<version>-setup-x64.exe` from the [latest release](https://github.com/xmoxd/BastionTweaker/releases/latest).
2. Run it and allow it to make changes. Releases are not code-signed yet, so if SmartScreen warns you, choose **More info**, then **Run anyway**.
3. Select **Install**, then **Finish**. Bastion is in the Start menu, and you remove it from **Installed apps** in Windows Settings.

## How to use

1. **Home** shows your drives and what Bastion suggests. Each suggestion links to the page that handles it.
2. On **Clean**, select **Scan now**. When the scan finishes, choose **Quick**, **Full** or **Custom**, check what is listed, then select **Clean now** and confirm. Bastion shows how much space it freed and what it skipped. Switch to **Large files** to find big files and folders and move them to another drive.
3. **Startup**, **Services** and **Apps** show a badge and a reason for every item. Change what you like:
   - A startup toggle applies at once.
   - Service start types collect in a Changes bar until you select **Apply**. **Start** and **Stop** act at once.
   - **Uninstall** always asks first.

   Bastion asks again before you change something it recommends keeping.
4. On **Tweaks**, turn a tweak on or off with its toggle, or select **Recommended for this PC** to apply all Safe tweaks at once.
5. On **Locked files**, select **Browse file** or **Browse folder**. Close or end what holds it, then select **Move to Recycle Bin**, or **Delete permanently** if it can't go there. If something can't be released, **Delete at next restart** removes the item the next time you sign in (installed copy only).
6. On **Gaming**, set **Game session** to **On** (while Bastion is open) or **Automatic** (installed copy), and choose what a session does. Add a game Bastion does not recognise with **Add a game**. **Health** needs nothing from you.
7. **History** lists what you changed. Select **Undo** next to a startup, service or tweak change to reverse it.
8. The first time you open **Vault**, choose a master password of at least 12 characters, then save the recovery key that follows (**Print** or **Save as file**). Without one of the two the vault cannot be opened, by anyone. Then select **Add item**, or **Quick add** to paste something and let Bastion suggest its type.
9. On **Subscriptions**, select **Add subscription** and enter the name, amount, cycle and next due date. Bastion moves the due date on by itself when a charge passes. Use **List**, **Calendar** and **Insights** to see what is coming up.

## Requirements

- Windows 11 (version 21H2, build 22000, or later), on a PC with an Intel or AMD processor (x64).

## Safety

- Nothing changes until you press a button, and every change is written to a journal under `%ProgramData%\Bastion Tweaker` first. Only administrators and SYSTEM can change that folder; Bastion checks this every time it starts and refuses to use the folder otherwise.
- Startup, service and tweak changes can be undone. Cleans, uninstalls and permanent deletions from Locked files cannot, so Bastion asks before each.
- Before a tweak is applied, the previous value is recorded. Undo writes it back only after checking its type and range, and always to the place the built-in catalog names.
- Bastion never changes Windows' own services and never deletes anything protected. Something marked Review is deleted only in Full (unused NuGet package versions) or when you tick it in Custom.
- A game session changes only other programs' priority, efficiency mode and processor placement, records each change first, and puts it back afterwards. It never opens the game for more than reading its path, never loads anything into another program, and never draws an overlay. It refuses to turn off a service while a running service depends on it.
- Bastion never changes security or antivirus settings and never adds antivirus exclusions.
- Bastion does not connect to the internet: no update check, no telemetry.
- The vault and your subscriptions stay in your own profile and are read and written with your own rights, never with administrator rights.

[docs/SECURITY.md](docs/SECURITY.md) lists exactly what each page changes, and covers antivirus false positives and how to report a vulnerability.

## Build from source

You need Windows 11 and the .NET 10 SDK (the version is pinned in `global.json`).

```powershell
git clone https://github.com/xmoxd/BastionTweaker.git
cd BastionTweaker
dotnet build Bastion.sln -c Debug -p:Platform=x64
dotnet test Bastion.sln -c Debug -p:Platform=x64
```

[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) covers the project layout, the command-line agent, publishing, the release workflow and the coding conventions.

## Roadmap

- Code-signed releases.
- More services and apps in the recommendation catalog.
- Export of the History.
- Languages other than English.

## Licence

[MIT](LICENSE)

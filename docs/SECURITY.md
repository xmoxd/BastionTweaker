# Security

Bastion Tweaker cleans up storage, manages startup apps, services and installed apps,
applies Windows tweaks and unlocks files that are in use on Windows 11. To do that it
needs administrator rights. It also keeps an encrypted vault and a list of your
subscriptions, which it handles with your own rights only. This page lists what it
changes, what it never touches, how the vault protects what you put in it, and how to
check that the copy you downloaded is the real one.

## What Bastion changes

Bastion changes nothing until you press a button, and every change is written to a
journal under `%ProgramData%\Bastion Tweaker` first. You can see each change on the History page
and undo the ones that can be undone.

| Area | What Bastion does | Can it be undone? |
| --- | --- | --- |
| Clean | Deletes files under **Safe to clean**: build output (`bin` and `obj` folders with build evidence, never ones git tracks), package caches, and temporary files older than 24 hours (yours, `Windows\Temp` and other accounts' Temp folders). Full mode also deletes NuGet package versions no `project.assets.json` refers to and unchanged for 90 days; Custom deletes exactly what you tick. Protected items can never be ticked, and build output git tracks never is. See [cleaning.md](cleaning.md). | No. Deleted files do not go to the Recycle Bin. |
| Large files | Moves a file or folder you choose to your Recycle Bin with your own rights, or to another drive: copies it with your own rights, checks every copy by size and SHA-256, and only then deletes the original through the handle it held open from the start. Links, cloud-only files, files encrypted for you by Windows, files with more than one hard link, game folders and anything in a system, protected or program folder are refused. | Recycle Bin: yes, restore it from there. Move: move it back yourself. |
| Component store | Only when you tick it: runs `DISM /Online /Cleanup-Image /StartComponentCleanup`. Bastion never uses `/ResetBase`, so installed updates can still be uninstalled. | No. |
| Startup apps | Turns entries off and on the way Task Manager does: through the `StartupApproved` registry values and by disabling or enabling scheduled tasks. Nothing is deleted. | Yes. |
| Services | Changes the start type of, starts or stops third-party services. Windows' own services are read-only. Bastion refuses to set a service to Off while a running service depends on it. | Yes: start type and running state. |
| Apps | Starts the app's own uninstaller, or removes a Microsoft Store app for your account only. Bastion never deletes an app's files itself. | No. Reinstall the app. |
| Tweaks | Writes the registry values or power settings the built-in tweak catalog names, after recording the previous value. Settings for you go to the signed-in user's registry hive, found from the Windows shell, not to the administrator account that approved the prompt. | Yes. Undo writes the recorded value back after checking its type and range. |
| Locked files | Asks an app to close, ends a process after a warning, or stops a service through the service manager. Moves the file or folder to your Recycle Bin with your own rights (not administrator rights), or deletes it permanently with the cleaner's deleter and its rules. "Delete at next restart" is a request Bastion keeps in its own data folder; the installed sign-in task deletes the item with the same rules. | No. |
| Vault | Reads and writes only your vault folder, `%LocalAppData%\Bastion\Vault`, and the files you choose for import, export or attachments, always with your own rights. "Move to vault" deletes the original file after importing it, with the cleaner's deleter and its rules. | Deleted items and moved originals: no. The last 10 versions of the vault are kept as encrypted backups you can restore. |
| Subscriptions | Reads and writes only `%LocalAppData%\Bastion\Subscriptions` and the CSV files you choose, with your own rights. | Yes: edit or delete the entry. |
| Game session | While a recognised game fills its screen, lowers the priority of busy background programs, puts them in efficiency mode and, on processors with efficiency cores, places them there with CPU sets. Optionally pauses Bastion's scans and stops running services the catalog marks safe to start when needed. Each original value is recorded in Bastion's data folder before it is changed. It never opens the game for more than limited query, never asks for memory access to any process, and never touches anti-cheat, antivirus, drivers or protected processes. See [gaming.md](gaming.md). | Yes, automatically when the game closes or stays in the background; after a crash, at the next start. |
| Graphics | Reads the graphics card, driver, displays and, where it can without changing anything, Nvidia's global driver settings. The Nvidia library is loaded only by its full path in the Windows system folder, after checking that Nvidia signed it. | Nothing is changed. |
| Health | Takes snapshots of start-up time, processes, idle memory, startup apps and free space, kept in Bastion's data folder. See [health.md](health.md). | Nothing is changed. |
| Setup program | Installs Bastion into `Program Files\Bastion Tweaker` with an access list that lets only administrators and SYSTEM change it, and adds a Start menu shortcut, an Installed apps entry and, if you choose it, a desktop icon. See [The setup program](#the-setup-program). | Yes: uninstall from Installed apps, which also removes the scheduled scans. |

### Bastion's own data

Bastion keeps its settings, exclusions, scan plans, tweak records, journals and pending
deletions under `%ProgramData%\Bastion Tweaker`. Bastion runs with administrator rights
and acts on what it reads back, so that folder is created with an access list that lets
only administrators and SYSTEM change it. Bastion checks the folder's owner and access
list every time it starts, and refuses to use it if another account can change it. Data
from earlier versions, under `%LocalAppData%\Bastion`, is moved there once.

If Bastion closes because of an error it did not expect, it writes the error's type, code
and stack to `crash.txt` in the same folder, replacing any earlier one, so the crash can be
explained. Nothing is sent anywhere. Bastion's error messages name files and settings, never
a vault secret or a subscription's details.

A stored record holds only an identifier and a previous value. The registry path,
service name or task path always comes from the catalog built into Bastion or from a
fresh read of the machine, never from the record. The catalogs are embedded in the app,
not loaded from files next to it.

### Locked files refusals

Locked files refuses, with the reason, for anything inside the Windows folder or Program Files,
the protected folders the cleaner never touches, the root of a drive, Bastion's own
folders, programs Windows needs to keep running, the antivirus and Bastion itself. The
check runs on the final path after following links, so a link that leads into one of
those places is refused too. The process checks run again at the moment you act, and
Bastion acts through the handle it opened when it listed the process, after checking that
its image path and start time still match.

### Automatic scans

The scheduled tasks run `Bastion.Background.exe` from `Program Files\Bastion Tweaker`
with highest privileges and a fixed command line (`sign-in` or `weekly`). It accepts
only those two words and `notify`, takes no paths, and has no console window. `notify`
shows the reminders the app prepared, read from the signed-in user's `reminders.dat`
as untrusted input. Bastion
refuses to create them unless it is running from that folder, because a task pointing at a
folder a normal program could change would let any program gain administrator rights. A
scan never measures or cleans the component store, and deletes nothing unless **Clean
safe items automatically** is on, in which case it uses the same plan and rules as
**Clean now**.

Before it sets a task up, the app checks every file in the installed folder against the
SHA-256 list built into it. The folder must hold exactly this build's files and the
setup program's uninstaller (`Uninstall\unins000.exe` and its `.dat` file), and nothing
else.

### The setup program

The setup program is the only way to install Bastion. It asks for administrator rights
once, when it starts, and installs into `Program Files\Bastion Tweaker` only: it has no
page for choosing a folder, because the scheduled tasks run Bastion with administrator
rights from there. It writes:

| Where | What |
|---|---|
| `C:\Program Files\Bastion Tweaker` | The app, the agent, the background program and the uninstaller in `Uninstall`. Before anything is copied, the folder is given an access list that lets only administrators and SYSTEM change it, owned by the Administrators group, with nothing inherited from Program Files. `icacls` is called by its full path in the system folder. After copying, setup runs `Bastion.Agent.exe check-install` from the folder, which checks the folder, everything in it and their owners. |
| `HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker_is1` | The Installed apps entry. The entry the in-app installer of 0.5 and earlier wrote, `...\Uninstall\BastionTweaker`, is removed. |
| `HKLM\Software\Classes\bastion-tweaker` | The link the notification's **Open** button uses. Windows starts `BastionTweaker.exe --link "<link>"`; Bastion then ignores every other argument and reads only a page name from a fixed list. A path, a switch, an unknown name or anything longer than 64 characters opens Home. Nothing from a link reaches a file path, a command or a setting. |
| `HKLM\Software\Classes\AppUserModelId\BastionTweaker.Bastion` | The name and icon Windows shows on Bastion's notifications. |
| `C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Bastion Tweaker.lnk` | The Start menu shortcut, for all users. |
| `C:\Users\Public\Desktop\Bastion Tweaker.lnk` | The desktop icon, only if you choose it. |

Setup refuses to install an older version over a newer one, and running the same version
again repairs the installed copy. When it replaces an earlier version it keeps all of
Bastion's data, and it writes again only the scheduled tasks that already existed. It
never creates one.

Before it replaces or removes files, setup sends a close request: a named Windows event,
`Global\BastionTweaker-Close`, that only administrators and SYSTEM can set. It carries no
data and can do nothing but ask the app and the background program to close, which ends a
game session, putting every program back, and locks the vault. A Bastion that finds the
event made by any other account does not listen to it. Programs still running afterwards,
such as a version from before 0.6.0 that cannot hear the request, are closed through
Windows' Restart Manager. A game session cut short that way is put right the next time
Bastion starts.

The setup program unpacks itself into a temporary folder that, while it runs with
administrator rights, only you, administrators and SYSTEM can open, and that your own
non-elevated programs cannot write to.

**What uninstalling removes and leaves behind.** Uninstalling from Installed apps removes
the scheduled tasks, the program folder, the shortcuts, the link and notification
entries, and the Installed apps entry. It asks one question, **Also remove Bastion's
settings and history?**, which is off unless you choose it. Yes removes
`C:\ProgramData\Bastion Tweaker`. Whatever you answer, it never removes your vault or your
subscriptions list. Both stay in `%LocalAppData%\Bastion` for each person who used them,
where you can delete them yourself.

Scripts can install and remove Bastion without any windows:
`BastionTweaker-<version>-setup-x64.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` installs
it (add `/MERGETASKS="desktopicon"` for a desktop icon), and
`"C:\Program Files\Bastion Tweaker\Uninstall\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES`
removes it (add `/REMOVEDATA` to remove its settings and history as well).

## The vault

The vault keeps passwords, access tokens, certificates and key files, secure notes and
files, encrypted, in `%LocalAppData%\Bastion\Vault` in your own profile. There is one
vault per Windows user. It never uses the network.

### How it is encrypted

Every primitive comes from [NSec](https://nsec.rocks/), a maintained .NET wrapper for
libsodium. Bastion invents no cryptography.

- Your master password goes through **Argon2id** with a random 16-byte salt. The cost is
  set the first time you create a vault, so that unlocking takes about half a second on
  your PC, and is never lower than 64 MiB of memory and 3 passes.
- The result unwraps a random 256-bit **vault key**. A second random key, the
  **recovery key** you save when you create the vault, unwraps the same vault key
  through HKDF-SHA256. There is no other way in: nobody, including the project, can
  recover a vault without one of the two.
- The vault key encrypts the index (titles, types, tags and dates) and each item
  separately with **XChaCha20-Poly1305**, with a fresh random nonce every time.
  Attachments are encrypted in 64 KiB chunks as a stream, so a large file is never held
  whole in memory.
- The header (format version, Argon2id settings, salt and vault id) and each item's id
  and revision are authenticated with the data, so changing the header, swapping items
  or putting back an older copy of one item makes the vault refuse to open.
- Before Argon2id runs, the header's settings are checked against fixed limits (memory
  between 64 MiB and 1 GiB, 3 to 32 passes, the format version, and every length). A file
  outside them is refused, so a planted file cannot make Bastion allocate unbounded
  memory. Exports and backups are checked the same way.
- Changing the master password re-wraps the vault key; your items are not re-encrypted.
  The file has a version number, so the Argon2id cost can be raised later.

Only the index is decrypted when you unlock. An item is decrypted when you open it. Each
save writes a new file, flushes it and replaces the old one, and the last 10 versions
are kept as encrypted backups. An attachment's file is removed only when no kept backup
refers to it, so restoring any backup finds its files.

An export is one file encrypted with your master password, attachments included. Import
checks the whole file before it replaces or adds anything. Exporting one item as plain
text is possible only from that item's menu, after a warning.

### What it protects against

- **A stolen or copied vault file.** Without the master password or the recovery key the
  file is useless. Argon2id makes each guess slow and memory-hungry; how long a guess
  takes depends on how strong your master password is. Bastion refuses a master password
  shorter than 12 characters and shows a strength estimate for longer ones.
- **Other people who use this PC.** The vault is in your profile, and every file
  operation runs with your rights, never with Bastion's administrator rights. Opens
  refuse links, and the final path must be inside the vault folder before anything is
  read, written or deleted.
- **Clipboard history.** Copied secrets are kept out of Windows clipboard history and the
  cloud clipboard, and the clipboard is cleared after the time you set (30 seconds by
  default), but only if it still holds what Bastion copied.
- **Screen capture.** While the Vault page is on screen, the window is excluded from
  screenshots, screen recording and screen sharing.
- **Leaving the PC unattended.** The vault locks after the idle time you set (5 minutes
  by default), when Windows locks, sleeps or switches user, and when you select
  **Lock now**. Locking wipes the keys and the decrypted data from memory.

### What it cannot protect against

- **Malicious software running with administrator rights**, or as you while the vault is
  open. Such a program can read Bastion's memory or the screen.
- **A key logger**, which can record the master password as you type it.
- **A weak master password.** Argon2id slows guessing down; it cannot make a guessable
  password safe.

### Details worth knowing

- **Wrong passwords.** After a wrong password, the next try waits 1 second, then 2, 4
  and so on, up to 5 minutes. The count is kept beside the vault, so it survives a
  restart. This is a convenience limit inside the app. It does not protect a stolen
  file, which an attacker would attack directly; Argon2id is what protects the file.
- **Windows Hello.** Hello can unlock the vault only after you have entered the master
  password once since Bastion started. At that point Bastion asks your Windows Hello key
  credential to sign a fixed challenge for this vault, turns the signature into a key,
  and uses it to encrypt a copy of the vault key held in memory only. **Lock now** and the
  idle lock keep that sealed copy; opening it needs a new signature, which Windows gives
  only after your face, fingerprint or PIN. A yes-or-no prompt would not be enough,
  because without the signature there is no key. A Windows lock, sleep, a switch of user
  and closing Bastion wipe the sealed copy too. With Windows Hello off or unavailable,
  every lock wipes everything and the master password is needed.
- **Memory.** Keys are held in libsodium's guarded memory through NSec's key objects, and
  secrets in Bastion's own buffers are zeroed after use. While the vault is unlocked,
  Bastion is excluded from Windows Error Reporting, and any crash report made anyway
  leaves the memory heap out. One gap remains: the password boxes and text boxes in the
  window (where you type a master password, or show or edit a secret) keep their text
  as .NET strings, which cannot be wiped. That text stays in memory until it is reused.
- **Older copies.** Bastion records the newest version of your vault it has seen, in a
  file protected with Windows data protection for you. If a sync tool or a restore from
  another backup puts an older vault back, Bastion says so once when you unlock it. This
  catches an old copy restored by mistake; it cannot stop a program running as you,
  which could change that record too. If the record is missing or unreadable, Bastion
  says so once and carries on.
- **Certificates and key files** are read in memory to show the subject, issuer, expiry
  and thumbprint. Nothing is added to the Windows certificate store.
- **Exposed secrets** runs only when you ask. It looks in your Desktop, Documents and
  Downloads for certificate and key files and for text files that contain something
  shaped like a token. It reports the type and path, never the value, and never writes a
  found value to a log, History or the journal. **Move to vault** imports the file, then
  deletes the original. A token found in a plain text file should be treated as exposed:
  create a new one and revoke the old one.
- **History** records vault actions (created, changed, copied, exported, moved) by item
  title only, in your profile.
- **With User Account Control turned off**, your own rights are administrator rights, so
  "your own rights" above means administrator rights. The link and path checks still
  apply.

## Subscriptions

Your subscriptions are kept in `%LocalAppData%\Bastion\Subscriptions`, protected with
Windows data protection for your account. Bastion reads them back as untrusted input,
with strict limits on size and content, because the app that reads them runs with
administrator rights. If the file cannot be read, Bastion says so once and changes
nothing until you add or import a subscription.

The payment method is a label, such as "Personal Visa". Bastion refuses anything that
looks like a full card number. Currency rates for a home currency are the ones you type;
none are fetched.

Reminders appear in the app and on Home. When Bastion is installed, the sign-in task also
shows them as Windows notifications. Bastion writes the finished notification texts to
`reminders.dat` beside the subscriptions; the task reads only that file and its own
record of what it has already shown, treats both as untrusted input, and never reads the
subscriptions or the vault. Vault reminders give a
count only, never a title.

## What Bastion never does

- Change Windows security settings, Microsoft Defender settings or any antivirus
  setting, or add antivirus exclusions.
- Change Windows' own services, or delete anything protected. Something marked Review is deleted only in Full mode (unused NuGet package versions) or when you tick it in Custom.
- Load anything into another program, draw an overlay, or change a graphics setting.
- Offer a tweak that turns off Windows Security, Windows Update, memory integrity, User
  Account Control or the firewall.
- Use the Windows pending-rename mechanism to delete files at restart.
- Connect to the internet. There is no network code: no update check, no telemetry, no
  crash reporting. You can confirm this by searching the source for `HttpClient`,
  `WebRequest` or `Socket`.

## Administrator rights

Bastion asks for administrator rights once, when it starts. Some programs it runs must
not run elevated, because a folder they read could make them start other programs. Git,
which Bastion asks whether build output is tracked, is the main one. Bastion starts these
with your own, non-elevated rights, taken from the Windows shell. If that is not
possible, git does not run, and the build output is marked **Review** instead of being
cleaned. File Explorer is opened the same way.

The command-line agent (`Bastion.Agent.exe`) does not need administrator rights to scan.
It asks for them only for a change that needs them.

## SmartScreen

Download the setup program only from the project's Releases page. Releases are not
code-signed yet, so Windows SmartScreen may warn you the first time you run the setup
program or Bastion. Choose **More info**, check that the publisher and file are what you
expect, then **Run anyway**.

## Antivirus false positives

Bastion starts processes with another token, controls services and deletes files. A
heuristic scanner can mistake that combination for malware. If your antivirus flags
Bastion:

1. Check the download's SHA-256 hash as shown above.
2. Report the file to your antivirus vendor as a false positive, for example through
   [Kaspersky OpenTIP](https://opentip.kaspersky.com/) or the
   [Microsoft Security Intelligence submission portal](https://www.microsoft.com/wdsi/filesubmission).
3. Open an issue on this repository with the product name, the detection name and the
   file it flagged.

Please do not turn off your antivirus or add exclusions for Bastion. Bastion never asks
you to.

During development, Kaspersky flagged the test assembly (not the app) as
`HEUR:Trojan.MSIL.Agent.gen`. The trigger was a test startup entry named after a virtual
machine product, compiled next to startup registry paths. The test data now lives in
JSON files read at run time, and the entry has a neutral name.

## Reporting a vulnerability

Please report security problems privately, through
[Report a vulnerability](https://github.com/xmoxd/BastionTweaker/security/advisories/new)
on the repository's Security tab, not in a public issue. Only you and the maintainer can
see the report. Include the version, the steps to
reproduce, and what you expected to happen.

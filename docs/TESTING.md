# Testing Bastion Tweaker

Bastion has two kinds of tests.

| | Ordinary tests | End-to-end tests |
|---|---|---|
| Project | `tests/Bastion.Tests` (xUnit v3) | `tests/Bastion.EndToEnd` (a program, not a test project) |
| What they drive | The managers and view models, against fakes and temporary folders | The real app window, with the mouse and keyboard, through UI Automation |
| What they change | Nothing on the machine | Windows itself: services, startup entries, tweaks, scheduled tasks, files |
| Where they run | Any PC and CI, with `dotnet test` | Only inside a disposable Windows 11 virtual machine |

Run the ordinary tests before every pull request. The end-to-end tests are for changes to
what the app does on a real machine, and before a release.

## Ordinary tests

```powershell
dotnet test Bastion.sln -c Debug -p:Platform=x64
```

A few tests need administrator rights and are skipped on a normal prompt; CI runs them.
None of them changes the machine: the registry, services, scheduled tasks, apps and the
component store are replaced by fakes, and files are created in temporary folders that are
deleted afterwards.

## End-to-end tests

### What they do and why they need a virtual machine

The runner starts Bastion and uses it the way a person would: it moves the mouse to a
control, clicks it and types. After every action it checks the machine itself, not the
window: the registry value, the service's start type, the file on disk, the scheduled
task. It covers every page:

- **Sample data:** every page opens with `--sample-data`, and its buttons leave the
  machine unchanged.
- **Background:** closing the window hides Bastion to the notification area and it keeps
  running; starting it again brings the same window back and the second copy ends;
  Notification history says Bastion is still running; the close request ends it. In
  sample data mode the two sample cards show, open their details and close, and Check
  for updates finds the fictional newer version without asking GitHub.
- **Home** and **Clean:** seeded build output, old and new temporary files, a file held
  open, a junction and a protected file end up in the right groups, and Clean now deletes
  only the safe ones, with and without git.
- **Clean modes:** Full also deletes a NuGet package version no project.assets.json refers
  to and unchanged for 120 days, keeps one a project uses and one changed today, and
  leaves build output without restore files. Custom deletes exactly what is ticked: a
  folder without restore files ticked by hand, with its warning, while the unticked safe
  build output stays and the git-tracked folder cannot be ticked. The confirmation lists
  each of these lines.
- **Large files:** big files and folders are listed and filtered by size and age, and a
  file in Program Files never is. A video moves to the second drive and matches by size
  and checksum; a folder holding a junction and a file with two names are refused with
  nothing changed; a 3 GB move is cancelled, leaving the original whole and no partial
  copy; and a disc image goes to the Recycle Bin. When the machine has only one drive, the
  host adds a 12 GB virtual disk after taking the checkpoint and deletes it after
  returning to the checkpoint.
- **Gaming:** a copy of the runner, added through Add a game, covers the monitor as a
  borderless game. A busy program started after it is held back (below normal priority
  and efficiency mode, and efficiency cores where the processor has them) and put back
  when the game closes; the game itself is never changed. Ending Bastion mid-session
  leaves the changes, and the next start repairs them and says so in History. The
  machine has no Nvidia graphics card, so the graphics advice is covered by ordinary
  tests with sample hardware.
- **Health:** the snapshots the earlier changes took and Before and after are shown; after
  a restart they are all still there, and Bastion adds one for the restart.
- **Startup:** seven kinds of startup entries are turned off and on, checked across a real
  sign-out and restarts by the marker each entry writes when it runs.
- **Services** and **Apps:** start types, start and stop, refusals, services to keep, and
  a test app removed through its own uninstaller.
- **Tweaks:** every tweak on and back, three of them across a restart, a tweak Windows put
  back, and "Recommended for this PC".
- **Locked files:** an app, a background process and a service holding a file; the
  Recycle Bin, Delete permanently, the refusals, and Delete at next restart across a
  restart.
- **History:** every change is listed, and Undo reverses a tweak and a service.
- **Setup:** the setup program's wizard, silent use, repair, refusal of an older version,
  the uninstaller's data question, links, and upgrades during a game session with the
  vault open (see `-Setup` below).
- **Settings:** build folders, exclusions, theme, accent contrast, the installed copy, the
  sign-in and weekly scans with their notification and automatic cleaning, and
  uninstalling from Installed apps. No
  console window may appear during an automatic scan or its notification; the runner
  looks for one every 50 ms.
- **Home** and **Tweaks** also check the navigation headers, and that "Smaller hibernation
  file" and "Turn off Widgets" are listed only where the runner itself finds that Windows
  can take them.
- **Vault:** the first run with its recovery key, one item of each type (with a test
  certificate made in the machine), copy and clipboard clearing, a 300 MB attachment,
  search and filters, item history, the generator and Quick add, Lock now, the growing
  wait after wrong passwords, the idle lock, locking with Windows, changing the master
  password, the recovery key, backups and restore, encrypted export and import, plain
  export, screen capture, expiry, the exposed-secrets scan and History.
- **Subscriptions:** every field and cycle, a due date across a month end, payments and
  price changes, cancelling, totals per currency and in a home currency, a refused card
  number, the calendar and Insights, a CSV round trip, and the protected file on disk.
- **Reminders:** after a real sign-in, the installed sign-in task shows the trial,
  renewal and vault reminders as notifications.

The vault steps type secrets made at run time and keep them only in memory; the log
records only their length. After every vault step the runner searches every file
Bastion wrote, History, the logs and the run's own results for each secret, as UTF-8 and
UTF-16, and reports only "secret N found in file". It also checks that every vault file
belongs to the signed-in user, not to Administrators, and that no Bastion process opened
a network connection. Links planted in the backups folder and on the Desktop must be
left alone, with the files they point to unchanged.

Some things cannot be done in the machine and are covered by ordinary tests instead:
Windows Hello (the machine has no camera, fingerprint reader or PIN for Hello), sleep,
and switching to another user. "Print" for the recovery key only checks that it opens.
"Show" (hold to reveal) is checked by the view model tests; in the machine the runner
checks instead that no secret ever appears in the window's text. When the vault step locks
Windows, the runner asks the host to sign back in: the host types the saved password into
the lock screen through Hyper-V's virtual keyboard, without printing it, and restarts the
machine if that does not work.

All of this changes Windows on purpose, so the runner refuses to start anywhere but a
disposable virtual machine. It needs both:

1. a virtual machine, recognised from the hardware it reports; and
2. the marker `C:\ProgramData\BastionE2E\marker.json`, made for that machine, which only
   `tools/e2e/Initialize-E2EGuest.ps1` creates.

On a real computer the runner stops before doing anything. A unit test checks that
Bastion's own manifest still asks for administrator rights, since the runner, already
elevated, starts Bastion without the prompt.

A step that Windows itself does differently on a newer build (a preview build, for
example) is reported as a **finding**, not a failure.

### Requirements

- A Hyper-V virtual machine with Windows 11 (build 22000 or later), x64, that you can
  throw away or return to a checkpoint. It must use standard checkpoints.
- A local administrator account in it with a password (a PIN alone is not enough).
- On the host: the .NET SDK, git, and Hyper-V. Your account must be an administrator or a
  member of Hyper-V Administrators; without either, the script asks once to run elevated.

### Run on Hyper-V

```powershell
./tools/e2e/Get-SetupFromBuild.ps1
./tools/e2e/Invoke-E2E.ps1 -VMName <name> [-GuestUser <machine>\<user>] [-Only <areas>] [-Fast] [-Package <zip>] [-Setup <folder>]
./tools/e2e/Invoke-E2E.ps1 -VMName <name> -VerifySignIn
```

- The first time, it asks for the test machine's sign-in with the standard Windows prompt
  (`-GuestUser` fills in the name). It checks the sign-in through PowerShell Direct and
  keeps it in `.e2e\guest-credential.xml`, encrypted for your Windows account. It is
  never printed, logged or committed. `-VerifySignIn` only checks and saves it.
- `-Only` limits the run to some areas, for example `-Only "Tweaks,Locked files"`. The
  opening safety checks always run. Some steps need an earlier area: Delete at next
  restart needs Bastion installed by the Setup or Settings steps, and History lists what
  the earlier areas changed.
- `-Setup` gives the run the setup programs. `Get-SetupFromBuild.ps1` (with `GH_TOKEN`
  set) finds the CI build of the commit you have checked out, downloads its `setup`
  artifact, checks the archive against the digest GitHub recorded at upload, checks that
  it holds exactly the files the build recorded, and each setup program's version against
  the version the build recorded, and leaves the checked files in
  `artifacts\setup-build\setup`. The build also makes an older setup program from the
  same code with a lower version. The test machine checks the files and versions again
  before it runs any of them.
- The Setup area uses the setup program the way a person and a script do: the wizard
  with and without a desktop icon (recording every page, and the access list of the
  folder setup runs from), cancelling on the Options page, the Start menu shortcut,
  `bastion-tweaker:` links (one real page, then paths, switches, quotes, long and odd
  input), repairing over a running Bastion and its background program, an older setup
  program refused, the uninstaller answered No and Yes and run silently, the ARM64 setup
  program refused on x64, and an upgrade over the older setup-installed version, with a
  game session holding a program back and the vault open. Upgrades from the data older
  versions left behind are covered by the ordinary tests, from the fixtures in
  `tests/Bastion.Tests/Upgrade/Fixtures`. The vault and the
  subscriptions list must come through each install and uninstall byte for byte. Last it
  opens a copy marked as downloaded from the internet, from standard rights and from
  administrator rights, and records what Windows shows. It needs `-Setup` and skips
  without it, and leaves this build installed for the Settings steps.
- `-Package` tests a zip of the published app, such as a portable zip from a release up
  to 0.5.1, instead of building the app, and writes its SHA-256 to the log. With `-Only Published` it runs
  the short pass over a release: the app starts, every page opens and a scan finishes.
  Nothing is cleaned or changed. The Published area runs only when it is named.
- The Upgrade area puts Bastion's own data aside, then places the data each earlier
  version wrote (reconstructed with sample data, in `tests/Bastion.Tests/Upgrade/Fixtures`)
  and checks that the app opens every page with nothing lost, nothing reset and no crash
  record, and puts the data back. Run it with `-Package` and an older release zip to see
  that it catches that version's crash at start.
- The Stress area restarts the machine and opens every page again and again straight
  away. The StartupSoak area hunts the crash once seen on Startup: 54 restarts, each
  opening Startup at a different moment in the first two minutes while the theme, the
  accent colour, an administrator prompt or the lock screen disturbs the window. It takes
  two to three hours and runs only when it is named. Windows keeps a full dump of any
  crash in the test machine, and the script reads each one with the Windows debugger from
  the host's Windows Kits into `dumps.txt` among the results.
- By default each action is slowed down and a caption at the top of the screen says
  what the test is doing, so you can watch in the virtual machine's window. `-Fast` turns
  both off.

The script builds the app and the runner, takes a standard checkpoint with a new name,
copies the build in, prepares the machine, and restarts it so the runner starts in the
signed-in desktop. When a step needs a sign-out or a restart, the host does it and the
runner carries on after the next sign-in. At the end, pass or fail, it copies the
results out, removes the automatic sign-in, returns the machine to the checkpoint and
deletes that checkpoint. Checkpoints that were already there are left alone. If returning
to the checkpoint fails, the checkpoint is kept and the script stops.

Progress goes to `.e2e\host.log`. The folder `.e2e` is ignored by git.

### Run inside the virtual machine, without a host

On a machine without Hyper-V, build on any PC, copy `.e2e\build` into the test machine and
run, as its administrator:

```powershell
./tools/e2e/Build-E2E.ps1
# inside the test machine, from the copied folder:
.\tools\Run-E2E.ps1 [-Only <areas>] [-Fast]
```

It asks you to type RUN, then for the account's password, only to sign back in after
restarts. The runner restarts and signs out the machine itself. Throw the machine away
afterwards.

### Results

Each run's results are in `.e2e\runs\<date-time>` (inside the machine,
`C:\BastionE2E\results`):

| File | What it holds |
|---|---|
| `summary.txt` | How many steps passed, failed, were skipped or gave a finding, and every failure and finding with its reason |
| `report.html` | Every step with its outcome, time, reason and picture |
| `shots\` | A picture of the screen after each step |
| `runner.log` | Every click, typed text and check |
| `state-before.json`, `state-after.json` | The startup entries, services, scheduled tasks, tweak values and installed apps before and after |
| `dumps\` | Only after a crash: Windows' full dump of BastionTweaker.exe, to open in a debugger |

After each run the script deletes the build (`.e2e\build` and `.e2e\package.zip`) and keeps
the five newest result folders. The settings, the saved sign-in and the logs stay.

### Adding a test

1. Find the area in `tests/Bastion.EndToEnd/Areas`, or add a class there with a `Create()`
   method and list it in `Running/Suite.cs`.
2. Add an `E2EStep` with an id, its area, and a title that says what a person would see.
   Set `Break` when Windows must sign out or restart after it, and `Limit` when it takes
   longer than five minutes.
3. In the step, prepare the machine with `Machine/Seed.cs` and the fixture programs in
   `Machine/Fixtures.cs`; drive the window through `context.App` (find controls by their
   automation id, and texts through `context.Text`, which reads the app's own
   `Resources.resw`); then check the machine with the probes in `Machine/`.
4. Leave the machine as you found it, unless a later step relies on the change.
5. Use `context.Finding` for a difference in how Windows behaves, and `context.Skip` when
   this machine cannot show what the step checks.

A control the test needs gets an `AutomationProperties.AutomationId` in the app's XAML.

### How the runner acts like a person

- **Clicks.** The runner scrolls a control into view with the mouse wheel before clicking it.
  If a notification from another program has popped up over the spot, it waits for the
  notification to go. Clicking a Bastion notification would start Bastion, and its UAC
  prompt would then hold the screen. Just after signing in, Windows may show its secure
  screen for a moment; a refused click waits up to a minute for the desktop and is tried
  once more.
- **Grouped lists.** Clean's lists are `ItemsRepeater`s, which UI Automation leaves out of
  its usual view. The runner finds each group in the window and walks up through the raw
  view to see which list holds it. After **Show all**, it reads the group once the added
  rows are shown.
- **Settings already in place.** A tweak that Windows already has before a step is noted
  and left alone. Turning it back would write Windows' default, not what the machine had.

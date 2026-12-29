# Developing Bastion Tweaker

This page is for people who build, test or change Bastion Tweaker. For what the app does
and how to use it, see the [README](../README.md); for what it changes on a machine, see
[SECURITY.md](SECURITY.md).

## Requirements

| | |
|---|---|
| Operating system | Windows 11 (build 22000 or later), x64 or ARM64 |
| SDK | .NET 10 SDK (pinned in `global.json`) |
| IDE (optional) | Visual Studio 2026 with the WinUI application development workload |
| Tools | git, used by the tests and by the build output check |

## Projects

| Project | Target | Purpose |
|---|---|---|
| `src/Bastion.App` | WinUI 3, Windows App SDK 2.x | Desktop app (`BastionTweaker.exe`). Views, controls, dependency injection and sample data mode (`SampleData`). |
| `src/Bastion.Presentation` | `net10.0` | View models (CommunityToolkit.Mvvm) and the formatting of every text the app shows. No WinUI dependency, so the tests drive the pages through it. |
| `src/Bastion.Core` | `net10.0` | Domain model, interfaces and the managers for startup entries, services, apps, tweaks, Unlock, automatic scans and History. No Windows dependencies. |
| `src/Bastion.Windows` | `net10.0-windows` | Windows implementations: registry, services, scheduled tasks, packages, cleaning, signatures, the trusted data folder, Restart Manager and handle listing, installing and notifications. Interop is generated with CsWin32 from `NativeMethods.txt`. |
| `src/Bastion.Background` | `net10.0-windows` Windows program | Runs the scheduled tasks' work without a window (`Bastion.Background.exe sign-in\|weekly\|notify`). |
| `src/Bastion.Agent` | `net10.0-windows` console | Command-line agent (`Bastion.Agent.exe`). Starts with the caller's rights; a command that needs administrator rights relaunches it elevated. |
| `src/Bastion.Catalog` | `net10.0` | Recommendations for known services and apps, and the tweak and item definitions, as JSON embedded in the assembly and validated by `Schema/catalog.schema.json`. |
| `tools/Bastion.Release` | `net10.0` console | Works out the next version and writes the release notes and changelog. |
| `tests/Bastion.Tests` | xUnit v3 | Workflow-level tests against fakes, fixtures and temporary folders. |
| `tests/Bastion.EndToEnd` | `net10.0-windows` program | End-to-end runner that drives the real app in a disposable virtual machine; see [TESTING.md](TESTING.md). |

## Build, test and run

```powershell
dotnet restore Bastion.sln
dotnet build Bastion.sln -c Debug -p:Platform=x64
dotnet test Bastion.sln -c Debug -p:Platform=x64
dotnet run --project src/Bastion.App -p:Platform=x64
```

Use `-p:Platform=ARM64` to build for ARM64; ARM64 tests need an ARM64 machine. Warnings
fail the build.

The app is unpackaged and carries the Windows App SDK runtime with it, so its output
folder runs without installing anything. It asks for administrator rights when it starts
(`requireAdministrator` in `app.manifest`).

To see every page without your own data, run the app with `--sample-data`. It replaces
every source that reads or changes the machine with an in-memory fictional PC (Contoso,
Fabrikam, a user named alex), keeps its data in a temporary folder that is removed when
the window closes, and needs no administrator rights: from a non-elevated prompt, set
`__COMPAT_LAYER=RunAsInvoker` before starting it. The release pictures are taken in
this mode.

No test in `tests/Bastion.Tests` changes the machine it runs on. Registry, services,
scheduled tasks, apps and the component store cleaner are replaced by fakes, and files are
created in temporary folders that are deleted afterwards. The end-to-end tests change
Windows on purpose and run only in a disposable virtual machine; see
[TESTING.md](TESTING.md).

## Publish

`dotnet run` does not put the agent next to the app. To get the folder a release ships,
use the publish script:

```powershell
./tools/publish.ps1 -Platform x64 -Rid win-x64 -Output artifacts/BastionTweaker-win-x64
```

It publishes the agent and the app into one folder, writes the SHA-256 of every file
there (except `BastionTweaker.dll` and `.pdb` files), publishes the app again with that list
embedded, and checks the result. **Install Bastion Tweaker** checks every copied file
against the list; `BastionTweaker.dll` is hashed by the running app itself. Anything that
changes the files, such as code signing, has to happen inside the script before the list
is written. `artifacts/` is ignored by git.

## Design

Every page and component is designed in Figma first, with the Windows UI kit, Segoe UI
Variable and Segoe Fluent Icons. The app uses standard WinUI 3 controls, a Mica backdrop
and theme resources, so it follows the system theme and accent colour. Each XAML file
names the Figma frame or component it implements in a comment at the top.

The logo is the star fort on the Figma page "Brand" (component "Brand / Logo"). Every
logo file is exported from it: `Bastion.ico` holds its renders at 16, 20, 24, 32, 40, 48,
64 and 256 pixels for the app, the agent and the window; `Bastion.png` (64 pixels) is the
title bar and notification icon; `BastionLogo.png` (256 pixels) is the README logo and is
not shipped with the app.

## Command-line agent

```text
Bastion.Agent.exe scan storage [--build-root <folder>]... [--exclude <path>]...
Bastion.Agent.exe clean storage [--plan] [--build-root <folder>]... [--exclude <path>]...
Bastion.Agent.exe clean storage --apply [<plan id>] [--exclude <path>]...
Bastion.Agent.exe journal list
Bastion.Agent.exe exclude add|remove <path>
Bastion.Agent.exe exclude list
Bastion.Agent.exe startup list
Bastion.Agent.exe startup changes
Bastion.Agent.exe startup set <id> on|off
Bastion.Agent.exe startup undo <change id>
Bastion.Agent.exe tweaks list
Bastion.Agent.exe tweaks on|off <id>
Bastion.Agent.exe uninstall
```

`uninstall` works only from the installed folder; Installed apps runs it.

The scheduled tasks run `Bastion.Background.exe`, a Windows program with no console, so
nothing appears on screen while it works. It accepts exactly one of three words and
nothing else: `sign-in` and `weekly` run the automatic scan with the task's rights, then
start `notify` with the signed-in user's own rights to show the notification and the
user's reminders. All three work only from the installed folder.

The agent starts with the caller's rights (`asInvoker`). A command that needs
administrator rights relaunches the agent elevated, in its own window, and returns that
run's exit code. The app does its work, tweaks included, in its own elevated process and
does not use the agent.

### Storage scan

`scan storage` runs one detector per category and prints the findings as JSON on
standard output, with progress on standard error. It only reads.

| Category | What is reported |
|---|---|
| `nuGetCache` | NuGet folders at the locations `dotnet nuget locals all --list` reports |
| `buildOutput` | `bin` and `obj` folders beside a project file, under the build roots (default: each profile's `source` folder) |
| `temporaryFiles` | Your temporary folder |
| `windowsTemporaryFiles` | `Windows\Temp` |
| `otherUsersTemporaryFiles` | The temporary folders of other accounts on the PC |
| `componentStore` | What component cleanup could reclaim from WinSxS, as DISM reports it |
| `androidEmulator` | Emulator devices and system images, with last-used dates |
| `developerKit` | .NET SDKs, .NET pack versions and Windows SDK versions older than the newest installed |
| `systemFile` | Page file and hibernation file, with usage and settings |
| `virtualMachine` | Hyper-V and VMware disks and checkpoints |
| `gameInstall` | Games of 4 GiB or more on the system drive |
| `protectedFolder` | `Windows\Installer`, `ProgramData\Package Cache` and `WinSxS`, which are never deleted from |

Each finding has a path, its size on disk and logical size, a safety level (`safe`,
`review`, `protected`), an explanation key with English text in the app resources, and
an action (`delete`, `move`, `compact`, `settingsChange`, `none`). Any finding that is,
lies inside or contains a protected folder is forced to `protected`. The folder walk
never follows junctions or symbolic links. Run unelevated, the scan reports the
component store and other accounts' folders as unreadable.

The component store is analysed with `DISM /Online /Cleanup-Image /AnalyzeComponentStore`,
which takes about ten minutes when elevated. `scan storage` runs it; the app's scan
never does. On the Clean page it runs only when you press **Measure**, and the last
measurement is kept, with its date, under `%ProgramData%\Bastion Tweaker\component-store`.

### Build output

A `bin` or `obj` folder is `safe` only when a build evidently made it and nothing in it
belongs to the source tree:

- **Restore evidence.** The `obj` folder holds `project.assets.json` or a
  `*.nuget.g.props` file at its top level or one folder down (`obj\<name>\`), never
  deeper, and neither folder is a link. A `bin` folder qualifies only when such an `obj`
  folder sits beside it. Otherwise the folder is `review`.
- **Not tracked by git.** Bastion asks git whether it tracks any file inside the folder.
  If it does, or git fails, the folder is `review`. If git does not answer within 10
  seconds it is stopped and the folder is `review` with its own reason. If git is not
  installed or the folder is in no repository, restore evidence alone decides.

Git runs once for each repository, not for each folder. The repository is found by
looking up from each folder for a `.git` entry, which only reads the file system, so
folders outside every repository never start git. From the top of each repository one
`git ls-files -z --cached -- ":(glob,icase)**/bin/**" ":(glob,icase)**/obj/**"` lists
the tracked files under any `bin` or `obj` folder, and each folder's answer is read from
that list. Up to four repositories are asked at a time.

A repository's configuration can make git start other programs, so git runs with care:
its full path is found once on `PATH` (relative entries ignored); it runs from the
Windows system folder with the repository passed with `-C`, with
`-c core.fsmonitor=false -c core.hooksPath=`, English messages, no prompts and no
optional locks. When Bastion runs elevated, git runs with the user's own unelevated
rights from the shell. If that is not possible, git does not run and the folder becomes
`review`.

### Exclusions

An excluded path never appears in findings or plans, and the deleter refuses it too.
Paths are compared case-insensitively on whole segments: excluding `...\artifacts`
covers `...\artifacts\bin` but not `...\artifacts2`. A run excludes its `--exclude`
paths, the kept list (`%ProgramData%\Bastion Tweaker\settings\exclusions.json`, edited with
`exclude add|remove` or on the Settings page) and the repository that contains the
running agent.

### Storage clean

A clean deletes only safe findings in these categories: build output, the NuGet HTTP
cache, and temporary files (yours, `Windows\Temp` and other accounts' Temp folders).
Component store cleanup (`DISM /Online /Cleanup-Image /StartComponentCleanup`, never
`/ResetBase`) runs only when ticked on the Clean page, last, after the deletions. A plan
made with `clean storage --plan` never includes it.

`clean storage --plan` lists exactly what would be deleted, with sizes, prints it as
JSON and saves it under `%ProgramData%\Bastion Tweaker\plans`. `clean storage --apply` deletes
what the plan lists, under rules checked again at deletion time:

- A plan older than 10 minutes is refused (exit code 4).
- Each item must sit directly in a root a clean may touch, worked out again on this
  machine, so an edited plan cannot reach further than a fresh one.
- Every file, folder and link is opened by handle without following reparse points; its
  final path must lie inside the allowed root, and it is deleted through that handle.
  Links are removed as links and never entered.
- A `bin` or `obj` folder is deleted only while a project file still sits beside it and
  its restore evidence is still there.
- Temporary files created or written in the last 24 hours stay.
- Excluded paths and anything inside `Windows\Installer`, `ProgramData\Package Cache`
  or the component store are skipped, whatever the plan says.
- Files in use, access denied or already gone are skipped with the reason, and the rest
  continues.

Every run writes one record to `%ProgramData%\Bastion Tweaker\journal`; `journal list` prints
them, newest first.

### Startup

Turning an entry off never deletes it. Run keys and Startup folder items are turned off
and on through the `StartupApproved` values, as Task Manager does; scheduled tasks are
disabled and enabled. Tasks under `\Microsoft\Windows` are not listed. A task whose trigger is
not sign-in is listed under Background tasks with its schedule. Every change is written
to `%ProgramData%\Bastion Tweaker\journal\startup` and can be undone.

### Tweaks

Tweaks are data in `src/Bastion.Catalog/Definitions/tweaks.json`: an identifier, name
and explanation keys, group, risk (`safe` or `yourChoice`), the Windows builds and
editions it applies to, whether a restart is needed, and a list of operations. Each
operation is one of four kinds, `registryValue`, `powerSetting`, `scheduledTask` or
`optionalFeature`, with the applied value, the default and the allowed range of a
previous value. Code knows only these kinds; there is no code for a single tweak.

Before a tweak is applied, the previous value of each operation is recorded under
`%ProgramData%\Bastion Tweaker\tweaks`. Turning it off, or Undo in History, writes that
value back after checking its type and range against the catalog. A tweak that does not
apply to this Windows build is hidden. On start and during automatic scans, the applied
tweaks are compared with the machine, and any that Windows has changed back are counted
on the Tweaks item and in the page's banner. `TweakSafetyPolicy` refuses any definition
that touches Windows Security, Windows Update, memory integrity, User Account Control or
the firewall, whatever the catalog says; a test checks the seed list against it.

### Locked files

The page is called Locked files; its code keeps the older name Unlock (`UnlockManager`,
`UnlockViewModel`).

Holders are found by a helper process, `Bastion.Agent --find-holders <path> [--folder]`,
which writes one JSON line per finding. It first opens the item the way a delete would
(delete access, no sharing, without following links or recalling cloud files); if that
works nothing holds it and the answer comes at once. Otherwise it asks the Restart Manager
and then lists open handles, asking each for its path on a worker thread with a 250 ms
limit, because a folder watched for changes doesn't answer until it changes. The app
ends the helper after 8 seconds, or after 2 seconds without a line, and shows "couldn't
finish checking" with whatever was found. The whole lookup is limited to 10 seconds.

Each holder's process is opened when its line arrives and that handle is kept; actions
check the image path and start time through it and never look the number up again.
"Move to Recycle Bin" runs `Bastion.Agent --recycle <path>` with the signed-in user's
own rights and cancels the move if the shell would delete permanently instead. "Delete
permanently" uses the cleaner's deleter. "Delete at
next restart" is stored under `%ProgramData%\Bastion Tweaker\unlock` and carried out by
the installed sign-in task, with the policy checked again.

## Recommendations

`src/Bastion.Catalog/Definitions/services.json` and `apps.json` hold the
recommendations: Keep, Safe to turn off, Start when needed or Suggested to remove, each
with a reason. An entry matches by service name (wildcards allowed), app name or
publisher. A service is a Windows service when its executable is under the Windows
folder and its publisher starts with "Microsoft"; those are read-only. An app is
Suggested to remove only when the catalog suggests it and either its hardware is absent
or it has not been used for 90 days. Last use comes from Prefetch, which needs
administrator rights.

## Releases

Releases are made by the **Release** workflow (`.github/workflows/release.yml`), run by
hand on `main`. It has `contents: write` as its only permission.

1. Runs the full test suite.
2. `tools/Bastion.Release prepare` works out the version from the conventional commits
   since the last `vX.Y.Z` tag: `feat` raises the minor number, `fix` and `perf` the
   patch number, and `!` or a `BREAKING CHANGE:` footer the major number. Other types
   (`docs`, `test`, `ci`, `chore`) release nothing on their own. The first release, before
   any tag, uses the version in `Directory.Build.props` as it is (0.5.0). It writes
   the version to `Directory.Build.props`, adds the release to `CHANGELOG.md` and writes
   the notes. Notes written by hand in `docs/release-notes/X.Y.Z.md` replace the
   generated ones for that version, and let the first release go ahead without a `feat`
   or `fix` commit. Either way the notes must be short and plain, or the release stops:
   a title line, then at most six bullet points of one short sentence each (100
   characters at most), under `### New`, `### Improved` or `### Fixed`, in that order. No
   paragraphs.
3. Publishes the app and agent for x64. A commented signing step sits here.
4. Builds the setup program, `BastionTweaker-<version>-setup-x64.exe`.
5. Commits the version and changelog as `chore(release): vX.Y.Z`, tags `vX.Y.Z` and
   pushes both.
6. Creates the GitHub release with the notes and one file: the setup program.

The README shows one picture, `docs/images/home.png`: the Home page in sample data mode.
It is the only picture outside `src/Bastion.App/Assets` that `tools/check-repo.ps1`
allows; CI fails on any other. It also fails on personal data: a `C:\Users\` path with a
user name other than the sample names (alex, Contoso, Fabrikam), an email address that is
not a GitHub private address or a sample, and a commit whose author or committer is not a
GitHub private address. To take new pictures, run the **CI** workflow by hand: its
Screenshots job runs `tools/capture-screenshots.ps1` and uploads every page in light and
dark as a workflow artifact.

To see what the next release would be without changing anything:

```powershell
dotnet run --project tools/Bastion.Release -p:Platform=x64 -- next
```

CI (`.github/workflows/ci.yml`) checks the repository contents, builds x64 and ARM64 and
runs the tests on every push and pull request.

## Conventions

- Commits follow Conventional Commits with a scope, such as `feat(services): ...` or
  `fix(app): ...`, because the release version and notes are built from them.
- C# follows the project's coding style: explicit types (no `var`), file-scoped
  namespaces, one public type per file, enums in `Enums` folders, members grouped in
  ordered `#region` blocks, no expression-bodied members. `.editorconfig` enforces what
  the compiler can check.
- Every text the app shows lives in `src/Bastion.App/Strings/en-US/Resources.resw`.
  View models use the keys in `StringKeys`; a test checks that each key has text. A text
  with a count has a `_One` twin for the singular.
- Package versions live in `Directory.Packages.props`; the product version lives in
  `Directory.Build.props` and is changed only by the Release workflow.
- Catalog JSON must validate against `src/Bastion.Catalog/Schema/catalog.schema.json`;
  the tests enforce it.

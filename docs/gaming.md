# Game sessions

A game session stops background work from causing stutter while a game is in front. It
only uses Windows' own scheduling features on *other* programs. It never touches the
game's process, never injects anything, never draws an overlay, and never touches
anti-cheat software, antivirus or drivers.

## When a session starts

A session starts when a recognised game's window is in front and covers its screen
(full screen or borderless). Bastion recognises:

- the install folders found for Steam, Epic Games, the Xbox app, and the Uninstall
  entries of GOG, the EA app, Ubisoft Connect, Battle.net and other game publishers;
- programs you add on the Gaming page.

A folder too broad to be one game's, such as a drive root, `Program Files` or a profile
folder, is never treated as a game.

| Mode | What runs |
|---|---|
| Off | Nothing. |
| On | Sessions run while Bastion is open. |
| Automatic | A sign-in task starts `Bastion.Background.exe game-watch`, one small program that waits for the window in front to change. It needs the installed copy of Bastion; the page says so. |

Only one Bastion program runs sessions at a time: the app and the background program
share a named lock, and the one that holds it does the work.

## Watching the window in front

The foreground watcher uses the **out-of-process** form of the Windows event hook only
(`SetWinEventHook` with `WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS`). Windows
delivers the events to Bastion's own thread; **nothing of Bastion's is ever loaded into
another program**. Bastion imports no in-process hook (`WINEVENT_INCONTEXT`,
`SetWindowsHookEx`) and no way to write to or start threads in another process. The
tests in `tests/Bastion.Tests/Gaming/GamingSafetyTests.cs` fail if any of this changes.

Outside a session the watcher is event-driven and polls nothing: it wakes only when the
window in front changes, and while a recognised game is in front, when that game's window
moves or is resized. Sampling every 5 seconds runs only while a session is active.

## How Bastion opens other programs

All process access for sessions goes through `GameProcessAccess`, and asks for the
minimum:

| To | Rights asked for |
|---|---|
| Read a program's path, start time, processor time and disk use | `PROCESS_QUERY_LIMITED_INFORMATION` |
| Change priority, efficiency mode and core placement | `PROCESS_QUERY_LIMITED_INFORMATION`, `PROCESS_SET_INFORMATION`, `PROCESS_SET_LIMITED_INFORMATION` |

`PROCESS_SET_LIMITED_INFORMATION` is what Windows requires for CPU sets
(`SetProcessDefaultCpuSets`); `PROCESS_SET_INFORMATION` covers priority and efficiency mode.
No handle ever carries memory read or write, thread, termination or duplicate-handle
rights. The game is only ever opened for limited query.

## What a session does

Each action can be turned off on the Gaming page.

| Action | How |
|---|---|
| Hold back busy programs | Every 5 seconds Bastion looks at the programs in your Windows session. A program that keeps half a processor core or 8 MB/s of disk busy for two samples in a row (about 10 seconds), such as a build, a package manager or an update, gets below-normal priority and efficiency mode (EcoQoS). This is continuous: a compiler that starts an hour into the game is held back then. Programs on the "Always hold back" list are held back when the session starts. |
| Keep busy programs on efficiency cores | On processors with performance and efficiency cores, a held-back program that stays busy is limited to the efficiency cores with CPU sets (not affinity). |
| Pause Bastion's own scans | Automatic scans wait until the session ends. |
| Stop services that start when needed | Off by default. Stops running services that the catalog lists as safe to stop and that are set to start when needed. |
| Close these apps | Only apps you put on this list, and Bastion asks when you add one. They are asked to close (`WM_CLOSE`); nothing is ever ended forcibly. |

A program is skipped, whatever the lists say, when it is:

- the game, any program it started, or anything inside the game's folder;
- anti-cheat software (from the catalog);
- antivirus: Microsoft Defender and every product registered with Windows Security;
- a Windows, shell or graphics driver helper program from the catalog, a launcher, a
  protected or critical process, or a program at high or real-time priority;
- in another Windows session, or Bastion itself;
- on the "Never hold back" list.

## Putting everything back

Before each change Bastion writes the program's original priority, efficiency mode and
CPU sets to a protected record (`game-session\active.bin` in Bastion's administrators-only
data folder, encrypted for your Windows user). A program is identified by its process id,
start time and path, so a reused process id is never changed back by mistake.

Everything is put back, newest change first, when the game exits or has been in the
background for the time you choose (2 minutes by default). A service is started again only
if Bastion stopped it. If Bastion or the computer stops during a session, the next start
of the app or the background program repairs it from the record and writes "Repaired after
an interrupted session" to History. Every session goes to History with its summary.

## The summary

After a session the Gaming page shows how long it lasted, which programs were held back,
and the five background programs that used the most processor and disk while the game was
in front, with a suggestion where the catalog has one.

## The catalog

`src/Bastion.Catalog/Gaming/gaming.json`, checked against
`Schema/gaming.schema.json`, lists the programs sessions never touch (Windows and driver
helpers, anti-cheat, antivirus, launchers), the services they may stop and the suggestions
for busy programs. Entries are file names.

## Graphics advice

The Graphics section of the Gaming page gives recommendations only. Bastion changes no
graphics setting; each recommendation opens the Nvidia app or the Windows Settings page
where you can change it yourself. If the Nvidia app is not installed the button is hidden
and the page says so; no web page is opened.

Bastion reads, without changing anything:

- the graphics cards, driver version and date (Windows' video controller list);
- each display's resolution, refresh rate, the highest refresh rate Windows offers at that
  resolution, HDR (Windows' display configuration), and variable refresh as the display's
  EDID reports it (an AMD FreeSync or HDMI Forum range, a DisplayID Adaptive-Sync block,
  or a wide range-limits descriptor);
- hardware-accelerated GPU scheduling, variable refresh rate, optimizations for windowed
  games and Game Mode from Windows' own settings;
- with an Nvidia card, the driver's global settings: vertical sync, low latency mode, power
  management mode, the frame rate limit and G-SYNC.

The Nvidia settings come from Nvidia's own driver library, `nvapi64.dll`. Bastion loads it
**only by its full path inside the Windows system folder**, never by name through the
search path, and **only after Windows verifies its signature and the signer is NVIDIA
Corporation**. If either check fails, the card is shown without its global settings and
the recommendations about them say "Not read". The library is loaded into Bastion's own
process, read, and unloaded.

### Where each recommendation comes from

The rules live in `src/Bastion.Catalog/Gaming/graphics.json` (schema
`Schema/graphics.schema.json`): each names the condition it applies under, the reason,
its sources and a confidence label. Only Nvidia's and Microsoft's own guidance is used.

| Recommendation | Applies when | Confidence | Sources |
|---|---|---|---|
| Use the display's highest refresh rate | A display runs below the highest rate Windows offers at its resolution | High | Microsoft, [Change the refresh rate on your monitor in Windows](https://support.microsoft.com/en-us/windows/change-the-refresh-rate-on-your-monitor-in-windows-c8ea729e-0678-015c-c415-f806f04aae5a) |
| Pair G-SYNC with vertical sync | A variable refresh display, and vertical sync not on in the driver | Medium | Nvidia, [How To Reduce Lag - A Guide To Better System Latency](https://www.nvidia.com/en-us/geforce/guides/gfecnt/202010/system-latency-optimization-guide/) |
| Keep the frame rate just under the refresh rate | A variable refresh display and no limit below its refresh rate | Low (Nvidia gives no fixed number) | Nvidia, How To Reduce Lag; [Manage 3D Settings (reference)](https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/nv3d/Manage_3D_Settings_(reference).htm) |
| Turn on low latency mode | Low latency mode off | Medium | Nvidia, Manage 3D Settings (reference); How To Reduce Lag; [Game Ready Driver: Ultra-Low Latency Mode](https://www.nvidia.com/en-us/geforce/news/gamescom-2019-game-ready-driver/) |
| Leave power management to the driver | "Prefer maximum performance" set for all programs | Low | Nvidia, Manage 3D Settings (reference) |
| Turn on hardware-accelerated GPU scheduling | Windows offers it and it is off | High on a card that runs DLSS Frame Generation, otherwise Medium | Microsoft, [Hardware Accelerated GPU Scheduling](https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/); Nvidia, [Streamline SDK](https://developer.nvidia.com/rtx/streamline/get-started) |
| Check for a newer driver | The Nvidia driver is more than 180 days old, judged by its date only, since Bastion does not go online | Low | Nvidia, [NVIDIA App Officially Released](https://www.nvidia.com/en-us/geforce/news/nvidia-app-download-and-features/) |
| Turn on optimizations for windowed games | The setting is off | Medium | Microsoft, [Optimizations for windowed games in Windows 11](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11) |
| Turn on variable refresh rate | A variable refresh display and Windows' setting off | Medium | Microsoft, [Navigating the redesigned Graphics Settings page](https://devblogs.microsoft.com/directx/navigating-the-redesigned-graphics-settings-page/) |
| Keep Game Mode on | Game Mode turned off | Low | Microsoft, Settings > Gaming > Game Mode |

Without an Nvidia card the page says "No Nvidia graphics card found" and shows the
Windows-side recommendations only.

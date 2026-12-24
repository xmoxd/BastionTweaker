# PC health

The Health page shows how the PC is doing over time, from snapshots Bastion takes itself.
Nothing on the page changes anything.

## What a snapshot holds

| Measure | Where it comes from |
| --- | --- |
| Start-up time | Windows' own diagnostics record: event 100 in the `Microsoft-Windows-Diagnostics-Performance/Operational` log. Windows writes it a little after each start; a snapshot taken before then gets it once it is written, checked once a minute for up to 30 minutes. |
| Running processes | A count of the processes running when the snapshot is taken. |
| Memory in use when idle | Memory in use, measured only after a quiet minute with no keyboard or mouse input. When the PC is busy, Bastion fills it in later. |
| Startup apps turned on | The entries the Startup page shows as on. |
| Free space | Free space on the Windows drive. |

A measure that cannot be read stays empty and says so, rather than stopping the snapshot.

## When Bastion takes one

- At Bastion's first start.
- After each clean, tweak, startup change or service change. Changes made within a few
  seconds of each other share one snapshot, which says what they were, for example
  "After turning off 3 startup apps".
- After Windows started again, when the app next starts. Bastion tells a new start from
  the time Windows has been running, so it does not wait for the diagnostics record.

The command-line agent takes a snapshot after each change it makes too. The background
program takes none.

## Trends and Before and after

Each measure shows its current value and a small trend of the recent snapshots. **Before
and after** compares the first snapshot with the latest one and says, for each measure,
whether it got better, worse or stayed the same.

## Where the snapshots are kept

In one file in the `health` folder of Bastion's data folder, `%ProgramData%\Bastion
Tweaker`, which only administrators and SYSTEM can change. The first snapshot is always
kept for the comparison; past the limit, the oldest of the others are removed.

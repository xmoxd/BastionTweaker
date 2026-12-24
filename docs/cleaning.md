# Cleaning

The Clean page has two views: **Clean**, which deletes what a scan finds, and **Large
files**, which lists the biggest files and folders on the drives you choose and moves or
recycles the ones you pick. Both run with the rules below; nothing on either view changes
anything until you confirm it.

## Clean modes

A scan sorts what it finds into **Safe to clean** and **Review**. The mode decides what
**Clean now** takes from that plan. Whatever the mode, Bastion only ever takes items the
plan offers, so a protected item is never in a plan and can never be selected.

| Mode | What Clean now takes |
| --- | --- |
| Quick | The safe items: build output with restore evidence, package caches and temporary files older than 24 hours. |
| Full | The safe items, plus NuGet package versions in the global packages folder that no project uses. |
| Custom | Exactly what you tick. Every group and item has a tick box, with a running total. |

The confirmation lists exactly what will happen, one line per group: what is deleted,
what is skipped because you unticked it, and whether the Windows component cleanup runs.

### NuGet package versions

A version in the global packages folder counts as unused only when both are true:

- no `project.assets.json` under your build folders refers to it; and
- none of its files has changed in the last 90 days.

Bastion uses the time a file was last changed, never the time it was last read, since
Windows does not keep the last access time up to date by default. A version that is used,
or changed recently, stays, and the Review group says which reason applies.

### Build output without restore files

A `bin` or `obj` folder whose project has no `project.assets.json` or `*.nuget.g.props`
file could be something other than build output. Full leaves these folders whatever their
age. You can tick them yourself in Custom, where the group warns that Bastion could not
confirm they are build output. A folder that git tracks can never be ticked.

### Never offered

Android devices and system images, virtual machines, the page file, developer kits and
games are shown for review only and cannot be ticked. Deleted items do not go to the
Recycle Bin.

## Virtual machine checkpoints

The Review group for virtual machines lists each Hyper-V machine's checkpoints with their
size and date, and **Open Hyper-V Manager**. Bastion never deletes a checkpoint; delete
one from Hyper-V Manager, which merges its disk safely. VMware snapshots are noted but not
listed.

## Large files

Large files scans the drives you tick with the same disk map as the scan, with your own
rights, not administrator rights. It lists files of 100 MB or more, and folders of that
size that are more than their big files: a folder that is mostly one or two big files is
left out in favour of those files, and a folder is left out when a folder inside it is
listed. A game's folder is listed whole, as the game.

It never lists the Windows folder, Program Files, the protected folders the cleaner never
touches, or anything inside an installed program's folder. A folder holding one of those
is never listed itself.

Filters narrow the list by size (100 MB to 10 GB or more) and by when an item last
changed (any time to not in 2 years). Each row has:

- **Open folder**, which opens File Explorer at the item.
- **Move to Recycle Bin**, which follows the same rules as Locked files: it runs with your
  own rights, and when the item cannot go to the Recycle Bin nothing is deleted.
- **Move to another drive**, below.

### Move to another drive

The dialog shows where the item will go: **Moved from C** on the destination drive, then
the item's folder as it is under your user folder, so `C:\Users\alex\Videos\Recordings`
goes into `D:\Moved from C\Videos`. It checks the free space first, with a margin. A move
then runs in three steps, with progress and Cancel:

1. **Copy.** Every source file is held open from the start of the copy until it is
   removed, with only read sharing, so nothing can write to, rename or delete it. A file
   another program has open for writing refuses the move. The destination folders and
   files are created as new only; if anything of the same name exists, the move is
   refused. Each file is copied through the held handle and hashed with SHA-256.
2. **Check.** Every copy is read back and compared with the source by size and hash.
3. **Delete the original.** Only when everything is copied and checked, each original is
   removed through the very handle that was held, the same way the cleaner deletes.

A folder move is all or nothing. A failure or a cancel before step 3 removes everything
the move created and leaves the source untouched; the dialog says which file it was.

Bastion refuses, with the reason and before copying anything:

- a link or junction, or a folder that holds one (links are never followed);
- a file that is only in the cloud and would have to be downloaded;
- a file encrypted for you by Windows (EFS), since a copy could lose that;
- a file with more than one hard link, since moving one name would not free its space;
- a destination on the same drive or inside what is being moved;
- a game's folder: move it from the game's launcher instead, and the dialog says how;
- anything that is, holds or lies in a system, protected or installed program's folder.

Every move that happened is written to History.

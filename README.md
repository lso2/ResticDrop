# ResticDrop

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6.svg?logo=windows&logoColor=white)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4.svg?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-7.3-239120.svg?logo=csharp&logoColor=white)
![UI](https://img.shields.io/badge/UI-WPF-1f6feb.svg)
![Version](https://img.shields.io/badge/Version-2.2.0-success.svg)
![License](https://img.shields.io/badge/License-Source--available-blue.svg)

Back up your computer to a server you own. Everything is encrypted on this machine before it leaves, every version is kept, and any single file can be pulled back out months later.

Drop a folder on the window and it uploads. Set a schedule and it keeps running on its own. Browse what is stored, open a file straight out of a backup, and restore what you need.

![Browsing inside a backup: Desktop, Documents, Downloads, Music and Pictures listed as folders, with Preview, Compare and Restore underneath](screens/resticdrop-files.png)

## Your files, still your files

A backup is worth what you can get back out of it. ResticDrop opens a snapshot as a folder list, so walking into Documents and finding the version from three weeks ago works the way it does in Explorer. Back, forward and up arrows behave as expected, and a filter narrows the current folder as you type.

Pull back one file, one folder, or everything. Preview hands a file to whatever Windows opens it with, so a document can be checked before anything is written to disk. Compare puts the copy from the backup beside the copy on your machine with the differing lines marked.

Restoring shows what will be written and where, counts anything already at the destination, and offers to copy those into a timestamped folder first.

## Owning your backups

Keeping encrypted, versioned backups on hardware you control has been a systems administrator's job. It has meant a terminal, environment variables set by hand, a cron entry, and a restore procedure you had to remember under pressure. The alternative on offer has been a consumer service that holds your files on somebody else's cloud for a monthly fee.

ResticDrop puts that capability in a window. The destination can be a spare machine in the next room, a NAS, a VPS, or a rented box in a datacenter. That machine stores ciphertext and never holds a key, so whoever runs it cannot read what is on it.

Started the way the Setup tab describes, the server also refuses every delete request. This computer can write backups to it and cannot destroy them, which is the property that survives ransomware and a mistake made at 2am.

## The engine underneath

[restic](https://restic.net) does the real work. It is an established open source backup program that splits files into chunks, drops duplicates, encrypts everything locally, and uploads only what changed since last time. ResticDrop starts it, reads what it reports, and wraps it in a window.

The repository stays a plain restic repository. The command line opens the same backups, so nothing here locks you in.

## Summary

Every restic front end backs up a fixed list of paths on a timer. None of them lets you hand it a folder right now and watch it go. ResticDrop does that, with:

- 🔒 **Yours, not rented**: the destination is a machine you control, and it stores ciphertext it cannot read
- 📂 **Open a backup like a folder**: walk the tree, preview a file in its own application, and pull back one file or the lot
- 📥 **Drop and go**: drop folders or files on the window and they upload as their own snapshots
- 🗂️ **Profiles**: one repository each, switched from the header, with every tab following the selection
- ⏰ **Schedules**: recurring backups mirrored into Windows Task Scheduler and run with no window
- 📜 **History**: every run this app made, including the failures that never produced a snapshot
- 🔐 **DPAPI at rest**: passwords encrypted under your Windows account before they reach disk
- ⚡ **Cached listings**: a snapshot id never changes, so its listing is stored compressed and read back in under a second
- 📘 **Setup guide built in**: a navigable document covering Tailscale, rest-server, restic, and the repository
- 💾 **Plain local files**: settings, schedules, and history are three JSON files you can read and back up

## Features

### Transfer queue

![The Transfer tab with the drop zone and the upload queue](screens/resticdrop-transfer.jpg)

Drop a folder or a file on the drop zone and it joins the queue. Items run one at a time. The grid shows name, status, a progress bar, and live byte and file counts read from restic's JSON stream.

Stopping a transfer keeps every chunk already uploaded in the repository, so the next run resumes where it stopped.

A path already queued is ignored on a second drop. A path already uploaded queues again on purpose, since restic deduplicates and the second run captures whatever changed.

**Show what gets skipped** above the queue holds one pattern per line, matched against file and folder names and applied to every item. A folder name skips the whole folder. The list is saved with the profile, so it survives a reinstall and is the same list the next queue uses. It starts at `.bak`, `.bak-*`, `*.bak`, `node_modules`, `build`, `.gradle`, `*.tmp`, `*.filepart`, `ext4.vhdx`, `$RECYCLE.BIN` and `System Volume Information`.

Archive dumps are what this is for. A source tree carrying versioned `.7z` snapshots of itself is mostly those archives by size, and each one differs from the last in every byte, so they defeat the deduplication the rest of the repository depends on. One measured tree went from 119.96 GB to 16.79 GB with the starting list alone.

### Profiles

Each profile is one repository with its own server, credentials, upload limit, and host tag. Pick one in the header and the Transfer, Browse, and Schedule tabs all follow it.

The repository can be given two ways. **Separate fields** assembles the URI with the credentials percent-encoded, so a password containing `@`, `:`, `/`, or `#` needs no escaping. **Full URI** takes anything restic accepts, including `sftp:` and S3. Switching between the two carries the values across.

![The Settings tab with the profile list and the connection fields](screens/resticdrop-settings.jpg)

### Snapshot browser and restore

The Browse tab pairs a snapshot table with the file manager shown at the top of this page. Panes arrange three ways: one at a time, stacked, or side by side. Right click a row to open, preview, compare, restore or copy a path, and right click a snapshot for its full id, host, tags and every source path.

Extracting a file runs behind a progress window with a byte count and a Stop that kills restic and removes the partial copy.

Listing goes through `restic ls`, since the FUSE driver `restic mount` needs does not exist on Windows. A snapshot is listed once, indexed by path, and cached on disk against its id. Measured on a snapshot of 37,933 entries: 9.8 to 14.0 seconds for the first listing over the network, 0.45 to 1.5 seconds from cache.

### Schedules

A schedule holds a profile, a list of paths, a list of excludes, and a frequency of daily, hourly, or every N minutes. Saving writes a matching Windows Task Scheduler entry under `\ResticDrop\`, which invokes the app with `--run "name"` and no window.

**Run now** fires one immediately. **Task status** asks Windows what it actually holds, which catches a task deleted outside the app.

![The Schedule tab with a daily schedule selected](screens/resticdrop-schedule.jpg)

### History

Snapshots live in the repository, so the repository has nothing to say about a run that failed before writing one. The History tab records every run this app made, manual or scheduled, with the profile, the tag, the bytes added, and the snapshot id or the error.

![The History tab listing manual and scheduled runs](screens/resticdrop-history.jpg)

### About and support

An About tab carries the version read from the assembly, what the app does and does not do, and links to plexpixel.com, QuickPane and MultiDesk. A support link sits at the bottom right of the Transfer tab, at the end of the setup document, and on the About tab.

### Setup guide built in

The Setup tab is a document with a section list down the left. Clicking a section jumps to its heading, and scrolling moves the selection to whichever heading has reached the top. It covers the prerequisites, Tailscale and what skipping it costs, rest-server with append-only, installing restic, creating the repository, filling in this app, schedules and restores, and pruning from the server.

![The Setup tab with its section list and the overview](screens/resticdrop-setup.jpg)

## Requirements

- **Windows 10 or Windows 11**, 64-bit
- **.NET Framework 4.8** runtime (preinstalled on current Windows)
- **`restic.exe` on your PATH**. ResticDrop runs restic by name and does not bundle it
- **An existing restic repository.** ResticDrop does not create one. The Setup tab walks through creating one
- To build from source: **Visual Studio 2019 or later** with the .NET Framework 4.8 targeting pack
- To build the installer: **[Inno Setup](https://jrsoftware.org/isinfo.php)** 6+

## Installation

### Option A: Run a release build

1. Download the latest `ResticDropSetup.exe` from the Releases page, or build it yourself below
2. Run the installer. It installs per-user to `%LOCALAPPDATA%\ResticDrop` with no administrator rights, adds a Start menu entry and an optional desktop shortcut, then launches the app
3. Open the **Settings** tab, fill in the connection, and press **Save** then **Test connection**

The installer checks for restic on your PATH first and says so if it is missing, since every transfer would otherwise fail the moment it started.

### Option B: Build from source

```bash
git clone https://github.com/lso2/ResticDrop.git
```

**Build the app**

1. Open `ResticDrop.sln` in Visual Studio
2. Select the **Release | x64** configuration (x64 only)
3. Build the solution. The executable is produced at `ResticDrop\bin\x64\Release\ResticDrop.exe`
4. Run `ResticDrop.exe`

**Build the installer (optional)**

1. Build the app first so the executable exists
2. Open `Installer.iss` in Inno Setup and press **Compile**
3. The single-file `ResticDropSetup.exe` is produced in the output folder

> `Installer.iss` takes whichever configuration built. It prefers `Release\x64` and falls back to `Debug\x64`, so a debug build packages without editing the script.

## Usage

### Sending files now

Drop folders or files on the Transfer tab and press **Start**, then keep dropping while it runs. A failed item shows the last line restic printed on stderr in its Detail column, so a wrong password or an unreachable server is visible in the queue itself.

### Reading the connection test

**Test connection** reports the snapshot count and, when a run is under way, the lock count. Zero snapshots with a lock held is a backup that has not finished. restic writes the snapshot object as the last step of a run.

### Restoring

- Open **Browse** and select a snapshot to list its contents
- Select a file or a folder in the tree and press **Restore selection**, or press **Restore whole snapshot**
- Choose the target folder in the picker that follows

### Scheduling

- Open **Schedule** and press **New**, then name it. The name becomes the Windows task name and the snapshot tag
- Add paths and excludes, choose a frequency, then press **Save and register**
- Press **Run now** to fire it immediately, or **Task status** to read what Windows holds

## Settings and data

All data is stored locally under your user profile:

```
%APPDATA%\ResticDrop\
├── settings.json     # Profiles, servers, and DPAPI-encrypted passwords
├── schedules.json    # Recurring backups, mirrored into Task Scheduler
└── history.json      # The last 2000 runs, newest first
```

### Privacy

- **No cloud sync**: everything stays on your computer and your own server
- **No telemetry**: ResticDrop makes no external network requests of its own. The only traffic is restic talking to your repository
- **Encrypted before it leaves**: restic encrypts and deduplicates locally, so the server stores ciphertext and never holds a key

### Passwords at rest

Both passwords are encrypted with Windows DPAPI under the current user before they reach `settings.json`, which makes the file unreadable to any other Windows account and on any other machine. Copying the file to a second machine leaves the password fields blank.

### settings.json format

```json
{
  "ActiveProfile": "Workstation",
  "Profiles": [
    {
      "Name": "Workstation",
      "UseUri": false,
      "RepoUriEnc": "",
      "Server": "100.64.0.1",
      "Port": "8000",
      "HttpUser": "backup",
      "HttpPassEnc": "<DPAPI base64>",
      "RepoPassEnc": "<DPAPI base64>",
      "LimitKiB": 1200,
      "HostTag": "WORKSTATION",
      "Excludes": ["node_modules", "build", "*.tmp"]
    }
  ]
}
```

## Compatibility

| OS | Supported | Notes |
|----|-----------|-------|
| Windows 11 | ✅ | Full support |
| Windows 10 | ✅ | Developed and tested here |
| Windows 8.1 | ⚠️ | Untested; .NET Framework 4.8 is available there |
| macOS / Linux | ❌ | Windows-only (WPF and DPAPI) |

| Repository backend | Supported | Notes |
|----|-----------|-------|
| rest-server over HTTP | ✅ | The separate fields build this URI for you |
| sftp | ✅ | Use Full URI mode |
| S3, B2, Azure, and the rest | ✅ | Use Full URI mode; restic reads its own environment for extra keys |
| Local path or UNC | ✅ | Use Full URI mode |

## Troubleshooting

### Every transfer fails immediately

restic.exe was not found. The failure message names how many locations were searched, because ResticDrop does not rely on the PATH it inherited: it also reads the `HKCU\Environment` and Session Manager copies of PATH that Windows composes an environment from, then `%USERPROFILE%\bin`, `.local\bin`, the scoop shims, `%LOCALAPPDATA%\Programs\restic`, the WinGet links folder, `Program Files\restic`, and the Chocolatey bin.

An app started from Explorer, a terminal, an installer, or Task Scheduler each receives a different environment, which is why a lookup against the inherited PATH alone finds restic one day and reports it missing the next while the file has not moved. **Test connection** prints the resolved path on its second line, so put restic in any of the folders above and check there.

### Test connection reports zero snapshots on a repository that has data

A backup writes its snapshot object last. A first run of several hundred gigabytes uploads for hours with the snapshot count at zero the whole time. The lock count in the same line is the confirmation that a run is under way.

### A scheduled backup never runs

The task is created under your account with no stored password, so it runs while you are logged on. Open `taskschd.msc`, find it under `ResticDrop`, and change the account or the run condition there. **Task status** in the app prints what Windows currently holds.

### Settings came back blank after an upgrade

Version 2 stores a list of profiles where version 1 stored a single repository. The old shape is read on load and carried into a profile named Default, then written back in the new shape. A blank form means the file was neither shape, and the original is still on disk at `%APPDATA%\ResticDrop\settings.json`.

### A restore wrote files into nested folders

restic restores the original absolute paths under the target folder, so `D:\Projects\app` restored into `C:\recovered` lands at `C:\recovered\D\Projects\app`. That is restic's behavior and it keeps two sources with the same folder name apart.

## How it works

ResticDrop is a WPF application that drives the `restic` executable and reads its JSON output. There is no restic library and no reimplementation of the format, so the repository stays a plain restic repository that the command line handles identically.

- **Progress** comes from `restic backup --json`, which emits one object per line. The handful of flat fields used here are read with targeted regular expressions, which keeps a JSON dependency out of the project
- **Counting objects** in `restic snapshots --json` tracks brace depth outside strings. Matching on a field name breaks whenever restic renames one
- **Listing a snapshot** runs `restic ls --json` once and assembles the whole tree from the full path each line carries, so expanding a folder later costs nothing
- **Restoring** passes one `--include` per selected path, which is how restic scopes a partial restore
- **Scheduling** shells out to `schtasks.exe` and stores the same schedule in `schedules.json`. Windows owns the timing, and a background service would need administrator rights to install and would still have to decrypt a password that DPAPI ties to the interactive account
- **Headless runs** come from `--run "name"` on the same executable. Every exit path writes a history entry, so a scheduled run that failed before reaching restic is still visible
- **Passwords** go through `ProtectedData` with `DataProtectionScope.CurrentUser` and a fixed entropy string
- **Settings** serialize with `DataContractJsonSerializer`, with the pre-profile shape read as a fallback and migrated in place

## Project structure

```
app/
├── ResticDrop.sln             # Visual Studio solution
├── Installer.iss              # Inno Setup installer script
├── README.md
├── screens/                   # Screenshots used in this README
└── ResticDrop/
    ├── ResticDrop.csproj      # Project (.NET Framework 4.8, x64, WPF)
    ├── app.manifest           # asInvoker, per-monitor DPI
    ├── App.xaml(.cs)          # Startup, crash reporting, and --run mode
    ├── Models/
    │   ├── Profile.cs         # One repository, the settings file, and the v1 shape
    │   ├── QueueItem.cs       # One dropped path, with change notification
    │   ├── Records.cs         # History entries, schedules, snapshots, file rows
    │   └── SnapshotIndex.cs   # One snapshot's paths, indexed by parent directory
    ├── Services/
    │   ├── AppState.cs        # The one copy of settings every tab reads
    │   ├── SettingsStore.cs   # Load, save, DPAPI, URI assembly, migration
    │   ├── ResticRunner.cs    # The backup process and its JSON progress stream
    │   ├── ResticQuery.cs     # Snapshots, listings, and restores
    │   ├── ResticPath.cs      # Finds restic.exe without trusting the inherited PATH
    │   ├── LsLineParser.cs    # One line of restic ls into one file row
    │   ├── ListingCache.cs    # Compressed listings keyed by snapshot id
    │   ├── DumpJob.cs         # One file out of a snapshot, with progress and cancel
    │   ├── RestorePlan.cs     # Destinations, collisions, and the copy aside
    │   ├── TextDiff.cs        # Line comparison for the compare view
    │   ├── ScheduleStore.cs   # schedules.json and schtasks.exe
    │   ├── HistoryStore.cs    # history.json
    │   └── WebLink.cs         # The published addresses, opened in the default browser
    ├── Themes/
    │   ├── Theme.Dark.xaml    # Palette, text, inputs, buttons, tabs, grids
    │   └── Theme.Controls.xaml # Lists, combos, checkboxes, trees, menus, scrollbars, document type
    └── UI/
        ├── MainWindow.xaml(.cs)  # The shell, the repository line, the profile selector
        ├── TransferTab.xaml(.cs) # Drop zone and queue
        ├── BrowseTab.xaml(.cs)   # Snapshot table, file manager, restore
        ├── ScheduleTab.xaml(.cs) # Schedule list and editor
        ├── HistoryTab.xaml(.cs)  # Run log
        ├── SettingsTab.xaml(.cs) # Profiles and connection
        ├── SetupTab.xaml(.cs)    # The setup document and its section list
        ├── AboutTab.xaml(.cs)    # Version, description, and the PlexPixel links
        ├── SnapshotWindow.xaml(.cs) # One snapshot's details and its paths
        ├── PreviewWindow.xaml(.cs)  # Snapshot copy beside the file on disk
        ├── ProgressWindow.xaml(.cs) # Byte count and Stop for a running dump
        ├── RestoreWindow.xaml(.cs)  # Target, collisions, and the copy aside
        ├── RevealBox.xaml(.cs)   # Password field with an eye toggle
        ├── DonateLink.xaml(.cs)  # The support link, placed three times
        └── PromptWindow.xaml(.cs) # Themed single field prompt
```

## Known limits

One transfer at a time by design. Two concurrent uploads split the same connection and finish no sooner.

Closing the window during a transfer asks first, then cancels it. A cancelled backup leaves the chunks already uploaded in the repository.

There is no right-click **Send to ResticDrop** verb yet. That needs single instance handling so a second launch hands its argument to the running window.

Pruning is deliberately absent from the app. A repository served with `--append-only` refuses deletes from this machine, which is the protection worth having. Pruning runs on the server against the repository path.

## Contributing

Pull requests are welcome. Contributed code becomes part of ResticDrop and belongs to PlexPixel. [CONTRIBUTING.md](.github/CONTRIBUTING.md) has the terms.

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/amazing-feature`)
3. Make your changes (keep to the existing C# 7.3 and .NET Framework 4.8 target)
4. Build and test on Windows 10 or 11 against a real repository
5. Commit your changes (`git commit -m 'Add amazing feature'`)
6. Push to the branch (`git push origin feature/amazing-feature`)
7. Open a Pull Request

## Author

PlexPixel ([plexpixel.com](https://plexpixel.com))

## License

Copyright (C) 2026 PlexPixel

ResticDrop is source-available under the PlexPixel Community License 1.0. The full text is in [LICENSE](LICENSE), and it is the text that applies.

- **Allowed:** using ResticDrop for free at home and at work, reading the code, building it unmodified, changing a copy for your own personal, non-work use as one person, and forking it to send a pull request.
- **Not allowed:** using a changed copy for work, publishing, sharing, renaming or selling a copy or a modified version, publishing patches or prompts that make one, using the code in another product, and using AI to turn the code into another product.

The ResticDrop and PlexPixel names and logos are not licensed.

---

**⭐ If ResticDrop got your files off this machine, please star the repository!**

## ☕ Buy me a coffee

If ResticDrop saves you a terminal window every day, consider supporting its development.

[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://plexpixel.com/donate)

**Why support?**

- ☕ Fuel continued development
- 🚀 New features
- 🐛 Faster fixes and updates
- 📚 Better documentation

---

*Made with ❤️ for people who do not want to wait for a terminal.*

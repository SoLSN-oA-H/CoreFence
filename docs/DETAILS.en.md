# CoreFence: details ([← back](../README.en.md))

[日本語](DETAILS.md) | **English** | [中文（简体）](DETAILS.zh-CN.md) | [한국어](DETAILS.ko.md)

A tray app that keeps other apps off chosen CPU threads only while a game (or any app) is running.

## The window

- **Top right**: support the developer, appearance (match Windows / light / dark), language
- **Left: rule list**: unchecked rules are not used. "Add" / "Delete" to manage them
- **Right: rule settings**
  - **Process name**: the name without `.exe`. Pick a running app with ▼. Case-insensitive
  - **All instances / Instance #n** (next to the name): which copy of the app the rule applies to when several are running, counted oldest first. A numbered rule wins; copies without one get the "All instances" rule. When #1 exits, the rest move up. "Copy" on the left makes a rule for the next number
  - **Run this app on its "run threads"**: when on, sets the app's own thread assignment to its run threads. Choose the method in the box next to it (see "Affinity vs CPU Sets")
  - **The table below sets**: switches the table between "Run threads" and "Reserved threads". The two are saved separately, and each one's current mask is shown next to it
  - **Thread table**: one row per physical core. Left column = thread 1 of each core, right column = thread 2 (one column on CPUs without SMT)
  - **All / None / 1st of each core / 2nd of each core**: quick selections
  - **Mask (hex)**: the selected threads as hex. You can type it (Enter applies). Also usable in a game's launch options
  - **Same as run / reserved threads**: copies the other set into the one being edited
  - **While this app runs, reserve its "reserved threads"**: when on, other apps are moved off the reserved threads while the app runs. If no reserved threads are selected, the status box warns with "！"
  - **Priority**: Don't change / High / Above normal / Normal / Below normal / Low ("Realtime" is not offered because it can stall the OS)
- **Processes never moved by a reservation**: comma-separated. These may use all threads even during a reservation
- **Start at Windows sign-in**: see "Auto-start and updates"
- **Usage per thread**: updated every second. Reserved threads are orange
- **Status box**: whether rule apps are running, reserved threads, how many processes were moved. Lines starting with "！" need attention

Closing the window hides it in the tray. To stop it, right-click the tray icon → "Exit (release reservations)". You can also pause from the tray (pausing releases reservations).

## How reservations work

1. Every 2 seconds, running apps are checked
2. If an app whose rule has "reserve" on is running, that rule's reserved threads are reserved (multiple rules are combined)
3. Every process except rule apps and "processes never moved" gets the reserved threads removed from its affinity
   - The original affinity is remembered and restored when the reservation ends
   - Processes started during a reservation inherit the restriction from their parent, so they get all threads back when it ends
   - If a process sets its affinity back by itself after being moved, it is moved off again at the next check
   - If a "never moved" process starts from a restricted parent, it gets all threads back
   - If a rule's app itself starts from a restricted parent (for example, a second copy started during a reservation), it also gets all threads back. If anti-cheat refuses, the status box warns with "！" (the app has to be restarted)
   - To prevent this, Explorer and Steam, which usually launch games, are in "never moved" from the start. If you launch from another launcher, add it too
4. When all rule apps have exited, moved processes are restored

If the reserved threads would be every thread (leaving nowhere for other apps), other apps are not moved.

## Affinity vs CPU Sets

| | Affinity (strict) | CPU Sets (soft) |
|---|---|---|
| Enforced by Windows | Always | Usually. Under heavy load, Windows may use other threads too |
| Rights needed | Strong (anti-cheat often refuses) | Weak |
| Best for | Apps you want strictly separated | Games that misbehave when their affinity changes |

- If "Affinity" is refused, it switches to CPU Sets automatically and the status box shows "Set with CPU Sets"
- When both exist and conflict, Windows follows the affinity. If a game's launch option fixes its affinity, CPU Sets won't work, and the status box warns with "！"
- When you switch methods, the previous assignment is removed before the new one is applied. Turning off "Run this app on…", or disabling, deleting or renaming the rule, removes it too

## Auto-start and updates

- Turning on "Start at Windows sign-in" copies `CoreFence.exe` and its settings to `C:\Program Files\CoreFence` and registers that copy in Task Scheduler (starts at sign-in, as administrator, without a UAC prompt, in the tray)
- The copy exists so the exe sits where normal users can't modify it. Registering an exe in your user folders would let any unprivileged program swap the exe and run as administrator at the next sign-in
- After copying, CoreFence switches to the Program Files copy
- **Updating**: exit CoreFence from the tray → run the new `CoreFence.exe` → uncheck "Start at Windows sign-in" and check it again (the new exe is copied to Program Files). If CoreFence is still running, launching the new exe only shows the running one's window
- **Stopping**: uncheck it. `C:\Program Files\CoreFence` stays; delete it after exiting CoreFence if you don't need it

## Where things are saved

- Settings: `CoreFence.ini` next to the exe, or `%APPDATA%\CoreFence\CoreFence.ini` if that folder isn't writable
- Reservation record: `CoreFence.ini.reserve` (exists only during a reservation, so a force-killed session can be restored on the next launch)
- Settings are saved automatically when changed (written to a separate file first and then swapped in, so an interruption is unlikely to corrupt them)
- If the settings file can't be read (e.g. another program has it open), CoreFence runs with defaults and never overwrites your settings

## Safety design

- At launch it relaunches itself as administrator through UAC. Only fixed options are passed to the elevated side
- Auto-start is registered directly with Task Scheduler (no temporary file, so nothing can be swapped in between)
- DLLs are loaded only from System32
- "Support the developer" links are opened through Explorer at normal privileges (the browser never runs as administrator), and only fixed sites are opened
- Development options (screenshots, self-test) are refused when running as administrator

## Known limits

- Protected OS processes and driver interrupts can't be moved ("could not move" in the status box)
- A newly started app runs on all threads until the next check (up to 2 seconds)
- On CPUs with more than 64 threads (multiple processor groups), only the first 64 are handled
- A rule's priority is not reverted when you remove the rule (restarting the app reverts it)
- Force-kill recovery gives all threads back to processes whose affinity is exactly "everything except the reserved threads". A process you had set to that exact affinity yourself would be restored too
- Whether CPU Sets work depends on the game and its anti-cheat

## Build

Install the .NET SDK (6 or later) and run `.\build.ps1` to get `dist\CoreFence.exe` (running it needs only .NET Framework 4.8, built into Windows). Regenerate the icon with `tools\make-icons.ps1`.

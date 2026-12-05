<img src="docs/icon.png" width="96" align="right" alt="">

# CoreFence

[日本語](README.md) | **English** | [中文（简体）](README.zh-CN.md) | [한국어](README.ko.md)

A Windows tray app that keeps every other app off the CPU threads you choose — only while your game is running. When the game exits, everything goes back to normal.

> [!IMPORTANT]
> ### ⚠ Read this before you start
> 1. **It runs as administrator.** Press "Yes" on the UAC prompt at launch. Without it, most apps' threads can't be moved
> 2. **Games with anti-cheat may refuse outside affinity changes.** CoreFence then switches to CPU Sets automatically. But if the game's own launch option (such as `--affinity`) fixes its threads, that wins and CPU Sets have no effect
> 3. **It is not a perfect lock.** No tool can move protected OS processes or driver interrupts
> 4. **The exe isn't code-signed.** SmartScreen may warn on first launch (you can build it from source if you prefer)

## Getting started (3 steps)

1. **Make a rule**: run `CoreFence.exe`, press "Add" on the left and enter the process name (without `.exe`; pick a running app with ▼)
2. **Pick threads**: set "The table below sets" to **"Reserved threads"**, check the threads to keep free for the game, and turn on **"While this app runs, reserve its "reserved threads""** (to also choose the threads the game itself runs on, pick them separately under "Run threads")
3. **Keep it running**: turn on **"Start at Windows sign-in"** (from then on it starts in the tray without a UAC prompt)

Then just launch your game as usual. If the status box shows **"Reserved threads"**, it's working.

## Download

Get `CoreFence.exe` from [Releases](https://github.com/SoLSN-oA-H/CoreFence/releases) and run it (no installation, 64-bit Windows 10/11).

## Features

<img src="docs/screenshot.en.png" width="640" alt="Screenshot">

- **Reserves threads only while the game runs**: when a rule's app starts, other apps are moved off its threads, and put back when it exits. Unlike settings that stay on all the time, 7-Zip extraction or Unity builds still get every thread the rest of the time
- **No loopholes**: apps started during a reservation, and apps that set their own affinity back to all threads (like benchmarks), are moved off again within 2 seconds
- **Choose affinity or CPU Sets**: per rule, pick strict affinity (always enforced by Windows) or CPU Sets (soft, gentler on games). If anti-cheat refuses affinity, it switches to CPU Sets automatically
- **Run threads and reserved threads are set separately**: for example, run the game on the second thread of each core (`AAA`) but reserve both threads of those cores (`FFF`), so no other app shares the game's cores
- **See cores and threads**: physical cores and their SMT pairs are read from Windows, so you just tick "core 0, thread 1 / thread 2". You can also type or copy a hex mask
- **Live usage per thread**: grouped by core, with reserved threads in orange — you can see at a glance whether it's working
- **Priority too**: set heavy work like 7-Zip or Unity to "Below normal" and the game gets the CPU first when both run
- **Always puts things back**: on a normal exit, an error, or Windows shutdown it restores immediately. Even after a force-kill, it restores on the next launch
- **Zero notifications, one exe**: no installation; it sits in the tray and never pops anything up
- **Built to be safe**: with auto-start, only a copy in `Program Files` (which normal users can't modify) runs as administrator. If the settings file can't be read, your settings are never overwritten
- **4 languages, dark mode**: 日本語 / 中文 / English / 한국어, following Windows' display language and light/dark mode automatically

## When to use it

| Situation | Example (8-core / 16-thread CPU) |
|---|---|
| Playing while building or uploading in Unity, or encoding video | Game: reserve thread 2 of cores 0–5 (`AAA`). Unity etc.: priority "Below normal" |
| Don't want other apps sharing the game's cores | Reserve `FFF` (both threads of cores 0–5) and push other apps to cores 6–7 |
| Games with anti-cheat | Set the game's threads with its own launch option, and only turn on the reservation in CoreFence |

## Good to know

- Reservations work by changing other apps' thread assignment (affinity). Audio, VR streaming, anti-cheat, critical OS processes, and game launchers (Explorer, Steam) are in "processes never moved" from the start (editable in the app)
- A newly started app runs on all threads until the next check (every 2 seconds)

## More details

[Details](docs/DETAILS.en.md): every item on the screen, how reservations work, affinity vs CPU Sets, auto-start and updates, where things are saved, safety design, known limits, how to build

## Support the developer

- [Ko-fi](https://ko-fi.com/SoL5noAH) (credit card / PayPal)
- [Afdian](https://afdian.com/a/SoL5noAH) (Alipay / WeChat Pay)

## License

Free to use, modify and share for non-commercial purposes. **Commercial use is prohibited. Modified versions must be distributed with their source.** ([LICENSE](LICENSE))

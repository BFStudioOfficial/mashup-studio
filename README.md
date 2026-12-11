# Mashup Studio

Small, free Windows tools for gamers. No installers, no ads, no accounts.

| App | What it does | Size |
|---|---|---|
| **[Novara](Novara)** | Anti-AFK for Roblox: walks, jumps and turns the camera so you don't get kicked for being idle. Smart pause, auto-rejoin, profiles, stats, achievements and themes. | single .exe |
| **[Novara Lite](NovaraLite)** | The same anti-AFK in a tiny version with the essentials. | ~45 KB |
| **[Clickara](Clickara)** | Auto clicker: pick spots on the screen and it moves the mouse and clicks them in order, or clicks where your mouse is. Key presses, repeat, presets and basic anti-AFK. | ~80 KB |
| **[Loopara](Loopara)** | Macro recorder: records your keyboard and mouse and plays it back, as often as you want. Edit the steps, add key presses, clicks and waits, change the speed, save macros, plus basic anti-AFK. | ~110 KB |

## Download

Get the latest signed builds from **[Releases](../../releases)**.

- Novara needs Windows 10/11 (64-bit). The download includes everything it needs.
- Novara Lite, Clickara and Loopara use .NET Framework 4.8, which is already part of Windows 10/11.

Start / stop: **F8** in Novara, **F6** in Clickara (F7 adds a spot at the mouse), and in Loopara **F7** records and **F6** plays.

## How it works

These apps only send ordinary keyboard and mouse input through Windows (`SendInput`), the same as if you pressed the keys yourself.
They do **not** read or change any game files or memory, and they don't inject anything into games.

Some games have rules against AFK tools, auto clickers or macros. Check the rules of the game you play.

## Build it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download) (11 or newer) on Windows.

```powershell
# Novara (self-contained single file)
dotnet publish Novara/Novara.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o out/Novara

# Novara Lite, Clickara and Loopara (.NET Framework 4.8)
dotnet build NovaraLite/NovaraLite.csproj -c Release -o out/NovaraLite
dotnet build Clickara/Clickara.csproj -c Release -o out/Clickara
dotnet build Loopara/Loopara.csproj -c Release -o out/Loopara
```

Official releases are built by [GitHub Actions](.github/workflows/build.yml) straight from this repository.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- **Committers and reviewers:** [Members of the Mashup Studio team](../../graphs/contributors)
- **Approvers:** [Owners of this repository](../../)

Only builds made by the GitHub Actions workflow in this repository, from the source code in this repository, are signed.
Every release is approved by hand before it is signed.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- **Novara:** only if you paste your own Discord webhook link in the settings, Novara sends short status messages (for example "Roblox closed") to that webhook. Nothing else is sent anywhere.
- **Novara Lite**, **Clickara** and **Loopara** never use the network. Loopara only keeps what it records on your own PC.
- **Auto-rejoin** (Novara and Novara Lite) asks the Roblox app on your PC to open the game you were in, using a `roblox://` link. Roblox handles the connection itself.

Settings and macros are stored locally in `%AppData%\Novara`, `%AppData%\Clickara` and `%AppData%\Loopara`.

## License

The source code is licensed under [MIT](LICENSE) © Mashup Studio.

The names "Mashup Studio", "Novara", "Novara Lite", "Clickara" and "Loopara" and their logos and icons are not covered by the MIT license. Don't use them for your own versions or other projects without permission. If you publish a modified version, give it a different name and icon.

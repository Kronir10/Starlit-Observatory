# Starlit Observatory

Shows what your Windows PC is doing, and which apps are writing to your drives.

It started with a driver bug that quietly wrote hundreds of gigabytes to an SSD. Windows doesn't make that easy to see. This app does.

![Write Trails in the Nebula theme: a bar chart of the past two months, with the days when an app wrote far more than usual in pink and marked with a star, above a table of apps](images/write-trails-nebula.png)

## What it does

- **Overview:** processor, memory, graphics load, graphics memory, drives and network, with a graph of the last hour. With an Nvidia card it also shows the card's temperature.
- **Write Trails:** which apps write to each drive, how much of it really reaches the drive, and which files. It also reads the daily history Windows already keeps, about two months of it, so there is something to see right away. Days when an app wrote far more than usual are highlighted, and you can get a message when it happens. Click a column to sort by it, type to find an app or file, or export everything for a spreadsheet.
- **VRAM:** what each app really keeps on the graphics card, now and over time, with a message when an app in the background keeps taking more.
- **Drives:** wear, total written, temperature and hours, from the drive's own health record.
- **Unidentified Objects:** which running programs, services, drivers and scheduled tasks carry a valid signature and whose, and which don't. Files that changed after they were signed come first.
- **Stargazer:** a desktop widget with any of the above, plus a clock, the weather and your own servers. Choose and order its sections, click a heading to fold one down to a single line, set its opacity, and drag it to an edge of the screen to snap it there. Double-click a section to open its page in the app, or right-click for everything else.
- **Backup:** save your settings to a file, and restore them on this PC or another.
- Themes: System, Light, Dark, Nebula, Glass (your wallpaper, blurred) and Void (black and gray, for OLED screens).

It only looks. It never closes, blocks, cleans or changes anything, and the only programs it starts are the ones you put on a Stargazer button.

## Screenshots

### Write Trails

When an app writes far more than usual, the page says so at the top. Here it was one big file copy:

![Write Trails in the Glass theme: a warning that explorer.exe wrote 44.8 GB on December 27 against a usual day of 199 MB, above the chart of past days](images/write-trails-alert-glass.png)

Pick a day to see its apps, or an app to see its days. Here are one app's days, and what reached the drives today, app by app:

![Write Trails in the Nebula theme: steam.exe day by day, above a table of apps with the drive, how much reached it, and how much the app asked for](images/write-trails-apps-nebula.png)

### VRAM

A game starting up:

![The VRAM page in the Nebula theme: 15.4 GB in use, a graph that climbs as a game starts, and a table of apps](images/vram-nebula.png)

### Drives

![The Drives page in the Nebula theme: four SSDs with wear, total written, days switched on and temperature](images/drives-nebula.png)

### Unidentified Objects

What is unsigned, with one row open:

![The Unidentified Objects page in the Nebula theme: no broken signatures, 1 unsigned, 1 new and 728 signed by 38 companies, above an unsigned scheduled task with its command, when it runs and what its file says it is](images/unidentified-objects-nebula.png)

### Stargazer

With everything open, with every section folded, and with its right-click menu:

<p>
  <img src="images/stargazer-nebula.png" width="30%" align="top" alt="Stargazer in the Nebula theme, showing the clock, weather, system, network, drives with their names, top processes, Write Trails and two servers with their buttons">
  <img src="images/stargazer-folded-nebula.png" width="30%" align="top" alt="Stargazer in the Nebula theme with every section folded down to one line">
  <img src="images/stargazer-menu-nebula.png" width="35%" align="top" alt="Stargazer's right-click menu, with theme, opacity, text size, Keep on top and Hide for an hour">
</p>

### Themes

| Light | Dark |
|---|---|
| ![The Overview page in the Light theme](images/overview-light.png) | ![The Overview page in the Dark theme](images/overview-dark.png) |

| Nebula | Glass |
|---|---|
| ![The Overview page in the Nebula theme](images/overview-nebula.png) | ![The Overview page in the Glass theme](images/overview-glass.png) |

| Void |
|---|
| <img src="images/overview-void.png" width="50%" alt="The Overview page in the Void theme"> |

## Requirements

- Windows 11 or 10, 64-bit. So far it has been run on Windows 11 only; reports from Windows 10 are welcome.
- Nothing to install. It uses the .NET Framework 4, which is part of Windows.
- Write Trails, and the health records of SATA drives, need an administrator account, because Windows only shares that information with administrators. Everything else works without.

## Install and start

1. Download the zip from the [Releases page](https://github.com/Kronir10/Starlit-Observatory/releases).
2. Right-click the zip, choose **Properties**, tick **Unblock** if the box is there, and click OK.
3. Extract the folder anywhere you can write to, such as Documents.
4. Double-click **Starlit Observatory.exe**.

The program is not code-signed, so Windows may show a "Windows protected your PC" box the first time. Choose **More info**, then **Run anyway**. If you'd rather not run a downloaded program, build it yourself (below).

Closing the window keeps the app in the tray, beside the clock. Right-click its icon to show Stargazer, start or stop tracking, start it with Windows, or exit.

## Tracking

**Start tracking** asks for permission each time and runs until you stop it or exit the app.

**Count in the background** asks once. It puts a small tracker in `C:\Program Files\Starlit Observatory` and adds a Windows task that starts it when you sign in. The tracker counts, saves a small file every three minutes, and lets the app read its totals. It accepts no commands. **Turn off background** removes the tracker and the task, and keeps your counts.

### About the numbers

- "Reached drive" is what Windows really sent to the drive. "App asked for" is what the app wrote. They differ: Windows holds writes back for a while, and a file that is deleted quickly may never reach the drive.
- The file list shows only the busiest files, about 60 to 80 across all apps, so it adds up to less than an app's total. The total also counts every small file, such as a browser's cache. It covers today, while the file list starts over whenever tracking restarts. A file that several apps write to is listed under the one that wrote the most.
- Past days come from Windows' own records, which count what apps asked for. Windows sometimes credits part of a big copy to whatever else was running. When several apps jump on the same day, none of them is blamed.
- On a very busy PC Windows can drop some of its events. The app then says how many it missed.

## Stargazer

Right-click Stargazer for its menu, or open the Stargazer page in the app for all of its settings.

- **Text size:** five sizes, from Small to Largest. All of Stargazer grows with the text, and it keeps its size when the resolution changes.
- **Keep it on top of other windows:** off at first, so Stargazer stays on the desktop, behind your windows. With it on, you can also let clicks pass through to whatever is underneath. To turn that off again, use the Stargazer page or the tray icon.
- **Hide Stargazer while these are running:** choose all full-screen apps, or only the programs you pick. It looks at the names of programs and the size of windows, and never touches a game.
- **Hide it until the mouse is over its place**, or hide it for an hour from the menu.
- When other windows cover it completely, Stargazer stops drawing until some of it can be seen again. Tracking, warnings and server messages carry on.

## Servers

Stargazer can show whether your servers are up: a game server, Plex, a NAS, anything that answers on a TCP port. On the Stargazer page, tick **Servers**, then choose **Add a server**.

- **Address and ports:** a name or a number, and one or more ports; the server's own settings or manual say which. For a server on the same PC, use `127.0.0.1`. Put a name before each port and Stargazer says which one is down. You can also paste the address of a web page, and the port is taken from it. Stargazer never shows addresses or port numbers, so pictures of it are safe to share.
- **Messages:** if you want, you get one when a server stops answering and when it is back. The app asks every 30 seconds, also while it only sits beside the clock, and only calls a server down after two misses in a row.
- **Buttons:** each server can have its own, and each opens a program or a web page. A program can have launch options, so one game can have a button for each account.
- **Passwords:** write `{password}` in the launch options and type the password in the box below them. It is kept encrypted in the app's settings, for your Windows account on this PC only. When you press the button, the program gets it as part of its command line, and other programs running on your PC can read that. So use this only for passwords where that is all right.

- **History:** the Stargazer page shows how much of the past week each server was up, and when it last went down. Time when your PC was off, asleep or without a network isn't counted. The figure appears once a server has been watched for about an hour.
- **Check now** asks all your servers straight away.

"Up" means that something answered on the port. It doesn't prove that the server behind it is working well.

## Drive health

NVMe drives report wear and totals in a standard way. SATA drives don't, and makers number their figures differently, so the app only shows those it knows (Samsung, Crucial, Micron, Intel, Kingston, WD and SanDisk). Totals are in decimal TB (1,000 GB), as drive makers rate them; tools that count 1,024 GB show about 9% less. USB drives, and drives behind some RAID drivers, don't pass their record on. The app asks questions only: it runs no tests and never writes to a drive.

"Reserve left" (called "Spare space left" in version 1.0) is not free space. NVMe drives keep some memory in reserve, out of sight of Windows, to replace parts that wear out. 100% means all of that reserve is still there.

The health record is a hint, not a guarantee. Drives can fail without a warning, so keep backups.

## Unidentified Objects

Most companies sign their programs, so Windows can tell who made a file and whether it has been changed since. This page asks Windows about everything that is running, and about every scheduled task that is switched on.

- **Broken signature:** the file was changed after its maker signed it, or Windows no longer trusts who signed it. Look at these first. A damaged update can cause it too.
- **Unsigned:** nobody vouches for who made it. Many small tools, mods and home-made scripts are like this, and so is this app. For PowerShell and other programs that run scripts, the script counts, not the program that runs it.
- **New:** unsigned, and first seen by the app in the past day. What was there the first time you opened the page doesn't count as new.
- **Signed:** by company. Microsoft also signs many drivers that others made, after testing them. Apps from the Microsoft Store count as signed, because Windows checks their packages itself.
- **I know this one** moves something to a list of its own, until its file changes.
- **Messages:** if you want, you get one when something new and unsigned is running. The app then looks every five minutes, but not during full-screen games.

Unsigned doesn't mean harmful, and signed doesn't mean safe. The page only looks: it doesn't stop, remove or judge anything, and it doesn't replace your antivirus. It doesn't look inside programs, at browser extensions, or at the libraries a program loads.

## Back up your settings

On the About page, **Back up** saves your settings to a file and **Restore** reads them back. The app restarts after restoring.

Saved passwords are left out, because Windows encrypts them for your account on one PC. On another PC you type them again. The file does hold your servers' addresses and your weather place, so keep it to yourself. Counts and history aren't in it.

## What it uses itself

The app draws itself with the processor, so it needs next to no graphics memory of its own. If you want slightly smoother scrolling, the VRAM page has an option to use the graphics card. The Glass theme always uses it. The bottom of the window shows what the app is using.

## Privacy

Everything the app counts stays on your PC. It goes online for four things:

- **The update check:** once a day it asks GitHub for the newest version number. You can switch this off on the About page. Nothing is downloaded or installed by itself.
- **Certificates:** to check a signature, Windows itself may fetch the certificate of the company that signed it.
- **The weather,** only if you switch it on in Stargazer: the place you chose is sent to [Open-Meteo](https://open-meteo.com/), whose free service is for non-commercial use.
- **Your servers,** only if you add some: it connects to each address and port you entered to see if it answers, and sends nothing. The list stays on your PC.

As with any website, each of them can see your IP address. **Search the web** on the Unidentified Objects page opens your browser with a search for the name of the file, and nothing else.

## Remove it

1. If background counting is on, turn it off on the Write Trails page.
2. If the app starts with Windows, untick that on the Overview page.
3. Exit the app from its tray icon and delete its folder.
4. Settings, counts and the log are in `%LOCALAPPDATA%\StarlitObservatory`. Delete that folder too if you want nothing left behind.

## Troubleshooting

- **Tracking won't start:** the page says why. "Too many tracing tools are running at once" means Windows' limit is reached; close other monitoring tools and try again.
- **No history:** Windows sometimes has its history file locked. The app tries three ways to read it, and again after ten minutes, then after half an hour, and then every hour.
- **Reporting a problem:** on the About page, **Show the log file** opens the folder with `log.txt`. It holds times and error messages. A message can include a folder path with your Windows user name in it, so have a look before you share it. If you use background counting, there may be another in `C:\Program Files\Starlit Observatory`.

## Build it yourself

Double-click **Build and start.cmd**. It uses the C# compiler that is part of Windows, downloads nothing, and puts `Starlit Observatory.exe` next to itself.

| File in `source` | Purpose |
|---|---|
| `App.cs` | The window, the Overview, Write Trails and VRAM pages, settings of Stargazer |
| `Alerts.cs`, `Drives.cs`, `About.cs`, `Tables.cs` | Warnings and messages; the Drives page; About, updates and export; sorting and finding |
| `Servers.cs`, `Uptime.cs` | Your servers: asking whether they answer, their buttons and saved passwords; how long each was up |
| `Stargazer.cs`, `Spot.cs`, `Wallpaper.cs` | The widget, where it belongs on the screen, and the wallpaper behind it |
| `Quiet.cs` | When Stargazer hides or pauses |
| `Trace.cs`, `Tally.cs` | Listening to Windows' file and disk events, and turning them into totals |
| `History.cs`, `Reach.cs` | Reading Windows' own usage history |
| `Helper.cs`, `Background.cs` | The parts that run with admin rights |
| `Health.cs` | Reading the drives' health records |
| `Signed.cs`, `Objects.cs`, `ObjectsPage.cs` | Whose signature a file carries, what is running, and the Unidentified Objects page |
| `Meters.cs`, `Busy.cs`, `Card.cs`, `Heat.cs` | Live readings, top processes, graphics memory over time, the graphics card's temperature |
| `Store.cs`, `Settings.cs`, `Backup.cs` | Daily totals, unusual days, the app's settings, and backing them up |
| `Tray.cs`, `Charts.cs`, `Themes.cs`, `Starlight.cs`, `Weather.cs`, `Window.xaml` | The tray icon, charts, colors, the night sky look of Nebula, Glass and Void, weather and layout |

The code keeps to C# 5, because that is what the compiler included with Windows accepts.

## Links and credits

- Made by [Kronir](https://github.com/Kronir10).
- Thanks to [RankFTW](https://github.com/RankFTW), [sammilucia](https://github.com/sammilucia) and [GS-ZeroHook](https://github.com/GS-ZeroHook) for their contributions.
- Homepage: [The Ultra+ Wiki](https://theultraplace.com/)
- Discord: [The Ultra Place](https://discord.gg/UltraPlace)
- Donations, if you'd like to support the app: [Ko-fi](https://ko-fi.com/kronir)
- Weather data by [Open-Meteo.com](https://open-meteo.com/).
- Nebula, Glass and Void use the Lato font if it is installed.

## License

MIT. See `LICENSE.txt`.

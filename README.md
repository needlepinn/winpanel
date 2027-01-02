# WinPanel

A GNOME-inspired panel for the top of the Windows 11 desktop. The Windows taskbar stays where it is, unless you turn on the dock or choose to hide it.

It is made for Windows 11. You can [install it](#install) or [build it yourself](#build-and-run). The [change log](CHANGELOG.md)
lists what is new in each version.

![The panel at the top of the screen, with quick settings open](docs/screenshots/panel.jpg)

## What is on the bar

- **Logo button:** opens a menu with About This PC, Task Manager, settings, lock, sleep, restart and shut down. Choose your own
  logo in Panel Settings.
- **Virtual desktops:** one dot per desktop, with the current one wider. Click a dot, scroll over them, or
  press Win + the number of a desktop to switch.
- **Clock:** opens a calendar, with a gear that opens Windows' date and time settings.
- **Media:** the title of what is playing, with a popup to pause, skip and move through it. It controls the same player as the
  media keys on your keyboard.
- **Tray icons:** the arrow opens the icons that apps keep next to the taskbar clock. Click, double-click or right-click them as
  usual. The speaker and battery icons are left out, because the bar has its own.
- **Notifications:** the bell lists what is in the Windows notification center, with a blue dot for new ones. Click one to open
  its app, dismiss it, or clear them all.
- **System status:** network, volume and battery. The battery shows its charge inside: red at 20% or less, green when plugged in.
- **Extensions (experimental):** small programs that add their own button and popup. They are off until you turn them on.

Click a button again to close its popup. Right-click the bar for Task Manager, Panel Settings and Quit.

| Notifications | Calendar |
| --- | --- |
| ![The list of notifications](docs/screenshots/notifications.png) | ![The calendar under the clock](docs/screenshots/calendar.png) |

| Media | Logo menu |
| --- | --- |
| ![The media popup with a song](docs/screenshots/media.png) | ![The menu under the logo button](docs/screenshots/logo-menu.png) |

## Search

Press **Win + Space** in any app, or click the search icon on the bar, to find things from one field in the middle of the screen.

![Search with an app, a setting, files and a web search](docs/screenshots/search.png)

- **Finds:** apps, open windows, files and folders by name, Windows settings, and actions such as Lock Screen or Restart.
- **Answers:** type `15% of 80` or `10 km to miles`, and press Enter to copy the result.
- **Web:** opens a website or a web search in your browser. Nothing is sent while you type.
- **Keys:** the arrow keys choose, Enter opens, and Ctrl + Enter shows a file in its folder. Ctrl + 1, 2 and 3
  show only apps, only files, or only settings and actions. Esc clears the field, then closes search.

What you open most comes first. For that, search counts the apps, settings and actions you open on this PC. It never keeps what
you type.

## App switcher

Hold **Alt** and press **Tab** to see your open apps as a row of large icons, inspired by the one in macOS. It takes the place of
Windows' own Alt + Tab, which you can get back in Panel Settings.

- **Order:** the app you used last comes first, so a quick Alt + Tab goes back and forth between two apps. Minimized apps come last.
- **Keys:** Tab or the right arrow goes on, Shift + Tab or the left arrow goes back. Let go of Alt to switch, or press Esc to stay.
  You can also click an app, or point at it and let go of Alt.
- **Previews:** stay on an app for a moment, with the pointer or the keys, to see live previews of its windows. Click one to switch to it,
  or press the down arrow and then the left and right ones to choose.
- **Badges:** a red number shows how many new notifications an app has.
- **Windows:** it shows one icon per app and opens the window you used last. Panel Settings can give every window its own icon.

Only windows on the current desktop count.

## The dock

A dock at the bottom of the screen, inspired by the one in macOS. It takes the place of the Windows taskbar, which stays
hidden on every display while the dock is on. Turn the dock on in Panel Settings.

![The dock, with an icon that grows under the pointer](docs/screenshots/dock.png)

- **Apps:** the ones you keep, then the other open ones. A dot marks an open app and a wider one the app you are using.
- **Click** to open an app or bring it to the front. Click the active app to minimize it, or to choose between its windows.
  Middle-click for a new window. Only windows on the current desktop count.
- **Right-click** an app to choose a window, open a new instance, keep it in the dock, close it, or end it if it no longer responds. Right-click between the icons for the dock's own menu.
- **Minimize** a window and it flows into its icon, like the genie effect in macOS. Open it from the dock, the app switcher or search and it flows back out.
- **Drag** an icon to move it, or up and off the dock to remove it.
- **Recycle Bin and Start** have their place too. Both can be turned off.

## Quick settings

The status icons open GNOME-inspired quick settings:

- **Wi-Fi and Bluetooth:** turn them on or off. The arrows open lists to join networks and pair devices.
- **Airplane Mode:** turns every radio off.
- **Hotspot:** shares your internet connection.
- **Night Light:** warms the colors for the evening.
- **Display:** opens the same choices as Windows + P for a second screen.
- Brightness and volume sliders, dark mode, your account and Windows settings.

![Quick settings with switches and sliders](docs/screenshots/quick-settings.png)

## Panel Settings

- **General:** slide between desktops, start with Windows, use every display or only the main one, hide the Windows taskbar, and choose what the bar
  shows, such as the date, seconds, notifications, tray icons, media and battery percentage.
- **Bar:** logo, bar height, sizes and spacing.
- **Dock:** show it, hide it automatically, use every display, choose what it shows, turn the genie effect on or off and set its speed, and set the icon size, magnification,
  margins, padding and corners.
- **Search:** turn it on or off, show or hide its icon on the bar, choose the shortcut and the search engine, choose what it finds, and clear what it counted.
- **App Switcher:** replace Alt + Tab or give it back to Windows, show one icon for each app or each window, show or hide window previews and badges, and set the icon size.
- **Keymaps:** every shortcut in one list, the ones WinPanel takes over from Windows and what they normally do, a switch for Win + number, and one that stops the Windows key from opening Start.
- **Text:** font and text size.
- **Popups:** size, rounded corners, and icons in the menus.
- **Style:** opaque, acrylic, mica or liquid glass, for the bar and its popups. Themes are dark, light, Nord, Catppuccin Mocha,
  Solarized Light, or matching Windows, with a choice of accent colors.
- **Extensions (experimental):** turn extensions on or off.
- **About:** the version, author and license, the logs, and whether WinPanel asks to report crashes.

![The Style page of Panel Settings](docs/screenshots/panel-settings.png)

Settings are stored in `%APPDATA%\WinPanel\settings.json`.

## Install

Download `WinPanel-<version>-setup.exe` from [Releases](https://github.com/needlepinn/winpanel/releases) and run it. It needs
Windows 11 on a 64-bit PC, installs for your account only, and has .NET inside, so there is nothing else to install.

- The installer isn't signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.
- To update, quit WinPanel and run the new installer. It finds the version you have, and its button says **Update**, or **Reinstall**
  if you have the same one.
- To remove it, quit WinPanel and uninstall it from Windows settings. Your settings stay in `%APPDATA%\WinPanel`.

## Build and run

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The first build also downloads
Microsoft's `Microsoft.Windows.SDK.NET.Ref` package. Quit WinPanel before you build again, because Windows locks the running exe.

```powershell
dotnet build src\WinPanel -c Release
```

```powershell
.\src\WinPanel\bin\Release\net10.0-windows\WinPanel.exe
```

To build the installer, also install [Inno Setup 6](https://jrsoftware.org/isdl.php). The result is in the `artifacts` folder.

```powershell
.\tools\Build-Installer.ps1
```

## Your own themes

Put a JSON file in `%APPDATA%\WinPanel\Themes` (Panel Settings, Style, Open Folder) and reopen Panel Settings:

```json
{
  "name": "Ocean",
  "background": "#0B1D2A",
  "card": "#12293A",
  "text": "#EAF4FA",
  "accent": "#2FA8CC"
}
```

The bar uses `background`, popups use `card`, and `accent` marks what is on. The panel works out the other colors, and corrects
text that would be too hard to read (below 4.5:1).

## Your own extensions

An extension is a folder in `%APPDATA%\WinPanel\Extensions` with an `extension.json`. Panel Settings, Extensions, Open Folder
opens it, and puts the Disk Space example from [extensions/disk-space](extensions/disk-space) there when it is empty.

```json
{
  "name": "Disk Space",
  "description": "Free space on your drives.",
  "command": "powershell.exe",
  "arguments": ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "disk-space.ps1"],
  "interval": 300
}
```

The panel runs the command in that folder every `interval` seconds (at least 5), and reads UTF-8 JSON from its output:

```json
{
  "text": "147 GB",
  "icon": "\uEDA2",
  "tooltip": "Free space on C:",
  "items": [
    { "text": "C: 147 GB free of 276 GB", "icon": "\uEDA2", "open": "C:\\" },
    { "text": "Storage Settings", "icon": "\uE713", "run": ["settings"] }
  ]
}
```

- Everything is optional. Without `text` and `icon`, the button hides.
- Icons are characters from the Segoe Fluent Icons font.
- `open` takes a web address or a folder. `run` runs the command again with those arguments added. Rows with neither are plain text.
- A run may take 30 seconds. Errors show as a warning on the bar, with the error output in the popup. Batch files aren't supported.
- Turn an extension off and on again after changing its `extension.json`.
- **Extensions are not sandboxed.** They run as you and can read and change your files, so only turn on ones you trust.

## Good to know

- The panel uses the Windows AppBar API, so maximized windows stay below it. It drops behind
  fullscreen apps, and right below the Snipping Tool, so you can capture the panel and an open popup.
- It shows a bar on every display, each with its own popups. A switch in Panel Settings keeps it on the main one.
- Acrylic, mica and liquid glass need Windows' transparency effects. When those are off, or a contrast theme is on, every style looks opaque.
- Windows has no liquid glass, and its mica only shows the wallpaper. So the panel draws its own: it reads the screen behind it, then blurs
  that. This stays in memory. It only draws again when something behind it changes.
- To read the screen without itself, the panel uses Windows' magnifier in `Appearance/ScreenReader.cs`. That way it stays visible in
  screenshots, recordings and screen sharing. If you turn off **Real-time blur** on the Style page, liquid glass uses still pictures,
  and mica in the bar and popups is the one from Windows.
- Panel Settings has sliders for liquid glass: bar blur, popup blur, edges, color and tint. Windows fixes the blur of acrylic and mica,
  so only their tint can change. Every style has a slider for the shadow below the bar.
- After changing `Appearance/LiquidGlass.hlsl` or `Appearance/Genie.hlsl`, run `tools\Compile-Shader.ps1` to rebuild the shaders.
- Airplane Mode turns every radio off through the public radio API. Windows has no public API for its own airplane mode,
  so the taskbar's airplane icon does not follow it.
- The Wi-Fi list needs Windows' location permission for desktop apps. Hidden and work or school networks need Windows settings.
- Windows can only connect and disconnect paired Bluetooth devices that play sound. Others connect by themselves.
- Windows only tells packaged apps about new notifications, so the panel looks every 5 seconds. It can read and dismiss them, but
  not press their buttons or open the exact message. Dismissing one also removes it from the Windows notification center.
- Windows has no public API for night light. The panel edits the registry value where Windows keeps the state, and leaves it alone
  when it looks unfamiliar. A Windows update can break this. That part is isolated in `Services/NightLightService.cs`.
- The dock starts with the apps pinned to the taskbar, except Store apps, because Windows doesn't tell which of those are pinned.
  It shows windows of the current desktop only. It has no window previews yet, and you can't drop files on its icons.
  Clicking Task Manager in the dock doesn't open or minimize its window yet.
- Windows can't bend windows, so the genie effect moves a picture of them, which stays in memory only. Windows still plays its own
  animation when you minimize a window, and asks where the window goes. The panel answers with a spot behind that picture. Only the panel
  can restore a window with the effect: with Windows' own Alt + Tab, you see Windows' own animation, out of the icon. That part is in `AppDock/Genie.cs`.
- Windows has no official way to hide its taskbar. The panel turns on "Automatically hide the taskbar" and hides the taskbar's
  windows, so a Windows update could break it. A second, windowless WinPanel process brings the taskbar back if the panel
  crashes or is ended.
- Windows has no API for the tray icons of other apps. Like other replacement bars, the panel puts an invisible window with the
  taskbar's class name in front of the real one, reads what apps say about their icons, and passes every message on. At the start it
  asks running apps to add their icons again. Apps that run as administrator don't hear that, so their icons appear after they
  restart. Turning tray icons off in Panel Settings removes the window. That part is in the `Tray` folder.
- If WinPanel closed unexpectedly, it asks at the next start whether you want to report it. GitHub then opens in your browser with a
  report that you can read and change, and nothing is sent until you submit it. File paths, your user name and the PC's name are left
  out. The log is in `%APPDATA%\WinPanel\Logs` and stays on your PC. This also happens after you end WinPanel in Task Manager.
- Brightness works on built-in displays. The slider is hidden when no display supports it.
- Win + number normally opens apps from the Windows taskbar, Win + Space switches the keyboard language, and Alt + Tab opens Windows' own
  switcher. To take them over, `Services/WindowsKeys.cs` filters the keyboard. It only looks for the number keys, Space, Tab, and the Windows and Alt
  keys, and whether another key was pressed with the Windows key. While the app switcher is open, it also keeps other keys away from the app in
  front. It stores nothing. Windows doesn't show it keys that go to an app running as administrator, so there they still do what Windows made them for.
- Programs that move windows with Alt and the mouse, such as AltDrag, keep clicks with Alt for themselves. While the app switcher is open,
  `Switcher/SwitcherClicks.cs` catches clicks on it before they do. Clicks beside it go through.
- Windows has no public API for switching virtual desktops. The panel reads the list from the registry, and activates an
  invisible window on the other desktop so that Windows goes straight there. If that fails, it sends Ctrl+Win+Arrow, which
  passes the desktops in between. That part is isolated in `Services/VirtualDesktopService.cs`.
- Windows only slides to the desktop beside the current one. For the others, `Appearance/DesktopSlide.cs` covers the screen with
  live previews of the windows on both desktops, like the ones in Alt+Tab, and moves those while Windows switches behind them.
  The wallpaper under them is prepared in advance by `Appearance/Wallpapers.cs` and stays in memory only.

## License

[MIT](LICENSE), copyright 2026 Edi Ruhiat.

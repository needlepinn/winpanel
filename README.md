# WinPanel

A GNOME-like panel for the top of the Windows 11 desktop. The Windows taskbar stays where it is.

- **Logo button:** opens a menu with Task Manager, settings, lock, sleep, restart and shut down. Choose your own logo in Panel Settings.
- **Overview:** live pictures of your open windows, all your apps, and your desktops. Start typing to search. It opens from the
  button next to the logo, or with Windows + Alt + O.
- **Virtual desktops:** one dot per desktop, with the current one wider. Click a dot or scroll over them to switch.
- **Clock:** opens a calendar.
- **Notifications:** the bell lists what is in the Windows notification center, with a blue dot for new ones. Click one to open
  its app, dismiss it, or clear them all. You can hide the bell in Panel Settings.
- **Tray icons:** the arrow opens the icons that apps keep next to the taskbar clock. Click, double-click or right-click them as usual.
- **Media:** the title of what is playing, with a popup to pause, skip and move through it. It controls the same player as the
  media keys on your keyboard.
- **System status:** network, volume and battery. It opens GNOME-style quick settings: Wi-Fi, Bluetooth and Airplane Mode switches,
  brightness and volume sliders, dark mode, your account and Windows settings. The arrows open lists to join Wi-Fi
  networks and pair Bluetooth devices.
  The hotspot switch shares your internet connection.
  Night light warms the colors for the evening.
  Display opens the same choices as Windows + P for a second screen.
- **Themes:** dark, light, Nord, Catppuccin Mocha, Solarized Light, or matching Windows, with a choice of accent colors.
- **Style:** opaque, acrylic, mica or liquid glass, for the bar and its popups. Choose it in Panel Settings.
- **Extensions:** small programs that add their own button and popup to the bar. They are off until you turn them on.
- **Panel Settings:** logo, sizes, spacing, font, rounded corners, clock and battery options, themes, the style and extensions.
- Right-click the panel for Task Manager, settings and quit.

## Build and run

Needs the .NET 10 SDK. The first build also downloads Microsoft's `Microsoft.Windows.SDK.NET.Ref` package.

```powershell
dotnet build src\WinPanel -c Release
```

```powershell
.\src\WinPanel\bin\Release\net10.0-windows\WinPanel.exe
```

Settings are stored in `%APPDATA%\WinPanel\settings.json`.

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

- The panel uses the Windows AppBar API, so maximized windows stay below it. It drops behind fullscreen apps.
- It shows a bar on every display, each with its own popups. A switch in Panel Settings keeps it on the main one.
- Acrylic, mica and liquid glass need Windows' transparency effects. When those are off, or a contrast theme is on, every style looks opaque.
- Windows has no liquid glass, so the panel draws its own: it takes a picture of the screen behind, then blurs and bends that.
  Pictures stay in memory and don't follow changes behind them. Popups take one as they open. The bar takes one at the start,
  when the wallpaper, desktop or screen changes, and when you click it.
- Panel Settings has sliders for liquid glass: bar blur, popup blur, edges, color and tint. Windows fixes the blur of acrylic and mica,
  so only their tint can change.
- After changing `Appearance/LiquidGlass.hlsl`, run `tools\Compile-Shader.ps1` to rebuild the shader.
- Airplane Mode turns every radio off through the public radio API. Windows has no public API for its own airplane mode,
  so the taskbar's airplane icon does not follow it.
- The Wi-Fi list needs Windows' location permission for desktop apps. Hidden and work or school networks need Windows settings.
- Windows can only connect and disconnect paired Bluetooth devices that play sound. Others connect by themselves.
- Windows only tells packaged apps about new notifications, so the panel looks every 5 seconds. It can read and dismiss them, but
  not press their buttons or open the exact message. Dismissing one also removes it from the Windows notification center.
- Windows has no public API for night light. The panel edits the registry value where Windows keeps the state, and leaves it alone
  when it looks unfamiliar. A Windows update can break this. That part is isolated in `Services/NightLightService.cs`.
- The overview shows the windows of the current desktop. Minimized windows show their icon, because Windows has no live picture of them.
- Windows has no API for the tray icons of other apps. Like other replacement bars, the panel puts an invisible window with the
  taskbar's class name in front of the real one, reads what apps say about their icons, and passes every message on. At the start it
  asks running apps to add their icons again. Apps that run as administrator don't hear that, so their icons appear after they
  restart. Turning tray icons off in Panel Settings removes the window. That part is in the `Tray` folder.
- Brightness works on built-in displays. The slider is hidden when no display supports it.
- Windows has no public API for switching virtual desktops. The panel reads the list from the registry and sends
  Ctrl+Win+Arrow. That part is isolated in `Services/VirtualDesktopService.cs`.

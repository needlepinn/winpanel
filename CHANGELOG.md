# Change log

What changed in each version of WinPanel, newest first. Downloads are on the
[Releases](https://github.com/needlepinn/winpanel/releases) page.

## Unreleased

### New features

- **Search:** press Alt + Space, or click the search icon on the bar, to find apps, open windows, files, Windows settings and
  actions from one field. It also calculates, converts units and starts a web search.
- **Search page in Panel Settings:** show or hide the search icon on the bar, choose the shortcut, what search finds and the search engine.
- **Win + number:** press Win + 1 to 9 to go to that virtual desktop, and Win + 0 for the tenth.
- **Slide between desktops:** Win + number and the desktop dots slide straight to the desktop you choose. Turn it off on the
  General page in Panel Settings.
- **Keymaps page in Panel Settings:** lists every shortcut.
- **Windows key:** a switch on the Keymaps page stops it from opening Start. Shortcuts such as Win + E keep working.
- **Open New Instance:** in the right-click menu of every app in the dock.

### Bug fixes

- Clicking the dot of a desktop goes straight there, instead of passing the desktops in between.
- Clicking an app in the dock opens a new window when the app has none on the current desktop, instead of going to the desktop
  where it has one.

### Known limits

- Alt + Space no longer opens the menu of a window while search uses it. Choose another shortcut to get that back.
- Win + number no longer opens apps from the Windows taskbar. Turn that off on the Keymaps page to get it back. While an app that
  runs as administrator is in front, Windows still opens the taskbar apps, and the Windows key still opens Start.
- Apps that allow only one instance, such as many chat apps, can't open another window from the dock. They show the one they have,
  even if it is on another desktop.
- Files are found by name only, and only in the places that Windows Search indexes.

## 0.2.0 (2026-12-26)

### New features

- **Dock:** a dock at the bottom of the screen, inspired by the one in macOS. It is off until you turn it on.
  - It shows the apps you keep, other open apps, a Start button and the Recycle Bin. A dot marks an open app, and a wider
    mark in your accent color the one you are using.
  - Click an app to open it, bring it to the front or minimize it. Middle-click for a new window. Right-click to choose a
    window, keep the app in the dock or close it.
  - Icons grow under the pointer, and bounce while an app opens or wants your attention.
  - Drag an icon to move it, or up and off the dock to remove it.
  - It uses the same styles and themes as the bar.
- **Dock page in Panel Settings:**
  - Set the container margin, items margin, container padding, corners, icon size and magnification.
  - Turn on automatic hiding, or show the dock on every display.
  - Turn the Start button, Recycle Bin, app names, marks for open apps and bouncing icons on or off.
- **Hide Windows taskbar:** a switch on the General page. The taskbar's space becomes free for windows, and the taskbar comes
  back when you quit the panel, or if the panel stops unexpectedly. It is always hidden while the dock is on, also at startup.

### Bug fixes

- Fullscreen apps now cover the bar. Before, the bar could stay on top of them. Only the display with the fullscreen app is
  affected.
- The bar no longer covers the toolbar of the Snipping Tool.
- Tooltips now have rounded corners, follow your theme, and appear centered next to what they name.

These problems came up while the dock was being made. They were never in a release:

- Hiding and showing the dock automatically is smooth, and the dock opens reliably at the edge of the screen.
- The mark for the active app follows right away when you switch apps, and stays while a dialog, a menu or Start is open.
- The dock and the Windows taskbar are never on the screen together.

## 0.1.0 (2026-12-26)

The first release.

### New features

- **Bar:** a panel at the top of every display, or only the main one, with a logo menu, virtual desktops, a clock with a
  calendar, media controls, tray icons, notifications and system status.
- **Quick settings:** Wi-Fi and Bluetooth with lists to connect, Airplane Mode, hotspot, Night Light, display mode, brightness,
  volume and dark mode.
- **Styles and themes:** opaque, acrylic, mica or liquid glass, with built-in themes, accent colors and your own theme files.
- **Panel Settings:** sizes, spacing, fonts, corners, blur, your own logo, icons in menus, and start with Windows.
- **Extensions (experimental):** small programs that add their own button and popup to the bar.
- **Installer:** installs for your account only, with .NET included.

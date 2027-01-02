# Change log

What changed in each version of WinPanel, newest first. Downloads are on the
[Releases](https://github.com/needlepinn/winpanel/releases) page.

## 0.5.0 (2027-01-03)

### New features

- **App switcher:** Alt + Tab now shows your open apps as a row of large icons, as in macOS, with the number of new notifications on
  them. Stay on an app for a moment to see live previews of its windows, and choose one. On the new App Switcher page you can get
  Windows' own switcher back, turn the previews off, show an icon for every window, and set the icon size. The switcher is on
  after you update.
- **Genie effect:** windows flow into their icon in the dock when you minimize them, as in macOS. They flow back out when you open
  them from the dock, the app switcher or search. Set the speed or turn it off on the Dock page.

### Bug fixes

- **Clipboard history:** Win + V stays open when the Windows key is set to not open Start. Before, it closed as soon as you let go
  of the Windows key.
- **Dock:** clicking an app restores its window also when that window kept the focus while minimized. Before, the click did nothing.
- **Dock:** an app is now also marked as the one you are using while one of its dialogs is in front. Some dialogs weren't recognized.

### Known issues

- Clicking Task Manager in the dock doesn't open or minimize its window. This will be fixed later.

### Known limits

- The genie effect needs the dock. When you restore a window in another way, such as with Windows' own Alt + Tab, Windows plays its
  own animation, out of the icon. The same happens when more than three windows move at once.
- While an app that runs as administrator is in front, Alt + Tab still opens Windows' own switcher.

## 0.4.0 (2026-12-27)

### New features

- **Real-time blur:** in Liquid Glass, Mica and Acrylic, the bar, popups and dock now follow what moves behind them, such as a video.
  Most of them showed a still picture before. Turn it off on the Style page.
- **Win + Space opens search:** this is the new default instead of Alt + Space, also if you already use WinPanel. Windows normally
  switches the keyboard language with it. Choose another shortcut on the Search page to get that back.
- **Keymaps:** the page now also lists the keys that WinPanel takes over from Windows, what they normally do, and how to give them back.
- **Calendar:** a gear opens Windows' date and time settings.
- **Shadow settings:** on the Style page, set how dark the shadow below the bar is for each style, and how far it reaches.
- **End Task:** in the right-click menu of open apps in the dock. It ends an app that no longer responds, without saving. File Explorer
  doesn't have it, because it also draws the desktop. For apps that run as administrator it is off.

### Bug fixes

- **Bar:** its shadow in Acrylic and Mica is much softer. Windows drew a strong one that nobody could change, so the panel now
  draws its own. It goes away while a window is maximized.
- **Snipping Tool:** the bar and dock no longer cover its toolbar when it opens without coming to the front.
- **Screenshots:** a popup now stays open when the Snipping Tool opens, so you can capture it.
- **Wi-Fi and Bluetooth:** the ends of the Connect and Disconnect buttons are round again, instead of stretched, and their text is centered.

These problems came up while the new features were being made. They were never in a release:

- The Snipping Tool no longer closes by itself when a popup is open.
- The bar, popups and dock stay visible in screenshots while their background is live.

### Known issues

- Clicking Task Manager in the dock doesn't open or minimize its window. This will be fixed later.

### Known limits

- Win + Space no longer switches the keyboard language while search uses it. While an app that runs as administrator is in front,
  it still does.
- Real-time blur uses more of the processor while something moves behind the panel. When nothing moves, it draws nothing.
- End Task closes every window of the app, also on other desktops, and unsaved work is lost.

## 0.3.1 (2026-12-27)

### New features

- **Crash reports:** if WinPanel closed unexpectedly, it asks at the next start whether you want to report it. GitHub opens in your
  browser with a report that you can read and change first. Nothing is sent by itself. Turn this off on the About page.
- **Logs:** WinPanel notes when it started, closed and crashed. Open the folder from the About page.
- **Installer:** it finds the version you have. The button says Update if yours is older, or Reinstall if it is the same.

### Bug fixes

- WinPanel no longer crashes when Windows has no details about the player anymore, such as when it closes.

### Known issues

- Clicking Task Manager in the dock doesn't open or minimize its window. This will be fixed later.

### Known limits

- WinPanel also asks for a report after you end it in Task Manager, because it can't tell that from a crash.
- To send a report, you need a GitHub account. Reports on GitHub are public.

## 0.3.0 (2026-12-27)

### New features

- **Search:** press Alt + Space, or click the search icon on the bar, to find apps, open windows, files, Windows settings and
  actions from one field in the middle of the screen.
  - It answers sums and conversions, such as `15% of 80` or `10 km to miles`. Press Enter to copy the result.
  - It opens websites and web searches in your browser. Nothing is sent while you type.
  - What you open most comes first. Search counts that on your PC only, and never keeps what you type.
- **Search page in Panel Settings:** choose the shortcut, the search engine and what search finds, or turn search off. You can
  also hide the search icon on the bar, here or on the General page.
- **Win + number:** press Win + 1 to 9 to go to that virtual desktop, and Win + 0 for the tenth.
- **Slide between desktops:** Win + number and the desktop dots slide straight to the desktop you choose, on every display. Turn
  it off on the General page.
- **Keymaps page in Panel Settings:** lists every shortcut. Two switches here give Win + number back to the Windows taskbar, and
  stop the Windows key from opening Start. Shortcuts such as Win + E keep working.
- **Open New Instance:** in the right-click menu of every app in the dock. It replaces Open and New Window.

### Bug fixes

- Clicking the dot of a desktop goes straight there, instead of passing the desktops in between.
- Clicking an app in the dock opens a new window when the app has none on the current desktop. Before, File Explorer took you to
  the desktop where it had one.

These problems came up while the new features were being made. They were never in a release:

- Typing in search is fast. The window no longer resizes for every letter, and search no longer completes words inside the field.
- Win + number goes straight to the desktop you choose, and the slide starts right after you press the keys.

### Known limits

- Alt + Space no longer opens the menu of a window while search uses it. Choose another shortcut to get that back.
- Win + number no longer opens apps from the Windows taskbar, unless you turn that off on the Keymaps page.
- While an app that runs as administrator is in front, Win + number still opens taskbar apps, and the Windows key opens Start.
- Files are found by name only, and only in the places that Windows Search indexes.
- Windows have no shadow while desktops slide. Ctrl + Win + arrow still uses the slide of Windows itself.
- Apps that allow only one instance, such as many chat apps, can't open another window from the dock. They show the one they have,
  even if it is on another desktop.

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

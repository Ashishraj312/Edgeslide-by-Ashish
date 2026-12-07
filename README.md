# EdgeSlide

Slide your finger along the edge of your MacBook trackpad to change **volume** or **brightness**.
A small HUD appears while you slide and disappears the moment you lift your finger.

**Platforms:** macOS (this page) and **Windows laptops** (see [Windows version](#windows-version) below).

| Edge | Gesture | Default |
|---|---|---|
| Right | slide up / down | Volume |
| Left | slide up / down | Brightness |
| Bottom | slide left / right | Off (can be enabled) |

Settings (menu-bar icon → Settings): action per edge, edge size (2–30% of the trackpad), sensitivity,
optional Option-key requirement, HUD on/off, launch at login.

**Requirements:** a Mac with a built-in trackpad, macOS 13 or newer (built and tested for Apple Silicon).
The app lives in the menu bar only (no Dock icon).

---

## Install (recommended): one command

Open **Terminal** (Cmd + Space, type `Terminal`, press Enter), paste this and press Enter:

```
curl -fsSL https://raw.githubusercontent.com/Ashishraj312/Edgeslide-by-Ashish/main/install.sh | bash
```

This downloads the latest release, puts `EdgeSlide.app` in **Applications**, and opens it.
You will see a hand icon in the menu bar. That's it.

## Install manually (download the zip)

1. Open the **Releases** page of this repo and download `EdgeSlide.zip`.
2. Double-click the zip to extract it, then drag `EdgeSlide.app` into **Applications**.
3. The app is not notarized by Apple, so macOS blocks the first launch. Fix it with either:
   - Terminal: `xattr -dr com.apple.quarantine /Applications/EdgeSlide.app`, then open the app, **or**
   - Open the app once (it will be blocked), go to **System Settings → Privacy & Security**,
     scroll down and click **Open Anyway**, then confirm.
4. Click the hand icon in the menu bar → **Settings**.

## Using it

1. Put one finger on the very edge of the trackpad (the edge area is 8% by default).
2. Slide up/down along the edge. The HUD shows the level.
3. Lift your finger and the HUD disappears.

Tips: gestures with two or more fingers are ignored, so normal scrolling is not affected.
If it triggers by accident, make the edge area smaller or turn on **Require Option key**.

## Update

Run the install command again. It replaces the old app. Your settings are kept.

## Uninstall

Quit EdgeSlide from the menu-bar icon, then:
```
rm -rf /Applications/EdgeSlide.app
```

## Build from source

```
git clone https://github.com/Ashishraj312/Edgeslide-by-Ashish.git
cd Edgeslide-by-Ashish
bash build.sh
```
If Swift is missing, run `xcode-select --install` first. The app is created in `build/EdgeSlide.app`
(and `build/EdgeSlide.zip`). An app built on your own Mac is not quarantined, so no extra step is needed.

## Troubleshooting

- **"Trackpad not found" / nothing happens:** allow EdgeSlide in
  **System Settings → Privacy & Security → Input Monitoring**, then reopen the app.
- **Blocked on first launch:** see step 3 of the manual install.
- **Stopped working after a macOS update:** EdgeSlide uses Apple's private `MultitouchSupport` and
  `DisplayServices` frameworks, which can change between macOS versions. Open an issue.

---

## Windows version

Same idea for Windows laptops: slide along the touchpad edge to change volume or brightness.
It lives in the system tray (right-click the icon for Settings) and has the same options as the Mac app
(action per edge, edge size, sensitivity, optional **Alt** key requirement, HUD on/off, launch at login).

**Requirements**
- Windows 10 or 11 (64-bit).
- A laptop touchpad that uses the standard **Windows Precision Touchpad** driver (most modern laptops do).
  Older touchpads with a vendor-only driver do not send touch positions to Windows, so EdgeSlide cannot see them.
- **Brightness** works on the built-in laptop screen only (not external monitors). Volume works for the default speaker/headphones.

### Install (recommended): one command

Open **PowerShell** (press the Windows key, type `PowerShell`, press Enter), paste this and press Enter:

```
irm https://raw.githubusercontent.com/Ashishraj312/Edgeslide-by-Ashish/main/windows/install.ps1 | iex
```

This downloads the latest release to `%LOCALAPPDATA%\EdgeSlide`, adds a Start-menu shortcut and starts it.
Look for the icon in the system tray (bottom-right; click the `^` arrow if it is hidden).

### Install manually

1. Open the **Releases** page and download `EdgeSlide-Windows.zip`.
2. Extract it anywhere and double-click `EdgeSlide.exe`.
3. The app is not code-signed, so Windows SmartScreen may warn on first launch: click **More info → Run anyway**.

### Using it

Put one finger on the very edge of the touchpad (8% by default) and slide up/down (left/right for the bottom edge).
Gestures with two or more fingers are ignored. If it triggers by accident, make the edge area smaller
or turn on **Require Alt key**.

### Uninstall

Right-click the tray icon → **Quit EdgeSlide**, then delete the folder `%LOCALAPPDATA%\EdgeSlide`
(and the Start-menu shortcut). Settings are stored in `%APPDATA%\EdgeSlide`.

### Build from source (Windows)

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then:

```
git clone https://github.com/Ashishraj312/Edgeslide-by-Ashish.git
cd Edgeslide-by-Ashish
dotnet publish windows/EdgeSlide.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out
```
The app is `out\EdgeSlide.exe`.

### Windows troubleshooting

- **"No Windows Precision Touchpad found":** your touchpad probably uses an older vendor driver. In
  **Settings → Bluetooth & devices → Touchpad** you should see the full set of touchpad gestures if it is a Precision Touchpad.
- **Nothing happens:** tray icon → **Restart Touchpad Engine**. Then tray icon → **Open log file** and check
  that it says `touchpad ready` with X/Y ranges. If not, please open an issue and paste the log.
- **Brightness does nothing:** it only works on the laptop's own screen (WMI), not on external monitors.

## Maintainer: publish a release

```
git tag v1.0
git push origin v1.0
```
GitHub Actions builds the Mac app on a macOS runner (`EdgeSlide.zip`) and the Windows app on a Windows runner
(`EdgeSlide-Windows.zip`) and attaches both to the release.
For a new version use a new tag (`v1.1`, ...). To test the Windows build without a release, run the
**Build EdgeSlide for Windows** workflow manually from the Actions tab and download the artifact.

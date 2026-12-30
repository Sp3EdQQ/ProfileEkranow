# Profile ekranów (Display Profiles)

<a href="README.md"><img src="zrzuty/jezyk/pl.svg" alt="Polski" height="34"></a> <a href="README.en.md"><img src="zrzuty/jezyk/en-wybrany.svg" alt="English (selected)" height="34"></a>

![The app window: profiles on the left, a three-monitor layout on the right](zrzuty/okno.png)

## Contents

- [What it does](#what-it-does)
- [How to install](#how-to-install)
- [How to use](#how-to-use)
- [Help](#help)
- [Technology](#technology)

## What it does

Do you have several monitors, or a TV connected to your computer? This app remembers how they are set up and brings that back with one click or a keyboard shortcut.

Arrange your screens in Windows the way you like and save that as a profile, such as "Desk" or "TV". A profile remembers which screens are on, where they stand and which one is rotated. It also switches your sound output and microphone.

Win+P in Windows can only duplicate or extend the picture, or keep a single screen. Here you decide exactly which screens are on and how. If a new screen doesn't turn on, the previous layout comes back.

The app itself is in Polish, so the steps below give each button's Polish name with a translation.

## How to install

1. Download **ProfileEkranow.exe** from the [latest release](https://github.com/Sp3EdQQ/ProfileEkranow/releases/latest).
2. Move the file to a folder of its own, such as `Documents\Display Profiles`. The app keeps its settings there.
3. Run it. If Windows shows a warning, click **More info**, then **Run anyway**. It appears because the app has no paid signature.

You need Windows 11. There is nothing else to install.

## How to use

1. Arrange your screens in Windows, then click **Zapisz obecny układ** (Save current layout) in the app. Name the profile, for example "Desk".
2. Change the layout, for example leave only the TV on, and save a second profile.
3. Click the **Skrót klawiszowy** (Keyboard shortcut) field and press the keys you want to use for this profile.
4. Tick **Uruchamiaj z Windows** (Start with Windows) if the app should start with your computer.

From now on, switch screens with the shortcut or the **Włącz** (Turn on) button. When you close the window, the app stays next to the clock. Right-click its icon to see your profiles.

## Help

- **The TV doesn't turn on:** turn it on with its remote first, then switch the profile.
- **Something doesn't work:** [describe the problem](https://github.com/Sp3EdQQ/ProfileEkranow/issues) and attach `log.txt` from the app's folder.
- **Updating:** choose **Zakończ** (Quit) in the icon's menu and replace the exe. Your profiles stay.
- **Removing:** untick **Uruchamiaj z Windows** (Start with Windows), choose **Zakończ** (Quit) and delete the app's folder.

## Technology

The app is written in C# on .NET 10, with a WPF window. It switches screens directly through the Windows API (`SetDisplayConfig`). It is a single exe that never connects to the internet.

### It recognizes the monitor, not its number

Windows gives screens numbers: `DISPLAY1`, `DISPLAY2` and so on. After a restart, or after you turn on a TV, the same monitor can get a different number. A profile based on numbers then lands on the wrong screen or fails with an error.

This app reads each monitor's EDID, the data its manufacturer stored in it: the model and serial number. It looks up the `DISPLAY` number only at the moment of switching and never saves it.

| | `DISPLAY` number | Model and serial number |
|---|---|---|
| After a restart | can change | stays the same |
| After moving a cable | can change | stays the same |
| After turning on a TV | can change | stays the same |

If two monitors report identical data, the app tells them apart by the port they are plugged into.

### It avoids leaving you without a picture

- **It doesn't move working screens.** A monitor that is on keeps its graphics card output, and a new one gets a free output. Windows can reject moving a working screen with error 87.
- **It turns on first, then turns off.** When you go from monitors to just a TV, one monitor stays lit until the TV is really on.
- **It checks the result.** After switching, it compares resolution, refresh rate, rotation, position, scale and HDR with the profile. If something doesn't match, it tries again.
- **It can back out.** If a screen doesn't turn on, it restores the previous layout and tells you which screen it was.

### Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet publish src -c Release
```

The finished file appears in `src\bin\Release\net10.0-windows\win-x64\publish`.

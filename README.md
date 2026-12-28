# Pit Crew

Compiles your Unreal Engine project by itself whenever its files change. For Windows 10 and 11.

![Pit Crew showing a compile error with a Send to Claude button](docs/screenshot.png)

- **Compiles by itself** and shows the errors in a plain list
- **Send to Claude** opens your chat with the errors and the code around them ready to paste
- **Drop in** a zip, a folder or single code files, or use Browse, paste or right-click > Send to
- **Scans the folders you pick** for new versions of your project
- **Share game** button runs your project's `Share Game.bat`
- **Post to players** button puts the finished game on your players' GitHub page
- **Adds "compiled"** to the name of an update once it has built
- **Backs up** the files it replaces, with an undo button, and never touches your `Saved` folder

## Download

| | |
|---|---|
| **[Installer](../../releases/latest/download/PitCrew-Setup.exe)** | Adds shortcuts, and you can remove it in Windows Settings. It can also make a portable copy. |
| **[Portable zip](../../releases/latest/download/PitCrew-Portable.zip)** | Unzip it anywhere, even a USB stick, and open `PitCrew.exe`. |

Windows may warn that the app is new. Choose **More info**, then **Run anyway**.

You also need Unreal Engine and Visual Studio's C++ tools ("Game development with C++"), the same as for opening a C++ project in Unreal.

## Start

1. Open Pit Crew and drop your `.uproject` file on the window.
2. Close Unreal when Pit Crew asks. Unreal can't be open while its files are compiled.

Both kinds check for new versions when they open.

---

**Private repository:** press "Sign in to GitHub" in the app and follow the three steps. It gets read-only access to this repository.

**Post an update:** raise the number in `src/Version.cs` and push. It is built, tested and published by itself.

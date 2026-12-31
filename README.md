<p align="center">
  <img src="docs/icon.png" width="96" alt="Unclose icon">
</p>

<h1 align="center">Unclose</h1>

<p align="center">
  <code>Ctrl+Shift+T</code> for all of Windows: closed the wrong window? It comes back,<br>
  in the same place, with the same document or all of its tabs.
</p>

<p align="center">
  <a href="https://github.com/SreckoIvanovic/unclose/actions/workflows/ci.yml"><img src="https://github.com/SreckoIvanovic/unclose/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI status"></a>
</p>

<p align="center">
  <img src="docs/screenshots/reopen.webp" alt="A folder window with three tabs is closed by mistake. Ctrl, Shift and T are pressed, a red sign saying Closed drops from the top of the screen, the window comes back and the sign turns over to a green Open." width="800">
  <br><sub>Drawn by the app itself. The desktop and the windows on it are stand-ins.</sub>
</p>

---

Every browser brings back a closed tab with `Ctrl+Shift+T`. Unclose does the same for everything else: programs, documents, and File
Explorer windows with all their tabs.

## Download

**[Download Unclose.exe](https://github.com/SreckoIvanovic/unclose/releases/latest)** for Windows 10 (19041+) or Windows 11, x64. It is a
single file of about 170 MB with everything in it, so nothing else has to be installed. Put it where it can stay, and run it.

The app is not code-signed, so Windows may say *"Windows protected your PC"*. Click **More info**, then **Run anyway**. The file was built
by GitHub from the code in this repository, and `gh attestation verify Unclose.exe -R SreckoIvanovic/unclose` checks that.

Or install it with [winget](https://learn.microsoft.com/windows/package-manager/winget/), which is part of Windows. Then open a new terminal and
start it with `unclose`:

```powershell
winget install SreckoIvanovic.Unclose
```

Or with [Scoop](https://scoop.sh):

```powershell
scoop bucket add sreckoivanovic https://github.com/SreckoIvanovic/scoop-bucket
scoop install unclose
```

The app never goes online, so it doesn't look for updates either. To get a new version, quit the app, then replace the file or run
`winget upgrade SreckoIvanovic.Unclose` or `scoop update unclose`. The Microsoft Store will do that by itself: Unclose is on its way there.

## Features

- **Press `Ctrl+Shift+T`** and the last closed thing opens again, in the same place and size. Press again for the one before it.
- **Hold it** to pick from the last ten.
- **Bring back several at once.** "Reopen these 3" in the list returns everything that was closed within the same minute.
- **The exact document.** Unclose asks Word, Excel and PowerPoint which document is open in which window, so the right one comes back even
  when several were open.
- **It never guesses.** If it isn't certain which file a program had open, it opens the program without one, and says so. Better no file than
  the wrong one.
- **Browsers, code editors and terminals keep the shortcut** for their own tabs. You can change the list of those programs.
- **Private.** The app has no network code. The list stays on your computer, and "Forget everything" empties it at once.
- **For everybody.** It works with the keyboard alone and with a screen reader, and follows the contrast themes, the text size and the
  animation setting of Windows.
- **Eight themes**, and a theme changes everything: the card, the list, the settings and the menu.

| Enamel | Neon | Paper | Steel |
|:---:|:---:|:---:|:---:|
| <img src="docs/screenshots/themes/enamel.webp" width="200" alt="A green enamel sign, like on the door of a shop"> | <img src="docs/screenshots/themes/neon.webp" width="200" alt="The same sign at night, made of neon tubes"> | <img src="docs/screenshots/themes/paper.webp" width="200" alt="Index cards in a wooden drawer"> | <img src="docs/screenshots/themes/steel.webp" width="200" alt="Colorful cards in a steel cabinet"> |
| **Reel** | **Cassette** | **Midnight** | **Snow** |
| <img src="docs/screenshots/themes/reel.webp" width="200" alt="A tape recorder with everything you closed on the tape"> | <img src="docs/screenshots/themes/cassette.webp" width="200" alt="The same tape in a bright shell"> | <img src="docs/screenshots/themes/midnight.webp" width="200" alt="A plain dark list"> | <img src="docs/screenshots/themes/snow.webp" width="200" alt="A plain white list"> |

## What comes back

| Closed | What comes back |
|---|---|
| A tab in File Explorer | the tab, in the same window if that is still open |
| A File Explorer window | the window with all its tabs |
| Word, Excel, PowerPoint | the exact document |
| Other programs | the program, with its file only when it is certain which one it was |
| Store apps | the app |
| Browser windows | the browser is asked to bring its own window back |

## Usage

The app lives next to the clock. Its icon is a small green sign.

| Action | How |
|---|---|
| Reopen the last closed thing | `Ctrl+Shift+T` |
| Pick from the last ten | Hold `Ctrl+Shift+T`, or click the icon |
| In the list | Arrow keys and `Enter`, or the mouse. `Shift+Enter` reopens everything that was closed together, `Delete` forgets one |
| Stop remembering for a while | Right-click the icon, **Pause** |
| Empty the list | Right-click the icon, **Forget everything** |
| Settings | Right-click the icon, **Settings**, or start the app again |
| Find out why something is on the list, or isn't | Right-click the icon, **What Unclose sees** |

In the settings you choose the theme, the shortcut, how much is remembered (10, 25 or 50), whether that survives a restart, and which
programs are never remembered.

## Good to know

- Unsaved text can't be brought back, only what was on disk.
- A private browser window looks like any other from outside, so after closing one the browser reopens its last normal window.
- Programs that ran as administrator come back as administrator, so Windows asks for permission again. It doesn't let other programs move
  their windows, so they open wherever they like. Chrome, Edge and Brave are the exception: they give those rights up as soon as they
  start, so there is nothing to bring back.
- File Explorer has tabs since Windows 11 22H2. Before that, every folder has a window of its own, and that comes back.

## How it works

- **WPF on .NET 10**, without any NuGet packages in the app.
- **Remembering:** once a window is closed, it is too late to ask what it was. So [`WindowWatcher`](src/Unclose/Services/WindowWatcher.cs) follows
  windows while they are open and keeps a snapshot of each. When one disappears, it waits half a second, and
  [`CloseRules`](src/Unclose/Core/CloseRules.cs) decides whether the window was closed, hidden, replaced or moved to another desktop. Splash screens,
  dialogs and everything that Windows closes while shutting down don't count.
- **Folders:** [`ExplorerSource`](src/Unclose/Services/ExplorerSource.cs) reads every tab of File Explorer. New tabs are opened with a command that
  Explorer uses itself. It isn't documented, so if it ever stops working, the folder opens in a new window instead.
- **Documents:** [`OfficeSource`](src/Unclose/Services/OfficeSource.cs) asks Office through its accessibility interface. For other programs, the file on
  the command line counts only when its name is also in the title of the window.
- **Reopening:** [`Restorer`](src/Unclose/Services/Restorer.cs) has File Explorer start the program, like a double click does. That way it finds its
  own settings, also when Unclose comes from the Microsoft Store. Browsers keep a list of closed windows themselves, so they are sent their
  own `Ctrl+Shift+T`. One that has no window left gets a small one for a moment, just to press it in.
- **The shortcut:** [`HotkeyService`](src/Unclose/Services/HotkeyService.cs) lets go of it as soon as a program that needs it is in front.
- **The themes:** each is a set of [colors](src/Unclose/Core/Themes.cs) and one of four [looks](src/Unclose/UI/CardFace.cs).
  [Tests](tests/Unclose.Tests/ThemeTests.cs) measure whether everything can be read, and draw every theme with the largest text there is.

## Building

Needs the .NET 10 SDK on Windows 10 (19041) or later. `Install.cmd` builds the app and installs it for the current user. Or by hand:

```powershell
dotnet run --project src/Unclose
dotnet test tests/Unclose.Tests
```

[`tests/Unclose.LiveTests`](tests/Unclose.LiveTests/Program.cs) tries the finished app on a real desktop: it opens its own windows, closes them, presses
the real shortcut and checks what came back. [GitHub does that](.github/workflows/ci.yml) after every change, on two versions of Windows, and also
installs the app, its package for the Store, and removes both again.

## Similar projects

The idea is not new:

- [ExplorerTabUtility](https://github.com/w4po/ExplorerTabUtility) reopens closed File Explorer tabs and windows, among many other Explorer features.
- [Reopen](https://github.com/pizza-p4rkr/reopen) reopens apps, folders and files from the tray.

Unclose is its own code. It covers folders with all their tabs, documents and programs in one place, and it asks Office which document was
open instead of guessing.

## Privacy

What is remembered, where, and what never is: [PRIVACY.md](PRIVACY.md).

## License

[MIT](LICENSE)

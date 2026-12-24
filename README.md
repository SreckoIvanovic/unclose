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
  <img src="docs/list.png" alt="The list of recently closed windows" width="520">
</p>

> Work in progress. There is no release to download yet.

## How it works

- **Press `Ctrl+Shift+T`** and the last closed thing opens again. Press again for the one before it.
- **Hold it** to pick from the last ten.
- Or click the icon next to the clock.

| Closed | What comes back |
|---|---|
| A tab in File Explorer | the tab, in the same window if that is still open |
| A File Explorer window | the window with all its tabs |
| Word, Excel, PowerPoint | the exact document, even when several were open |
| Other programs | the program, with its file only when it is certain which one it was |
| Store apps | the app |
| Browser windows | the browser is asked to bring its own window back |

Programs that already use `Ctrl+Shift+T` for their own tabs (browsers, code editors, Windows Terminal) keep it. The list of those programs can be changed.

Unclose never guesses a document: better a program without a file than the wrong file. Unsaved text can't be brought back.

## Privacy

Unclose has no network code. The list of closed windows stays on your computer and can be emptied at any time with "Forget everything". It never contains window titles or the pages open in a browser. More in [PRIVACY.md](PRIVACY.md).

## Building

Needs the .NET 10 SDK on Windows 10 (19041) or later. The app itself uses no packages, only what Windows and .NET already have.

```powershell
dotnet run --project src/Unclose
dotnet test tests/Unclose.Tests
```

`tests/Unclose.LiveTests` tests the real app on the real desktop: it opens its own windows, closes them, presses the real shortcut and checks what came back.

### How it is put together

Once a window is closed, it is too late to ask what it was. So `WindowWatcher` follows windows while they are open and keeps a snapshot of each. When one disappears, it waits half a second, decides whether the window was closed, hidden, replaced or moved to another desktop, and only then puts it on the list. `ExplorerSource` and `OfficeSource` read folders and documents, `Restorer` opens things again, and everything that can be decided without Windows lives in `Core`, where it is easy to test.

## Similar projects

The idea is not new:

- [ExplorerTabUtility](https://github.com/w4po/ExplorerTabUtility) reopens closed File Explorer tabs and windows, among many other Explorer features.
- [Reopen](https://github.com/pizza-p4rkr/reopen) reopens apps, folders and files from the tray.

Unclose is its own code. It covers folders with tabs, documents and programs in one place, and it asks Office which document was open instead of guessing.

## License

[MIT](LICENSE)

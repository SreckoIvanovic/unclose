# Unclose

Closed the wrong window? Press `Ctrl+Shift+T` and it comes back: the program, the document or the folder with all its tabs, in the same place on the screen.

Browsers have had this shortcut for years. Unclose brings it to the rest of Windows.

> Work in progress. Nothing to download yet.

## Building

Needs the .NET 10 SDK on Windows 10 (19041) or later.

```powershell
dotnet build src/Unclose
dotnet test tests/Unclose.Tests
```

## Privacy

Unclose has no network code. The list of closed windows never leaves your computer.

## Similar projects

- [ExplorerTabUtility](https://github.com/w4po/ExplorerTabUtility) reopens closed File Explorer tabs and windows, among many other Explorer features.
- [Reopen](https://github.com/pizza-p4rkr/reopen) reopens apps, folders and files.

The idea is not new. Unclose is its own code, written to cover folders with tabs, documents and programs in one place.

## License

[MIT](LICENSE)

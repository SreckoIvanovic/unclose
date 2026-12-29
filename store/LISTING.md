# Microsoft Store listing (en-US)

What goes into Partner Center > the app > Submission > Store listings > English (United States).

## Description

Every browser brings back a closed tab with Ctrl+Shift+T. Unclose does the same for all of Windows.

Closed the wrong window? Press Ctrl+Shift+T. The program, the document or the folder with all its tabs opens again, in the same place and in the same size. Press it again for the one before.

• Folders with all their tabs: a File Explorer window comes back the way it was, and a single closed tab goes back into its window.
• The exact document: Word, Excel and PowerPoint come back with the right file, even when several were open.
• A list of the last ten: hold the shortcut, then choose with the arrow keys or the mouse.
• Several at once: one button brings back everything you closed within the same minute.
• Never a wrong guess: if it isn't certain which file a program had open, Unclose opens the program without one and tells you.
• Out of the way: browsers, code editors and terminals keep the shortcut for their own tabs. You can change which ones.
• Eight themes: a shop sign in enamel or neon, a card drawer in wood or steel, a tape recorder in dark or light, and a plain card in dark or light.

YOUR LIST, YOUR COMPUTER
The app has no network code at all. The list of closed windows stays on your computer, and "Forget everything" empties it at once. Window titles are never kept, and neither is anything you do in a browser.

GOOD TO KNOW
Unsaved text can't be brought back, only what was on disk. Browser windows are reopened by the browser itself.

Unclose is free and open source, with no account, no ads and no tracking.

## What's new in this version

Leave it empty for the first version.

## Product features (one per line)

Reopens the last closed program, document or folder with Ctrl+Shift+T
File Explorer windows come back with all their tabs
Word, Excel and PowerPoint come back with the exact document
Everything returns to the same place and size
Hold the shortcut to pick from the last ten
Brings back everything closed within the same minute at once
Browsers and code editors keep the shortcut for their own tabs
Eight themes, from an enamel shop sign to a tape recorder
Programs you choose are never remembered
No network code: the list stays on your computer
Can be used without a mouse and with a screen reader
Follows the contrast themes and the text size of Windows

## Short description

Ctrl+Shift+T for all of Windows. Closed the wrong window? The program, the document or the folder with all its tabs comes back, in the same place. Hold the shortcut to pick from the last ten. Free, and the list never leaves your computer.

## Search terms (max 7)

reopen closed window
undo close
restore folder
file explorer tabs
recently closed
shortcut
productivity

## Other fields

- Category: Utilities & tools
- Does it access, collect or transmit personal information? Yes, it accesses some: the names of closed programs, documents and folders. They are kept on the computer only and are never sent, and the privacy policy says so.
- Privacy policy URL: https://github.com/SreckoIvanovic/unclose/blob/main/PRIVACY.md
- Website: https://github.com/SreckoIvanovic/unclose
- Support contact: https://github.com/SreckoIvanovic/unclose/issues
- Copyright: © 2026 Srecko Ivanovic
- Pricing: Free, markets: all
- System requirements: keyboard
- Age rating questionnaire: no violence, no content from other users, no purchases, nothing is shared

## Screenshots

In [screenshots](screenshots), 1920 x 1080. The app drew them itself, only the desktop and the windows on it are stand-ins.

| File | Caption |
|---|---|
| `1-back.png` | Closed the wrong window? Ctrl+Shift+T brings it back, with all its tabs. |
| `2-list.png` | Hold the shortcut to pick from the last ten. |
| `3-together.png` | One button brings back everything you closed within the same minute. |
| `4-paper.png` | Paper: a drawer of index cards, with a color for every kind of thing. |
| `5-reel.png` | Reel: everything you closed is on the tape. |
| `6-neon.png` | Neon: the shop sign at night. |
| `7-settings.png` | Eight themes, and only the settings you need. |
| `8-snow.png` | Snow, the plain one. The list never leaves your computer. |

To draw them again: `dotnet run -c Release --project tools/Pictures -- pictures store/screenshots`.

The app tile icon (1:1, 300 x 300) is [Tile.png](Tile.png).

## Restricted capabilities (Submission options)

runFullTrust:

> Unclose is a Win32 desktop app (WPF, .NET). To reopen what was closed, it has to notice when windows of other programs open and close, read which program, document or folder was in them, start programs again and move their windows back into place. It also registers a global shortcut and shows an icon next to the clock. That needs full trust.

## Notes for certification (Submission options)

> HOW TO TEST
> 1. Start the app. A small window says "Close this window, then press Ctrl+Shift+T". Do that, and the window comes back.
> 2. Open a folder in File Explorer, or a program such as Notepad. Keep it open for at least two seconds, then close it.
> 3. Press Ctrl+Shift+T. It opens again in the same place.
> 4. Close two or three windows, then hold Ctrl+Shift+T for half a second. The list of closed windows appears. Choose one with the arrow keys and Enter, or click "Reopen these 3".
> 5. The icon next to the clock (it may be behind the arrow) has a menu with the settings, "Forget everything" and "Quit".
>
> THE SHORTCUT
> While a browser, a code editor or Windows Terminal is in front, Ctrl+Shift+T is left to that program, because it reopens tabs there. This is intended, and the list of those programs is in the settings.
>
> CAPABILITIES
> runFullTrust: a Win32 desktop app (WPF, .NET) that follows the windows of other programs, to be able to reopen them.
> There is no internetClient: the app has no network code.
>
> PRIVACY
> The list of closed windows is a file in the app's own folder on the computer. It is never sent anywhere. Window titles and browser pages are not kept.
>
> No account is needed.

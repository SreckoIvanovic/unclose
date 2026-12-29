# Privacy

Unclose has no network code. It sends nothing, to anyone.

**What it remembers.** For each of the last closed windows: the program, the document or folders that were open in it, where it was on the screen, and when it was opened and closed. That is what is needed to open it again. For an Office document in OneDrive or SharePoint, the document is remembered by its address there.

**What it never keeps.** Window titles, the pages open in a browser, the contents of documents, or anything you type. About a browser it only knows that a window was open and which profile it belonged to.

**Where.** In `%APPDATA%\Unclose\closed.json` on your computer. The version from the Microsoft Store keeps it in its own folder, which Windows removes together with the app. Turn off "Remember after a restart" and the list is kept in memory only. "Forget everything" empties it at once.

**The log.** `log.txt` in the same folder helps to find faults. It names programs, but never documents or folders, and it is deleted when it grows over 200 KB.

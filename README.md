# Ready Notes

A note-taking app for Windows. Notes are in tabs, the tabs stand in rows, and everything is saved as you type.

![The main window: binders and folders on the left, tabs above, and a note with a checklist, a table, a post-it and stickers](docs/screenshots/main.png)

- **Nothing to save.** Every key goes to one database file at once, so a crash or a closed window loses nothing. Older versions of each note are kept.
- **Binders, folders and tabs.** Sets of notes with tabs of their own, search over all of them, an archive and a recycle bin.
- **More than text.** Checklists, tables, pictures to draw on, post-its, over 2,000 stickers, links between notes, reminders.
- **Yours.** The notes stay on your PC. No account, no ads, no tracking. A binder can have a password, which encrypts it.
- **In and out.** Drop text files in; save as text, Markdown, HTML, rich text, Word or PDF; automatic backups.

## Install

1. Download `ReadyNotes-<version>-Setup.exe` from the [latest release](https://github.com/seenixh/ReadyNotes/releases/latest).
2. Run it. It installs for your account only, so it needs no administrator, and it brings everything it uses with it.

It runs on Windows 10 (version 1809 or later) and Windows 11, 64-bit.

The installer isn't code-signed, so Windows SmartScreen may show "Windows protected your PC": choose **More info**, then **Run anyway**. To make sure the file is the one published here, compare its SHA-256 with the `.sha256` file beside it:

    Get-FileHash .\ReadyNotes-<version>-Setup.exe

## Updates

The app looks for a new version here on GitHub about once a day and installs it by itself: when you close the app, as Windows starts it, or while nobody uses the PC. The installer is only used when its size and SHA-256 are what GitHub says and it is a newer Ready Notes. Settings > Updates shows what is new, and switches both off. **Help > Check for updates** looks right away.

A check is a plain request to GitHub for the newest release. It says nothing about you, your PC or your notes, and the app uses the internet for nothing else.

![Settings, at the section about updates](docs/screenshots/settings.png)

## A look around

### Pictures you can work on

A picture gets a space of its own in the note. Move, resize, turn, flip and crop it, add more pictures, arrows, shapes, words and numbers, and blur what nobody should see.

![A picture of a lake with a circle, an arrow, a label and numbers on it, and the picture toolbar above it](docs/screenshots/picture-space.png)

### Two notes side by side

Read one note while writing in the other. Here the binders are shown as a column of icons.

![Two notes beside each other](docs/screenshots/side-by-side.png)

### Compare notes

What is different between two notes, or a note and a file, line by line and word by word.

![Two versions of a plan with the differences marked](docs/screenshots/compare.png)

### Stickers

Over 2,000 in 47 topics, with a search. Stamp them anywhere, then move, resize and turn them.

![The box to pick stickers from](docs/screenshots/stickers.png)

### Themes

Light, dark, like Windows, or in the colors of an old letter.

| Dark | Parchment | Old letters |
|---|---|---|
| ![The dark theme](docs/screenshots/theme-dark.png) | ![The Parchment theme](docs/screenshots/theme-parchment.png) | ![The Old letters theme](docs/screenshots/theme-letters.png) |

*All notes in these pictures are made up.*

## All features

- **Saves by itself.** Every key goes to one database file at once: `%APPDATA%\Ready Notes\notes.db`. There are no files to look after. Older versions of a note are kept (Tools > Version history).
- **Tabs in rows.** A new row starts every 5 tabs, or any other number: the button beside the `+`. Tabs can be dragged, colored, renamed and pinned.
- **Room to write.** The list of notes, the tab bar and the toolbar can each be hidden in the View menu (F9 for the list, Shift+F9 for the tabs). Right below the search box are the order of the list and the buttons for a new note, a new folder and a new binder. A new note also starts with the `+` beside the tabs, or Ctrl+T.
- **Folders and order.** Notes can be dragged up and down in the list; from then on it keeps that order ("My order"; the button above the list switches between that, newest first and by name). A note dropped on another one makes a folder of both, and a click on a folder opens and closes it. Folders can also be made with the button above the list or File > New folder. Alt+Up and Alt+Down move a note, a folder or a binder without the mouse.
- **Themes.** Light, dark, like Windows, or in the colors of an old letter: *Old letters* (aged paper on a dark wooden desk) and the light *Parchment*, *Aged parchment*, *Papyrus*, *Candlelight*, *Sealing wax* and *Quill and ink*.
- **Binders.** Sets of notes, each with folders and tabs of its own. The list on the left shows them all; the one whose tabs are shown is bold. A click on a binder's name goes to it, and another click (or one on its arrow) closes and opens it. Binders can be dragged up and down, and notes and folders can be dragged from one to another. The button left of the tabs and Alt+1 to Alt+9 switch between them too. A search, the archive and the Recycle Bin go over all binders. (Before version 1.6 they were called profiles; in the database they still are.)
- **How the binders are shown.** The button at the left below the search box (also View > Binders in the sidebar, and Settings > Look) changes the list: *All in one list*; *Tabs*, with a tab for each binder above its notes; a *Drop-down menu* to pick one from; or *Icons beside the notes*, a column with the icon and first letter of each binder. With the mouse on any of the icons the names of all binders appear beside them, and a click on an icon or a name shows its notes. In the last three the list has the notes of one binder at a time. Tabs and icons can be dragged into another order, and notes and folders can be dropped on them (over the drop-down menu, the binders appear to drop them on). A right-click shows what else can be done with a binder, and a double-click changes its name and color.
- **Archive and Recycle Bin.** Closing a tab keeps its note in the list. The bin button on a note in the list deletes it, after a question. Deleted notes stay in the bin until they are restored or the bin is emptied.
- **Writing.** Fonts, sizes, colors, bold, italic, underline, strikethrough, headings, bullets, numbering, checklists, tables, links, pictures, code blocks, spell check, word wrap (its button in the toolbar, beside the alignment, shows a turning arrow while it is on), zoom, find and replace, search in all notes, print. With word wrap off, centered and right-aligned text still lines up with the window, however long other lines are.
- **Picture spaces.** A picture that is added (toolbar, Insert > Picture, dropped or pasted) gets a space of its own: as high as the picture and as wide as the note. A line above and below it shows while the space is worked in; a click outside it takes the lines away. With word wrap off it is as wide as the window, however long the lines are, and it stays in sight when they are scrolled sideways. In the space, pictures can be dragged about, made larger and smaller by their grips, turned by the round grip, flipped, cropped, and put over or under each other. What lies on a picture (shapes, words, blurred spots) goes along when it is moved, turned or made larger; the `...` menu switches that off. More pictures can be added, dropped or pasted into it. The bars in the middle of the two lines make the space higher or lower.
  - The toolbar that comes up with it adds rectangles, circles, arrows, lines and other shapes, a pen and a highlighter, text boxes, numbers that count on by themselves, and spots that blur, pixelate or cover what is below. It also has colors, thickness and a background color for the space; `...` and the right mouse button have the rest, like lining pictures up, saving the space as one picture, and deleting it.
  - **Detach from picture space** in the right-click menu of a picture takes it out: it then lies over the text like a sticker, with what is on it, and can be dragged anywhere in the note, made larger, turned and flipped. When it is dragged over a picture space or another detached picture, "Hover to merge with picture space" shows beside the mouse. Held there for a second and let go of, it goes into that space (two detached pictures get one of their own); let go of sooner, it stays where it is, over the other one. Its own right-click menu has the same, and *New picture space from picture*. Detached pictures are printed and are in PDF, Word and HTML files where they lie; in Markdown and rich text files they come below their line.
  - What is in a space is saved with the note and can be undone. Words in text boxes are found by the search. On paper, in PDF and Word files and when copied, a space is one picture, in which what is blurred can't be made sharp again. **In the note itself and in its backups the whole picture is still there**, so a blurred spot can be taken off again; `...` > *Flatten to single image* does away with that in the note, but not in its older versions and backups made before.
- **Stickers.** The smiley at the end of the toolbar, Shift+F6, Insert > Sticker or a right-click in the text opens over 2,000 stickers in 47 topics: engineering, science, medicine, cooking, food, desserts, people, jobs, buildings, cars, maps, navigation, scenery, the ocean, animals, pets, finance, stocks and many more, and words such as *To do*, *Approved* and *Paid*. Type in the search box to find one in all topics (*car*, *bridge*, *happy*); Enter takes the first. Those used last are at the top. Pick one, and every click stamps it, on text, tables, pictures or empty paper, until *Done*, Esc or the right mouse button. A click on a sticker picks it up again: drag it, make it larger or smaller by a corner, turn it by the round grip, or press Delete. The right-click menu flips it, makes it see-through, puts it over or under others and makes another one.
  - A sticker stays with the word or line it was put on, also when the text above it changes. One that is stamped in a picture space belongs to that space. Every step can be undone.
  - About 1,400 of them are Windows' own color symbols, read from the *Segoe UI Emoji* font of the computer; the rest are drawn in the app. What a computer's Windows doesn't have isn't offered there, and a note that has one shows a card with its name instead.
  - Stickers are printed, and they are in PDF, Word and HTML files. Text, Markdown and rich text files are without them.
- **Tables.** The Table menu (also in the right-click menu, and behind the toolbar's table button while the caret is in a table) adds and deletes rows and columns, splits a cell into several and merges selected ones, sets the thickness and color of the lines and which of them show (all, the outline, those of rows or of columns, none), and shades a cell, a row, a column or the whole table. "Cell alignment" (also right at the top of the right-click menu) puts the text of a cell at the left, in the middle or at the right, and at the top, in the middle or at the bottom; it is kept on paper and in PDF, Word, HTML and rich text files. With several cells selected it applies to all of them. **Drag the lines with the mouse** to change sizes: the line between two columns, the right edge for the whole table, the line below a row for its height. With Ctrl held, a column line moves only for the cell beside the mouse; a hint says so when the mouse rests on a line between two cells. A double-click on a line makes the column as wide, or the row as high, as its text; Esc while dragging puts it back. "Column and row sizes" in the Table menu does the same for all columns or rows, or the selected ones. The sizes are kept on paper and in PDF, Word, HTML and rich text files. Tab in the last cell makes a new row. With word wrap off a table is as wide as the window, and the text in its cells wraps.
- **Two notes side by side.** View > Two notes side by side (F4, or the button left of Help) shows a second note, to read one while writing in the other. A right-click on a tab or a note has *Open beside the other note*. The line between them can be dragged.
- **Compare notes.** Tools > Compare notes (Ctrl+Shift+D), or a right-click on a note or a tab, shows two notes line by line beside each other with what is different between them: changed lines with the changed words marked, lines that are only on one side, and lines with the same text that look different. F8 and Shift+F8 go from one difference to the next. "Only differences" leaves the rest out, and capitals, spaces and formatting can be ignored. Two notes selected in the list (Ctrl+click) can be compared from their right-click menu. Instead of a note, a file can be chosen or dropped on either side; it doesn't become a note. What is typed in one of the notes shows up in the comparison at once.
- **Links between notes.** Insert > Link to a note (Ctrl+Shift+K), or `[[` in the text, picks a note to link to. A click on the link goes there, and Ctrl+click opens the note beside this one.
- **Headings.** View > Headings beside the note (Ctrl+F9, or the button at the top right) lists the headings of the note beside it; a click goes to one.
- **Reminders.** The bell above the note (Ctrl+Shift+R) sets a day and time for a note, and a post-it's `...` menu for the post-it. A message comes up at the lower right of the screen when it is due, with *Open the note*, *Later* and *Done*. That also works when the app is closed: a task in Windows' Task Scheduler starts it. Tools > All reminders lists them.
- **Recent notes in the taskbar.** A right-click on the app's icon in the taskbar lists the notes opened last. The pin beside one keeps it there. Notes in a binder with a password are never listed, and Settings > Look switches the list off.
- **Post-its.** The button at the end of the toolbar, F6 or a right-click in the text puts a post-it on the note, to write on at once. It is dragged by its strip or its paper, made larger by its corner, and stays beside the words it was put next to. The upward arrow on it removes the post-it and adds what it says to the top of the note, with an empty line below; Ctrl+Z brings it back. The `...` beside that has six colors and *Throw away*, which doesn't add it. Post-its are saved with the note, found by the search, and printed and saved to files below the text (not into batch files and the like, where they would do harm).
- **Post-its on the desktop.** The other button on a post-it, or dragging it out of the window, puts it on the desktop. It can be written on there, it stays when the window is closed (File > Exit ends everything), and it comes back when you sign in to Windows (Settings > Look switches that off). Its button puts it back on the note.
- **Pages.** Format > Page margins, header and footer sets those and the paper for a note, with a preview; {page}, {pages}, {title} and {date} are filled in. View > Page breaks (Ctrl+Shift+P) shows the text as wide as on paper, with a line where each page ends.
- **Set defaults.** Format > Set defaults gives the font, style, size, color, margins, header and footer of the note you see to all notes of the binder, or of the entire app, new ones included. The window lists every change with its date; a click on one, or on *Original settings*, goes back to it. Words that were made different within a note stay so.
- **Keep on top.** The pin at the top right keeps the window in front of the others.
- **Line numbers and marks.** The rows of a note are numbered on the left, also those of a paragraph that wraps (View > Line numbers, or F8, switches that on and off). A click just right of a number marks that row with a dot, and another click takes the mark away; Ctrl+M does the same for the row being written, and Ctrl+Shift+M goes to the next marked one. Marks are saved with the note and stay with their words. Numbers and marks aren't printed or copied. View > Red dots beside the numbers turns the dots off without the numbers.
- **For Claude.** Answers copied from Claude keep their formatting.
- **A password on a binder.** A right-click on a binder has *Set a password*. Its notes, their older versions, pictures and folder names are then encrypted in the database (AES-256, with a key made from the password), and so are they in new backups; the search, the links and the reminders don't show anything of them while it is locked. It is locked when the app starts, when its window is closed, and after 15 minutes without use (Settings > Passwords). **Nobody can reset the password: without it the notes in that binder are gone.** Backups made before still have the notes as they were. The binder's name isn't encrypted.
- **Files.** Text files, batch files included, can be dropped or pasted in; the app asks whether they go into this tab or their own. **A folder** can be dropped or pasted too: the app counts the text files in it and asks whether they go into the binder that is shown or into a new binder with the folder's name. Each file becomes a note, and subfolders become folders in the list. A note can be saved as text, Markdown, HTML, rich text, a Word document or a PDF (File > Save as PDF, Save as Word document).
- **Settings.** The gear left of the pin, or Tools > Settings (Ctrl+,), has them all on one page, with a search box and a list of the sections.
- **Backups.** Tools > Settings > Backup sets the folder, the days and the time. A backup is a zip with the database and each note as Markdown. It is also made when the app isn't open, by a task in Windows' Task Scheduler. Off until it is switched on.
- **Updates.** Settings > Updates: looking for new versions, installing them by itself, skipping one. A new version also shows at the bottom of the window. The app never restarts for it while you use it, while a binder with a password is open, or when a reminder is due.
- **Logs.** Help > Save logs puts the logs in one file, for reporting a problem. Names, addresses and folders are masked, and what notes say is never in them.

## Report a problem

**Help > Report a problem** opens a [new issue](https://github.com/seenixh/ReadyNotes/issues/new) with the versions of the app and Windows filled in. The file from **Help > Save logs** can be attached; personal details are masked in it. Issues are public, so please leave out what others shouldn't read.

## Building

    powershell -ExecutionPolicy Bypass -File tools\build.ps1

Runs the tests and makes `dist\ReadyNotes-<version>-Setup.exe` and its `.sha256` file. Needs the .NET 10 SDK and Inno Setup 6. The version is in `src\ReadyNotes\ReadyNotes.csproj`. Installed copies update from the newest release here: its tag is `v<version>`, and it has both files.

`ReadyNotes.exe --data-dir <folder>` runs a copy with notes of its own, for trying things out.

## Contributors

Made by [seenixh](https://github.com/seenixh), with [Claude](https://claude.com/claude-code) (Anthropic's AI model, in Claude Code) as co-developer.

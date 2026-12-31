PIT CREW
Compiles your Unreal project by itself whenever its files change.

START
  1. Either run PitCrew-Setup.exe, or put the portable folder anywhere you like,
     including a USB stick. The portable one has nothing to install.
  2. Open it and drop your .uproject file on the window.
  You need Unreal and Visual Studio's C++ tools, the same as for opening the project.

ADD FILES (any of these)
  - Drag a zip, folder or code files onto the window or onto PitCrew.exe
  - Press Browse
  - Copy files in File Explorer, then press Ctrl+V in Pit Crew
  - Save them in a scanned folder (Downloads to begin with; change it with "Folders to scan...")
  - Right-click > Send to > Pit Crew, after ticking that option

WHAT A PROJECT ZIP DOES
  Source is replaced. Plugins in the zip replace their old copies, and other plugins stay.
  Everything else is added or updated. Saved is never touched.
  Files that are the same are skipped, which keeps the compile short.
  The last 10 updates are backed up. "Undo last update" steps back one at a time.

BUILD FOLDERS
  Press Build folders and choose where the newest build and old versions go. After Share game, a copy of the
  game zip lands in the latest folder and the one before it moves to the old versions folder. Nothing is
  deleted, so clear out old versions yourself when they take too much space.

PLUGINS
  Press Plugins. Drop plugin zips on that window to keep them in your library, pick one and press Add to this
  project. Find plugins searches GitHub and shows which Unreal version each one says it is for.
  This works on Unreal projects. A finished, packaged game can't take new plugins.

SHARING A NEW VERSION
  Share game asks for the version number and patch notes first. Press Remove from project in the Plugins window
  to take a plugin out. When there are more than five old builds, Pit Crew asks before deleting the oldest.

TWO PROJECTS
  Press Open second project for a second tab, with its own project and history. Both watch their files.
  Unreal compiles one at a time, so the other waits its turn.

PHONE AND BROKEN UPDATES
  Build phone APK packages for Android into Saved\Phone. Set up Android in Unreal first.
  After a failed compile, Back to last working restores the code and settings from the last good compile.
  Game content is not included, so it isn't changed.

WEB VERSION
  Put your web zip in Downloads (or a scanned folder) with your game's name and "web" in the file name,
  such as QuarterMileLadder-Web.zip. It needs index.html inside. Post to players sends it along.

LM STUDIO
  In LM Studio, load a coding model and start the server (Developer tab). LM Studio... has the settings.
  LM Studio fix: after something fails, press it, then Ask. Read the answer, then Apply fix.
  Fix failed compiles by itself: up to 3 tries. If none works, your files go back as they were.
  Check code I drop in: warns before the files go in. It can be wrong.
  Draft with LM Studio: writes the patch notes when you press Share game.
  Ask about your project: type a question in the LM Studio window.

CLAUDE
  Press Claude..., then Connect. Quit the Claude app completely and open it again.
  Claude can then read and change your code, compile, pack the game, build the APK and post it.
  Pit Crew asks you before anything is posted, unless you tick the box that lets Claude post by itself.
  Changes Claude makes are backed up. Undo last update puts them back.

IF IT DOESN'T COMPILE
  Press Send to Claude. The first time, paste the link to your project's Claude chat.
  Pit Crew opens that chat, pastes the errors and presses Enter for you. Leave Claude in front for a few seconds.
  The errors include a few lines of your code around each problem, and the end of the log.
  To check them before they go, untick "Paste and send to Claude by itself", then press Ctrl+V and Enter.

GOOD TO KNOW
  - Unreal has to be closed while it compiles. Pit Crew waits for that.
  - Closing the window keeps it running by the clock. Right-click its icon to exit.
  - F7 compiles now. Double-click a problem to open its file.

INSTALLED OR PORTABLE
  - Settings, logs and backups are in the Data folder next to PitCrew.exe.
  - To move a portable copy, exit it and move the whole folder. To remove it, delete the folder.
  - To remove an installed copy, use Windows Settings > Apps.
  - "Start with Windows" and "Send to" add an entry on the PC you tick them on.
    Untick them before you delete a portable folder.
  - Each PC you use it on still needs Unreal and Visual Studio's C++ tools.

SHARE GAME
  If your project has a Share Game.bat, the Share game button runs it in its own
  window. Compiling waits until that window closes.

POST TO PLAYERS
  After Share game, this puts the finished game on your players' GitHub page:
  the release, the game's zip and latest.json. It asks before anything goes public,
  and players see nothing until both files are there. The button shows up when the
  project has a page in Updater\Share\repo.txt and a finished game in Saved\Share.
  The first time it asks for a sign-in of its own, which can post to that one page only.
  Press Stop to break off. If the connection breaks, press Post to players again.
  Posting starts by itself when Share game finishes, so there's nothing to drag.

ITCH.IO
  Press itch.io... and paste the address of the game's page. From then on every
  version you post to players goes to itch.io too. If the project has a Web folder
  with an index.html, that goes up as the browser version. Send now sends the
  finished game straight away. It uses itch.io's own upload tool, butler, which
  Pit Crew downloads from itch.io. You sign in on itch.io in your browser.
  On the page's Edit game screen, set the kind of project to HTML and tick "This
  file will be played in the browser" for the web upload. That is needed once.

THE LOG
  Everything Pit Crew does is written to "Give to Claude.txt" in your Documents
  folder. Press "Show log" to find it, and send it to Claude when something is
  wrong. It holds file paths from your PC. Old entries are trimmed.
  Untick "Keep a log for Claude" to turn it off.

PLAY, HISTORY
  Play game runs your project's Play Game.bat. History lists recent compiles and
  added files, and can undo back to any of the last ten updates. A zip that would
  remove more than 5 files asks first.

UPDATES
  Private repository? Press "Sign in to GitHub" at the bottom and follow the
  steps. The sign-in can only read PitCrew and is saved for this PC only.
  Pit Crew checks for a new version when it opens and shows "Update to ..." at the bottom.

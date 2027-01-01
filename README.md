<img src="docs/icon.png" width="96" alt="">

# Geisterhand Ultra

**Give your AI assistant its own hidden Windows screen, and keep your mouse, keyboard and game to yourself.**

[Deutsche Fassung](README.de.md) · [geisterhand.tech](https://geisterhand.tech/) · [Changelog](CHANGELOG.md) · [Security](SECURITY.md)

[![Geisterhand Ultra MCP server – quality and maintenance score on Glama](https://glama.ai/mcp/servers/Boschkoo/geisterhand-ultra/badges/score.svg)](https://glama.ai/mcp/servers/Boschkoo/geisterhand-ultra)

![You play on your screen while the AI fills in a spreadsheet on its hidden screen](docs/demo.gif)

Geisterhand ("ghost hand") gives your AI an invisible Windows desktop of its own. There it opens programs and websites, reads buttons and fields as text, clicks and types. You keep playing or working undisturbed. It works with Claude and other AI apps that support MCP.

Geisterhand Ultra is the successor of the [first Geisterhand](https://github.com/Boschkoo/geisterhand) and starts with version 0.14.0. It is faster, tells the AI after every step exactly what changed, and protects passwords and access keys from the start. It is new and has only been tested on one PC with Windows 11 so far. If something does not work, please [open an issue](https://github.com/Boschkoo/geisterhand-ultra/issues).

## New in 0.15.0

- **Asks you first.** Before the AI sends, deletes, buys or publishes something, a small window opens on your screen. Only your mouse click releases the step. It takes no focus, and without an answer nothing happens.
- **Text recognition.** Windows that cannot be read as text are now read through their picture, with the recognition built into Windows and without anything leaving your PC.
- **Difficult programs.** A partial answer instead of nothing if a program is too slow. Open dialogs are named. Fields without a name can be found by the text next to them, and old drop-down fields can be set.
- **Pasting and dragging.** Long texts go in through the clipboard in one piece, and its content is yours again afterwards. Sliders and splitters can be dragged, inside one window.

## New in 0.14.0

- **Only what changed.** After a step the answer lists the lines in the window that are new, different or gone, with numbers to go on with. The AI does not have to read the window again. `lesen` with `geaendert=true` returns the same on request.
- **Tables as tables.** Large tables appear as a single line when reading. The new tool `tabelle` returns the header row and the rows, in portions if needed.
- **Check the expectation.** With `erwarte="Saved"` a step confirms in the same answer whether the expected text appeared. If not, that is a clear error instead of an assumption.
- **Idle brake.** If exactly the same step does nothing several times in a row, Geisterhand says so and refuses it the fifth time.
- **Hung programs.** If a program does not respond, that is reported at once instead of after a long wait.
- **Faster.** It only waits until the effect is visible. Numbers below.
- **Built-in protection.** Password managers and crypto wallets are blocked from the start, even if your block list is empty.
- **Redaction.** Access keys, private keys and card numbers are replaced by a notice in everything the AI reads.
- **More reach.** Scrolling works without a number, several times, and with the mouse wheel where a program has no scroll function of its own. A key can be held down.

### Measured

Same PC, same test window, 15 runs each, median in milliseconds. The new time already includes the report of what changed.

| Step | 0.13.6 | 0.14.0 |
|---|---:|---:|
| Press a button, target by number | 802 | 591 |
| Press a button, target by name | 1177 | 973 |
| Set the text of a field | 1256 | 1046 |
| Read a menu | 661 | 480 |
| Five steps as one `folge` | 5921 | 3204 |
| Web page: tick a check box | 483 | 261 |
| Web page: fill in a field | 1138 | 712 |

The classic test window takes about 0.4 seconds per read, hence the high numbers in the first rows.

To measure it yourself: `tests\messen.ps1`.

## Download

[**Download geisterhand.exe**](https://github.com/Boschkoo/geisterhand-ultra/releases/latest/download/geisterhand.exe) (about 70 MB). Put it in a folder of your choice and start it. It includes .NET, so there is nothing to install. The file is not signed, so Windows may warn you the first time you start it. The checksum is next to it in `SHA256.txt`.

## What it does

- **Hidden screen.** A separate Windows desktop with its own Edge profile. Nothing there can pop up in front of you.
- **Step in yourself.** Show the hidden screen full size on one of your monitors and use it with your own mouse and keyboard. F11 leaves it.
- **A screen of its own, if you like.** On first start you choose which of your monitors belongs to Geisterhand. It either shows the hidden screen there or works there in the open. One monitor is enough; the hidden screen is virtual.
- **Windows as text.** Reads buttons, fields, lists and tables through Windows UI Automation, so screenshots are rarely needed.
- **Tells the AI what happened.** After a step it reports new or closed windows, changed titles and the changed lines in the window. Errors say whether the step may have arrived.
- **Full-screen guard.** While you are in a game, film or presentation, your own desktop is only looked at. Nothing is opened, clicked, typed or scrolled there, because any program could bring itself to the front. Work on web pages continues on the hidden screen, including file uploads, and you can watch it on a second monitor. Other programs wait, because they can make Windows open something, and that would appear on your desktop.
- **Question before sensitive steps.** Sending, deleting, buying, publishing and transferring need your click. You can allow everything for 15 minutes, or do without the question with "Always allow on this computer". The switch in the Geisterhand window brings it back.
- **Stop switch.** `Ctrl + Alt + Pause` stops the assistant at once (while the Geisterhand window is running).
- **Cancel works.** If you cancel in your AI app, Geisterhand stops waiting and skips the remaining steps. A single click that is already on its way still goes through.
- **Block list and built-in protection.** Programs the assistant may not read, operate or capture. Your list is empty by default; password managers and crypto wallets are blocked anyway.
- **History.** Every step is listed with time, program and the element it operated. Typed text is logged only as a length, what was read only as a count.

## Please read before using it

Geisterhand gives an AI wide access to your PC. It can reach every window you can, except the blocked ones. More in [SECURITY.md](SECURITY.md).

- Password fields are neither read nor filled in by the assistant. You sign in yourself.
- The block list and the built-in protection match program names and window titles. They protect against accidents. **They are not a sandbox**: an assistant that can also start programs or run commands has other ways in.
- The question goes by the label of a button or menu item. A button that is only a picture or says "OK" is not covered, nor is Enter in a chat field. If you are not at the PC, such steps are left undone; for unattended work you have to switch the question off beforehand.
- Redaction recognises known forms of access keys and valid card numbers, also when an expiry date or a security code follows. It does not recognise a password that is written as ordinary text in a document. It does not apply to pictures (`bild`). It keeps such data from reaching the AI in passing; it does not stop an AI that is determined to get it.
- After you sign in to a website on the hidden screen, the assistant can use that session too.
- Windows security prompts (administrator rights, sign-in) can never be answered by the assistant.
- **Admin mode** is off by default and ends after an hour or as soon as Geisterhand is closed. While it is on, any program running under your account could use Geisterhand to reach administrator windows. Command lines and the registry editor stay blocked there. Switch it on only for as long as you need it.
- History and error reports stay on your PC in `%LOCALAPPDATA%\Geisterhand`. Nothing is sent anywhere: the program contains no network code. It already asks whether it may send error reports in a later version; so far nothing is sent, even if you agree.

## Build

You need Windows 10 or 11 (64 bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download). There are no other dependencies. Geisterhand itself uses about 100 MB of memory (measured on one PC with Windows 11); the programs it opens come on top. Windows 10 has not been tested yet.

```
dotnet publish src\Geisterhand.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o programm
```

`.\bauen.ps1` builds, checks the new file with the test series and puts it in `bau\<version>`. With `-Paket` it also makes the files for a release: the exe with .NET included, the bundle for Claude Desktop (`.mcpb`) and the checksums. On GitHub the release is built automatically as soon as a tag like `v0.14.0` is pushed (`.github/workflows/release.yml`).

On Linux the MCP server starts, but only so that directories can list its tools (that is what `tests/linux.runtimeconfig.json` is for). It cannot run any of them there; every call answers that Windows is needed.

## Test

`tests\reihe.ps1` operates two test windows of its own and two test pages on the hidden screen and checks every tool, the change reports, redaction, the built-in protection, the question, text recognition and the behaviour on errors: 248 checks in about seven minutes. `tests\vollbild.ps1` checks on a real screen that no step takes you out of a full-screen program. The hidden screen has to be empty for it.

```
powershell -ExecutionPolicy Bypass -File tests\reihe.ps1 -exe C:\path\to\geisterhand.exe -version 0.15.0
```

Redaction also has a test of its own that needs no window and runs with every build (56 cases):

```
dotnet run --project tests\schwarz
```

## Connect it to your AI

Claude Code:

```
claude mcp add --scope user geisterhand -- "C:\path\to\geisterhand.exe" mcp
```

Claude Desktop: add this with your own path to `%APPDATA%\Claude\claude_desktop_config.json`. Then quit the app completely and start it again.

```json
{
  "mcpServers": {
    "geisterhand": {
      "command": "C:\\path\\to\\geisterhand.exe",
      "args": ["mcp"]
    }
  }
}
```

Grok CLI, Codex CLI, Gemini CLI, Cursor and VS Code: see [docs/ANBINDUNG.md](docs/ANBINDUNG.md). It also says which steps have been checked. The assistant has to run on your PC; a chat that only runs on a website cannot reach Geisterhand.

## Plugin for Claude Code

The [Geisterhand plugin](https://github.com/Boschkoo/geisterhand-plugin) sets up the connection and the skill in one go. Put `geisterhand.exe` somewhere first, then enter in Claude Code:

```
/plugin marketplace add Boschkoo/geisterhand-plugin
/plugin install geisterhand@boschkoo
```

Claude Code asks where `geisterhand.exe` is.

## Skill for Claude Code

`skills/geisterhand` is a short guide that tells Claude when and how to use Geisterhand. Copy the folder to `%USERPROFILE%\.claude\skills\geisterhand`, or into a project as `.claude\skills\geisterhand`. The MCP connection from above has to be set up as well.

## Commands

- `geisterhand.exe` opens the window with stop switch, live picture, history and block list
- `geisterhand.exe vollbild` shows the hidden screen full size
- `geisterhand.exe mcp` starts the MCP server (`mcp --sprache en` or `de` sets the language of the tool descriptions)
- `geisterhand.exe hilfe` lists all tools

## Known limits

- Games and programs that only react to the real mouse cannot be operated.
- Dragging works only inside one window, not between two programs. Moving files or cards by drag and drop does not work.
- Text recognition needs a Windows language pack with text recognition and can get single characters wrong.
- Programs running as administrator can only be reached if you switch on admin mode.
- The report of what changed is available for windows that can be read in less than 0.8 seconds. For very large windows it stays with new windows and titles.

## Videos

Of the original Geisterhand: [30 seconds](https://github.com/Boschkoo/geisterhand/raw/main/video/geisterhand-short.mp4) · [full version, 98 seconds](https://github.com/Boschkoo/geisterhand/raw/main/video/geisterhand.mp4)

## Where the ideas come from

Geisterhand Ultra learned from 25 open projects for computer control. It took ideas, not source code: everything is written anew to fit the hidden screen. Thanks to everyone who shows their work in the open.

- **Reporting what changed and checking that a step worked:** [trycua/cua](https://github.com/trycua/cua), [vercel-labs/agent-desktop](https://github.com/vercel-labs/agent-desktop), [NVIDIA/NOCA](https://github.com/NVIDIA/NOCA), [mediar-ai/terminator](https://github.com/mediar-ai/terminator), [microsoft/playwright-mcp](https://github.com/microsoft/playwright-mcp), [sbroenne/mcp-windows](https://github.com/sbroenne/mcp-windows), [browser-use/browser-use](https://github.com/browser-use/browser-use)
- **Not running in circles:** [saadkamal/opensky](https://github.com/saadkamal/opensky), [lymvista/DeskDive](https://github.com/lymvista/DeskDive)
- **Tables, long lists and programs that hang:** [FlaUI/FlaUI](https://github.com/FlaUI/FlaUI), [CursorTouch/Windows-MCP](https://github.com/CursorTouch/Windows-MCP)
- **Mouse wheel and keys without the real mouse:** [AutoHotkey/AutoHotkey](https://github.com/AutoHotkey/AutoHotkey), [walidboulanouar/freefall](https://github.com/walidboulanouar/freefall)
- **Blocking password managers, blacking out secrets:** [walidboulanouar/freefall](https://github.com/walidboulanouar/freefall), [screenpipe/screenpipe](https://github.com/screenpipe/screenpipe)
- **Asking the user first, text recognition and older programs, plus ideas noted for later (Excel and Word directly, remembered sequences):** [wonderwhy-er/DesktopCommanderMCP](https://github.com/wonderwhy-er/DesktopCommanderMCP), [bytebot-ai/bytebot](https://github.com/bytebot-ai/bytebot), [simular-ai/Agent-S](https://github.com/simular-ai/Agent-S), [microsoft/OmniParser](https://github.com/microsoft/OmniParser), [pywinauto/pywinauto](https://github.com/pywinauto/pywinauto), [microsoft/UFO](https://github.com/microsoft/UFO), [browserbase/stagehand](https://github.com/browserbase/stagehand), [jamesstringer90/appsandbox](https://github.com/jamesstringer90/appsandbox), [bytedance/UI-TARS-desktop](https://github.com/bytedance/UI-TARS-desktop), [anthropics/claude-quickstarts](https://github.com/anthropics/claude-quickstarts), [ChromeDevTools/chrome-devtools-mcp](https://github.com/ChromeDevTools/chrome-devtools-mcp)

## License

By [Boschkoo](https://github.com/Boschkoo). [MIT license](LICENSE): you may use, change and pass it on as long as the copyright notice stays.

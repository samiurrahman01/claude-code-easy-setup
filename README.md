# Easy Setup for Claude Code

A one-click Windows setup that gets someone who has never coded working with
[Claude Code](https://code.claude.com/docs) on their own files. It installs everything
and creates a simple **Input → Claude → Output** workspace. Claude keeps its memory in that
workspace, so each new chat continues where the last one stopped.

> Unofficial community project. Not affiliated with or endorsed by Anthropic.
> "Claude" and "Claude Code" are trademarks of Anthropic.

![The setup window](guide/img/setup_done.png)

## What it does

1. Installs **Visual Studio Code** (user install, no admin rights needed).
2. Installs **Git for Windows** (portable, in the user profile). Claude Code uses its Bash shell.
3. Installs the **Claude Code extension** for VS Code.
4. Creates a **Claude Workspace** folder on the Desktop:

   ```
   Claude Workspace/
   ├── Input/                files you give Claude (Claude never changes them)
   ├── Output/               everything Claude makes for you
   ├── Claude Tools/         Claude's memory between chats
   │   ├── MEMORY.md         preferences, projects, tools, last session
   │   ├── projects/         one note per project
   │   └── scripts/          reusable tools Claude writes
   ├── CLAUDE.md             rules Claude reads automatically in every chat
   ├── Starter Prompt.txt    paste in the very first chat
   └── Continue Prompt.txt   paste at the start of every chat after that
   ```

5. Adds a **Start Claude Workspace** shortcut to the Desktop. It opens VS Code in that folder.

The setup window lets the user choose where the workspace goes (default: Desktop) and where the
apps are installed (default: `%LOCALAPPDATA%\Programs`). The choices are remembered for the next run.
Anything already installed is skipped. Running the setup again is safe: it never touches
`Input`, `Output` or Claude's memory.

## Requirements

- Windows 10 or 11 (64-bit)
- Internet connection (about 350 MB is downloaded)
- A **paid Claude plan** (Pro or Max), or an Anthropic Console account with prepaid API credits
  (pay per use). Claude Code, including the VS Code extension, does not work with the free plan.

## How to use

1. Download `Easy-Setup-for-Claude-Code.exe` and `Guide.pdf` from the
   [Releases](../../releases) page.
2. Run the exe. The program is not code-signed, so Windows SmartScreen may warn you:
   click **More info → Run anyway**.
3. Click **Start Setup**, wait until every line is green, then click **Open Claude Workspace**.
4. In VS Code, click the Claude icon and sign in with your Claude account.
5. First chat: paste **Starter Prompt.txt**. Every chat after that: paste **Continue Prompt.txt**.
   Claude reads its memory, sums up your recent projects, and asks whether to continue one of them
   or start something new.

`Guide.pdf` explains each step with pictures, for complete beginners.

## How the memory works

Claude Code starts every chat fresh. `CLAUDE.md` (loaded automatically) and the two prompts tell
Claude to:

- read `Claude Tools/MEMORY.md` at the start of every chat;
- update it, plus a note per project, right after each finished task (the user may close the
  chat at any time);
- save reusable commands and templates as scripts in `Claude Tools/scripts` and reuse them;
- record the user's preferences and apply them by default.

Everything is in plain Markdown inside the workspace. The user can read it, back it up, or copy it to
another PC.

## Privacy and safety

- The setup collects and sends **no data**. It only downloads from the official sources:
  `update.code.visualstudio.com` (VS Code), `github.com/git-for-windows` (Git) and the VS Code
  Marketplace (the Claude Code extension).
- Everything is installed per-user (by default in `%LOCALAPPDATA%\Programs`), without admin rights.
- The chosen folders are saved in the registry under `HKCU\Software\ClaudeCodeEasySetup`.
- It changes the user environment in two ways: Git's `cmd` folder is added to the user `PATH`, and
  `CLAUDE_CODE_GIT_BASH_PATH` is set. Both are needed only if Git was not installed before.
- The workspace's `.claude/settings.json` blocks Claude from editing anything in `Input` and
  auto-accepts file edits inside the workspace. Claude still asks before running other commands.
- A log of each run is written to `%TEMP%\ClaudeCodeEasySetup\setup-log.txt`.

## Uninstall

- VS Code: *Settings → Apps → Microsoft Visual Studio Code → Uninstall*.
- Git (if the setup installed it): delete the `Git` folder in the apps folder you chose, remove its `cmd`
  folder from the user `PATH`, and remove the `CLAUDE_CODE_GIT_BASH_PATH` user variable.
- The remembered folder choices: delete the registry key `HKCU\Software\ClaudeCodeEasySetup`.
- Delete the `Claude Workspace` folder and the `Start Claude Workspace` shortcut if no longer needed.

## Build from source

Nothing to install: the program builds with the C# compiler that ships with Windows (.NET Framework 4.x).

```bat
installer\build.bat                                         :: -> dist\Easy Setup for Claude Code.exe
powershell -ExecutionPolicy Bypass -File guide\build_guide.ps1   :: -> dist\Guide.pdf (needs Microsoft Edge)
```

The workspace files in `workspace/` are embedded into the exe at build time. Edit them there and rebuild.

Test switches (for development):

| Switch | Effect |
|---|---|
| `--workspace <dir>` | create the workspace here instead of the Desktop |
| `--tools-dir <dir>` | install Git here instead of `%LOCALAPPDATA%\Programs` |
| `--force-tools` | reinstall Git even if it is found |
| `--no-env` | do not change `PATH` or environment variables |
| `--no-shortcut` / `--no-launch` | skip the shortcut / do not open VS Code at the end |
| `--skip-vscode` | never install VS Code or the extension |
| `--auto` (`--stay`) | start at once and close at the end (or stay open); exit code 0 = success |

## Repository layout

```
installer/   Setup.cs (the whole program), app.manifest, app.ico, build.bat
workspace/   CLAUDE.md, Starter Prompt.txt, Continue Prompt.txt, MEMORY.md (copied into the workspace)
guide/       guide.html + img/ -> Guide.pdf via build_guide.ps1
dist/        build output (not committed; publish it under Releases)
```

## License

[MIT](LICENSE). You may use, change and share this project freely, including in commercial
work, as long as you keep the license notice. It comes with no warranty.

This license covers only this project's own files. VS Code, Git for Windows and the Claude Code
extension are downloaded from their official sources and stay under their own licenses and terms.

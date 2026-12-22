// Easy Setup for Claude Code - one-click setup for Windows 10/11, for people who have never coded.
// Installs VS Code, Git (portable) and the Claude Code extension, then creates the
// "Claude Workspace" folder on the Desktop (Input / Output / Claude Tools = Claude's memory) and a
// "Start Claude Workspace" shortcut. Running it again never touches Input, Output or the memory.
// Not affiliated with or endorsed by Anthropic.
// Nothing needs administrator rights: everything goes into the user's own profile.
//
// Build: build.bat (uses the C# compiler that ships with Windows, .NET Framework 4.x, C# 5).
//
// Test switches (not needed by the user):
//   --workspace <dir>  create the Input/Output folder here instead of the Desktop
//   --tools-dir <dir>  install Git here instead of %LOCALAPPDATA%\Programs
//   --force-tools      reinstall Git even if they are already found
//   --no-env           do not change the user's PATH / environment variables
//   --no-shortcut      do not create the desktop shortcut
//   --no-launch        do not open VS Code at the end
//   --skip-vscode      never install VS Code or the extension (only report what is there)
//   --auto             start at once and close when finished (exit code 0 = success)
//   --stay             with --auto: keep the window open at the end

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Easy Setup for Claude Code")]
[assembly: AssemblyProduct("Easy Setup for Claude Code")]
[assembly: AssemblyDescription("Installs VS Code, Git and the Claude Code extension and creates a ready-to-use workspace")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ClaudeEasySetup
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Options o = Options.Parse(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SetupForm f = new SetupForm(o);
            Application.Run(f);
            return f.ExitCode;
        }
    }

    class Options
    {
        public string Workspace;
        public string ToolsDir;
        public bool ForceTools, NoEnv, NoShortcut, NoLaunch, SkipVSCode, Auto, Stay;

        public static Options Parse(string[] a)
        {
            Options o = new Options();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant();
                if (s == "--workspace" && i + 1 < a.Length) o.Workspace = a[++i];
                else if (s == "--tools-dir" && i + 1 < a.Length) o.ToolsDir = a[++i];
                else if (s == "--force-tools") o.ForceTools = true;
                else if (s == "--no-env") o.NoEnv = true;
                else if (s == "--no-shortcut") o.NoShortcut = true;
                else if (s == "--no-launch") o.NoLaunch = true;
                else if (s == "--skip-vscode") o.SkipVSCode = true;
                else if (s == "--auto") o.Auto = true;
                else if (s == "--stay") o.Stay = true;
            }
            return o;
        }
    }

    enum StepState { Pending, Running, Done, AlreadyThere, Warning, Failed }

    class SetupForm : Form
    {
        const string ExtensionId = "anthropic.claude-code";
        const string WorkspaceName = "Claude Workspace";
        const string ShortcutName = "Start Claude Workspace.lnk";
        const string UA = "ClaudeCodeEasySetup/1.0";

        static readonly Color Ink = Color.FromArgb(31, 41, 55);
        static readonly Color Accent = Color.FromArgb(217, 119, 87);
        static readonly Color Green = Color.FromArgb(22, 135, 75);
        static readonly Color Red = Color.FromArgb(200, 40, 40);
        static readonly Color Amber = Color.FromArgb(196, 120, 0);
        static readonly Color Grey = Color.FromArgb(150, 150, 150);
        static readonly Color Blue = Color.FromArgb(37, 99, 235);

        const int H = 716;   // window client height
        const string RegKey = @"Software\ClaudeCodeEasySetup";   // remembers the chosen folders

        readonly Options opt;
        public int ExitCode = 1;

        string[] stepNames = new string[] {
            "Check the internet connection",
            "Install Visual Studio Code (the app Claude lives in)",
            "Install Git (a helper Claude uses)",
            "Add the Claude extension to VS Code",
            "Create your Input, Output and Claude Tools folders",
            "Put a \"Start Claude Workspace\" shortcut on the Desktop"
        };
        Label[] stepIcon, stepText, stepNote;
        ProgressBar bar;
        Label status;
        TextBox logBox;
        Button mainButton, closeButton, wsButton, appsButton;
        TextBox wsBox, appsBox;
        Thread worker;
        bool running, finished, success;

        string tempDir, logPath, toolsDir, workspace;
        string codeExe, bashExe;

        public SetupForm(Options o)
        {
            opt = o;
            Text = "Easy Setup for Claude Code";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(700, H);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Panel header = new Panel();
            header.Dock = DockStyle.Top; header.Height = 92; header.BackColor = Ink;
            Controls.Add(header);
            Panel stripe = new Panel();
            stripe.Bounds = new Rectangle(0, 88, 700, 4); stripe.BackColor = Accent;
            header.Controls.Add(stripe);
            Label title = new Label();
            title.Text = "Easy Setup for Claude Code";
            title.Font = new Font("Segoe UI Semibold", 18f);
            title.ForeColor = Color.White; title.AutoSize = true; title.Location = new Point(24, 14);
            header.Controls.Add(title);
            Label sub = new Label();
            sub.Text = "This sets up everything you need. Click \"Start Setup\", then wait until every line is green.";
            sub.ForeColor = Color.FromArgb(220, 225, 232); sub.AutoSize = true; sub.Location = new Point(27, 56);
            header.Controls.Add(sub);


            tempDir = Path.Combine(Path.GetTempPath(), "ClaudeCodeEasySetup");
            Directory.CreateDirectory(tempDir);
            logPath = Path.Combine(tempDir, "setup-log.txt");
            string savedWs = null, savedApps = null;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                    if (k != null) { savedWs = k.GetValue("WorkspaceDir") as string; savedApps = k.GetValue("AppsDir") as string; }
            }
            catch { }
            toolsDir = opt.ToolsDir ?? savedApps ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            workspace = opt.Workspace ?? savedWs ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), WorkspaceName);

            // where things go: defaults work for everyone, "Change..." for people who want another place
            AddPathRow(106, "Work folder:", out wsBox, out wsButton, ChooseWorkspace);
            AddPathRow(140, "Install apps in:", out appsBox, out appsButton, ChooseApps);
            wsBox.Text = workspace; appsBox.Text = toolsDir;
            Label hint = new Label();
            hint.Text = "Not sure? Leave these as they are, or click \"Change...\" to pick another place.";
            hint.ForeColor = Grey; hint.Bounds = new Rectangle(150, 170, 526, 20);
            Controls.Add(hint);
            Panel line = new Panel();
            line.BackColor = Color.FromArgb(229, 231, 235); line.Bounds = new Rectangle(24, 196, 652, 1);
            Controls.Add(line);

            int n = stepNames.Length;
            stepIcon = new Label[n]; stepText = new Label[n]; stepNote = new Label[n];
            int y = 210;
            for (int i = 0; i < n; i++)
            {
                stepIcon[i] = new Label();
                stepIcon[i].Font = new Font("Segoe UI Symbol", 12f, FontStyle.Bold);
                stepIcon[i].Bounds = new Rectangle(24, y - 3, 30, 28);
                stepIcon[i].TextAlign = ContentAlignment.MiddleCenter;
                Controls.Add(stepIcon[i]);
                stepText[i] = new Label();
                stepText[i].Text = stepNames[i];
                stepText[i].Font = new Font("Segoe UI", 10.5f);
                stepText[i].Bounds = new Rectangle(58, y, 400, 24);
                Controls.Add(stepText[i]);
                stepNote[i] = new Label();
                stepNote[i].ForeColor = Grey;
                stepNote[i].Bounds = new Rectangle(460, y + 2, 220, 22);
                stepNote[i].TextAlign = ContentAlignment.TopRight;
                Controls.Add(stepNote[i]);
                SetStepUI(i, StepState.Pending, "");
                y += 34;
            }

            bar = new ProgressBar();
            bar.Bounds = new Rectangle(24, y + 10, 652, 20);
            bar.Style = ProgressBarStyle.Continuous;
            Controls.Add(bar);
            status = new Label();
            status.Bounds = new Rectangle(24, y + 36, 652, 22);
            status.Text = "Ready. This takes about 5 to 20 minutes, depending on your internet speed.";
            Controls.Add(status);

            logBox = new TextBox();
            logBox.Multiline = true; logBox.ReadOnly = true; logBox.ScrollBars = ScrollBars.Vertical;
            logBox.Font = new Font("Consolas", 8.5f);
            logBox.BackColor = Color.FromArgb(246, 247, 249);
            logBox.Bounds = new Rectangle(24, y + 64, 652, H - (y + 64) - 64);
            Controls.Add(logBox);

            mainButton = new Button();
            mainButton.Text = "Start Setup";
            mainButton.Font = new Font("Segoe UI Semibold", 11f);
            mainButton.Bounds = new Rectangle(386, H - 52, 210, 38);
            mainButton.BackColor = Accent; mainButton.ForeColor = Color.White;
            mainButton.FlatStyle = FlatStyle.Flat; mainButton.FlatAppearance.BorderSize = 0;
            mainButton.Click += OnMainButton;
            Controls.Add(mainButton);
            closeButton = new Button();
            closeButton.Text = "Close";
            closeButton.Bounds = new Rectangle(606, H - 52, 70, 38);
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);
            AcceptButton = mainButton;
            ActiveControl = mainButton;   // no text box starts selected


            if (opt.Auto) Shown += delegate { StartSetup(); };
        }

        // ---------------------------------------------------------------- UI helpers

        void AddPathRow(int y, string label, out TextBox box, out Button btn, EventHandler onClick)
        {
            Label l = new Label();
            l.Text = label; l.Bounds = new Rectangle(24, y + 4, 124, 22);
            Controls.Add(l);
            box = new TextBox();
            box.ReadOnly = true; box.TabStop = false; box.BackColor = Color.White; box.Bounds = new Rectangle(150, y + 1, 420, 24);
            Controls.Add(box);
            btn = new Button();
            btn.Text = "Change..."; btn.Bounds = new Rectangle(580, y, 96, 28);
            btn.Click += onClick;
            Controls.Add(btn);
        }

        void ChooseWorkspace(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Choose where to put the \"" + WorkspaceName + "\" folder (Input, Output and Claude Tools go inside it).";
                d.SelectedPath = Path.GetDirectoryName(workspace) ?? "";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string p = d.SelectedPath;
                workspace = string.Equals(Path.GetFileName(p.TrimEnd('\\')), WorkspaceName, StringComparison.OrdinalIgnoreCase)
                    ? p : Path.Combine(p, WorkspaceName);
                wsBox.Text = workspace;
            }
        }

        void ChooseApps(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Choose where to install the apps (VS Code and Git). A folder in your user folder or on another drive works best.";
                d.SelectedPath = toolsDir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                toolsDir = d.SelectedPath;
                appsBox.Text = toolsDir;
            }
        }

        static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string t = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(t, "x");
                File.Delete(t);
                return true;
            }
            catch { return false; }
        }

        void Ui(MethodInvoker m)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(m); } catch { } } else m();
        }

        void SetStepUI(int i, StepState s, string note)
        {
            string ic = "\u25CB"; Color c = Grey; Color tc = Ink;
            switch (s)
            {
                case StepState.Running: ic = "\u25B6"; c = Blue; break;
                case StepState.Done: ic = "\u2714"; c = Green; break;
                case StepState.AlreadyThere: ic = "\u2714"; c = Green; break;
                case StepState.Warning: ic = "!"; c = Amber; break;
                case StepState.Failed: ic = "\u2716"; c = Red; break;
                default: tc = Color.FromArgb(90, 90, 90); break;
            }
            stepIcon[i].Text = ic; stepIcon[i].ForeColor = c;
            stepText[i].ForeColor = tc;
            stepText[i].Font = new Font("Segoe UI", 10.5f, s == StepState.Running ? FontStyle.Bold : FontStyle.Regular);
            stepNote[i].Text = note;
            stepNote[i].ForeColor = s == StepState.Failed ? Red : (s == StepState.Warning ? Amber : Grey);
        }

        void Step(int i, StepState s, string note) { Ui(delegate { SetStepUI(i, s, note); }); }

        void Status(string text) { Ui(delegate { status.Text = text; }); }

        void Busy() { Ui(delegate { bar.Style = ProgressBarStyle.Marquee; bar.MarqueeAnimationSpeed = 30; }); }

        void Percent(int p)
        {
            Ui(delegate {
                if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
                bar.Value = Math.Max(0, Math.Min(100, p));
            });
        }

        void Log(string line)
        {
            string l = DateTime.Now.ToString("HH:mm:ss") + "  " + line;
            try { File.AppendAllText(logPath, l + Environment.NewLine); } catch { }
            Ui(delegate { logBox.AppendText(l + Environment.NewLine); });
        }

        // ---------------------------------------------------------------- buttons

        void OnMainButton(object sender, EventArgs e)
        {
            if (!running && !finished) { StartSetup(); return; }
            if (finished && success) { LaunchEditor(); Close(); return; }
            if (finished && !success)
            {
                for (int i = 0; i < stepNames.Length; i++) SetStepUI(i, StepState.Pending, "");
                StartSetup();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (running && !opt.Auto)
            {
                DialogResult r = MessageBox.Show(this,
                    "Setup is still working. If you close now, some things will not be installed.\n\nClose anyway?",
                    "Setup is still running", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) { e.Cancel = true; return; }
                Environment.Exit(1);
            }
            base.OnFormClosing(e);
        }

        void StartSetup()
        {
            foreach (string dir in new string[] { workspace, toolsDir })
            {
                if (!CanWrite(dir))
                {
                    MessageBox.Show(this, "Setup cannot write to this folder:\n\n" + dir +
                        "\n\nPlease click \"Change...\" and choose a folder inside your user folder or on another drive (not C:\\Program Files).",
                        "Choose another folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            if (!opt.NoEnv)
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey))
                    {
                        if (opt.Workspace == null) k.SetValue("WorkspaceDir", workspace);
                        if (opt.ToolsDir == null) k.SetValue("AppsDir", toolsDir);
                    }
                }
                catch { }
            }
            wsButton.Enabled = false; appsButton.Enabled = false;
            running = true; finished = false; success = false;
            mainButton.Enabled = false; mainButton.Text = "Working...";
            worker = new Thread(Work);
            worker.IsBackground = true;
            worker.Start();
        }

        // ---------------------------------------------------------------- the work

        void Work()
        {
            bool critical = false;   // a failure that stops the workspace from working
            bool problems = false;   // a failure Claude can live with
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768; // TLS 1.2 | 1.1
            }
            catch { }
            Log("Setup started. Windows " + Environment.OSVersion.Version + ", user folder " + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            Log("Workspace folder: " + workspace);
            Log("Apps folder: " + toolsDir);

            // 0 internet
            Step(0, StepState.Running, "checking...");
            Status("Checking the internet connection...");
            Busy();
            if (CheckInternet()) Step(0, StepState.Done, "online");
            else
            {
                Step(0, StepState.Failed, "no internet");
                Log("No internet connection found. Connect to Wi-Fi or a cable and click \"Try Again\".");
                Finish(false, "No internet connection. Connect to the internet, then click \"Try Again\".");
                return;
            }

            // 1 VS Code
            Run(1, ref critical, StepVSCode);
            // 2 Git (optional for Claude Code - a warning only)
            bool dummy = false;
            if (!Run(2, ref dummy, StepGit)) problems = true;
            // 3 extension
            if (codeExe == null && !opt.SkipVSCode) { Step(3, StepState.Failed, "needs VS Code"); critical = true; }
            else Run(3, ref critical, StepExtension);
            // 4 folders
            Run(4, ref critical, StepWorkspace);
            // 5 shortcut
            if (!Run(5, ref dummy, StepShortcut)) problems = true;

            if (!opt.NoEnv) BroadcastEnvironmentChange();

            if (critical)
                Finish(false, "Some important steps failed (red). Check your internet and click \"Try Again\".");
            else if (problems)
                Finish(true, "Setup finished, but with a small problem (orange). You can still start. Click \"Open Claude Workspace\".");
            else
                Finish(true, "All done! Click \"Open Claude Workspace\", then follow the guide to sign in to Claude.");
        }

        delegate StepState StepFunc(out string note);

        bool Run(int i, ref bool critical, StepFunc f)
        {
            Step(i, StepState.Running, "working...");
            Percent(0);
            string note;
            StepState s;
            try { s = f(out note); }
            catch (Exception ex)
            {
                Log("ERROR in \"" + stepNames[i] + "\": " + ex.Message);
                s = StepState.Failed; note = "failed (see details)";
            }
            Step(i, s, note);
            if (s == StepState.Failed)
            {
                // VS Code, the extension and the folders are needed; Git and the shortcut are not.
                if (i == 1 || i == 3 || i == 4) critical = true;
                return false;
            }
            return s != StepState.Warning;
        }

        void Finish(bool ok, string message)
        {
            running = false; finished = true; success = ok;
            ExitCode = ok ? 0 : 1;
            Log(ok ? "Setup finished." : "Setup did not finish. Log file: " + logPath);
            Ui(delegate {
                bar.Style = ProgressBarStyle.Continuous; bar.Value = ok ? 100 : 0;
                status.Text = message;
                status.ForeColor = ok ? Green : Red;
                mainButton.Enabled = true;
                wsButton.Enabled = !ok; appsButton.Enabled = !ok;
                mainButton.Text = ok ? "Open Claude Workspace" : "Try Again";
                if (opt.Auto && !opt.Stay) Close();
            });
        }

        // ---------------------------------------------------------------- steps

        bool CheckInternet()
        {
            string[] urls = { "https://update.code.visualstudio.com/api/update/win32-x64-user/stable/latest", "https://api.github.com/" };
            foreach (string u in urls)
            {
                try
                {
                    HttpWebRequest r = (HttpWebRequest)WebRequest.Create(u);
                    r.UserAgent = UA; r.Timeout = 15000;
                    using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse()) { Log("Internet OK (" + (int)resp.StatusCode + " from " + new Uri(u).Host + ")"); return true; }
                }
                catch (WebException ex)
                {
                    if (ex.Response != null) { Log("Internet OK (server answered " + new Uri(u).Host + ")"); return true; }
                    Log("Could not reach " + new Uri(u).Host + ": " + ex.Message);
                }
                catch (Exception ex) { Log("Could not reach " + u + ": " + ex.Message); }
            }
            return false;
        }

        StepState StepVSCode(out string note)
        {
            codeExe = FindVSCode();
            if (codeExe != null) { Log("VS Code is already installed: " + codeExe); note = "already installed"; return StepState.AlreadyThere; }
            if (opt.SkipVSCode) { Log("VS Code not found (--skip-vscode, not installing)."); note = "skipped (test)"; return StepState.Warning; }

            string setup = Path.Combine(tempDir, "VSCodeUserSetup-x64.exe");
            Status("Downloading Visual Studio Code...");
            Download("https://update.code.visualstudio.com/latest/win32-x64-user/stable", setup, "Visual Studio Code", 50L * 1024 * 1024);
            Status("Installing Visual Studio Code (about 1-2 minutes)...");
            Busy();
            int rc = RunProcess(setup, "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /MERGETASKS=!runcode,addcontextmenufiles,addcontextmenufolders,associatewithfiles,addtopath /DIR=\"" + Path.Combine(toolsDir, "Microsoft VS Code") + "\"", 900000, false);
            Log("VS Code installer finished with code " + rc);
            codeExe = FindVSCode();
            if (codeExe == null) throw new Exception("VS Code was not found after installing (installer code " + rc + ").");
            Log("VS Code installed: " + codeExe);
            TryDelete(setup);
            note = "installed";
            return StepState.Done;
        }

        StepState StepGit(out string note)
        {
            bashExe = opt.ForceTools ? null : FindGitBash();
            if (bashExe != null)
            {
                Log("Git is already installed: " + bashExe);
                SetClaudeGitBash();
                note = "already installed"; return StepState.AlreadyThere;
            }

            string url = null;
            try
            {
                string json = DownloadString("https://api.github.com/repos/git-for-windows/git/releases/latest");
                Match m = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*/PortableGit-[^\"]*-64-bit\\.7z\\.exe)\"");
                if (m.Success) url = m.Groups[1].Value;
            }
            catch (Exception ex) { Log("Could not ask GitHub for the newest Git: " + ex.Message); }
            if (url == null) url = "https://github.com/git-for-windows/git/releases/download/v2.56.1.windows.2/PortableGit-2.56.1.2-64-bit.7z.exe";
            Log("Git download: " + url);

            string sfx = Path.Combine(tempDir, "PortableGit-64-bit.7z.exe");
            Status("Downloading Git...");
            Download(url, sfx, "Git", 20L * 1024 * 1024);

            string dir = Path.Combine(toolsDir, "Git");
            Status("Unpacking Git (about 1 minute)...");
            Busy();
            Directory.CreateDirectory(dir);
            int rc = RunProcess(sfx, "-y -o\"" + dir + "\"", 900000, false);
            Log("Git unpacker finished with code " + rc);
            string bash = Path.Combine(dir, "bin", "bash.exe");
            if (!File.Exists(bash)) throw new Exception("bash.exe was not found after unpacking Git.");
            bashExe = bash;
            // PortableGit finishes its own setup on first start; run it now, hidden.
            string post = Path.Combine(dir, "post-install.bat");
            if (File.Exists(post))
            {
                // The script deletes itself at the end, so cmd's exit code is not meaningful: check the file instead.
                RunProcess("cmd.exe", "/d /c \"\"" + post + "\"\"", 300000, false, dir);
                Log(File.Exists(post) ? "Git first-run setup did not finish (Git may still work)." : "Git first-run setup done.");
            }
            if (!opt.NoEnv) AddToUserPath(Path.Combine(dir, "cmd"));
            AddToProcessPath(Path.Combine(dir, "cmd"));
            SetClaudeGitBash();
            TryDelete(sfx);
            note = "installed";
            return StepState.Done;
        }

        void SetClaudeGitBash()
        {
            if (bashExe == null) return;
            Environment.SetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH", bashExe);
            if (opt.NoEnv) return;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Environment"))
                k.SetValue("CLAUDE_CODE_GIT_BASH_PATH", bashExe, RegistryValueKind.String);
            Log("Told Claude where Git Bash is (CLAUDE_CODE_GIT_BASH_PATH).");
        }

        StepState StepExtension(out string note)
        {
            if (codeExe == null) { Log("VS Code not found, so the extension cannot be checked (test mode)."); note = "skipped (test)"; return StepState.Warning; }
            string codeCmd = Path.Combine(Path.GetDirectoryName(codeExe), "bin", "code.cmd");
            if (!File.Exists(codeCmd)) throw new Exception("code.cmd not found next to VS Code: " + codeCmd);

            Status("Checking the Claude extension...");
            Busy();
            if (HasExtension(codeCmd)) { Log("The Claude extension is already installed."); note = "already installed"; return StepState.AlreadyThere; }
            if (opt.SkipVSCode) { note = "not installed (test)"; return StepState.Warning; }

            Status("Adding the Claude extension to VS Code (about 1 minute)...");
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                string output;
                int rc = RunCapture("cmd.exe", "/d /s /c \"\"" + codeCmd + "\" --install-extension " + ExtensionId + "\"", 600000, out output);
                Log("Extension install (try " + attempt + ") code " + rc + ": " + OneLine(output));
                if (HasExtension(codeCmd)) { note = "installed"; return StepState.Done; }
                Thread.Sleep(4000);
            }
            throw new Exception("The Claude extension did not install.");
        }

        bool HasExtension(string codeCmd)
        {
            string output;
            RunCapture("cmd.exe", "/d /s /c \"\"" + codeCmd + "\" --list-extensions\"", 180000, out output);
            return output.IndexOf(ExtensionId, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        StepState StepWorkspace(out string note)
        {
            Status("Creating your folders...");
            Directory.CreateDirectory(Path.Combine(workspace, "Input"));
            Directory.CreateDirectory(Path.Combine(workspace, "Output"));
            Directory.CreateDirectory(Path.Combine(workspace, ".claude"));
            Directory.CreateDirectory(Path.Combine(workspace, ".vscode"));
            string memDir = Path.Combine(workspace, "Claude Tools");
            Directory.CreateDirectory(Path.Combine(memDir, "projects"));
            Directory.CreateDirectory(Path.Combine(memDir, "scripts"));

            UTF8Encoding noBom = new UTF8Encoding(false);

            string claudeMd = ReadResource("CLAUDE.md");
            File.WriteAllText(Path.Combine(workspace, "CLAUDE.md"), claudeMd, noBom);

            File.WriteAllText(Path.Combine(workspace, "Starter Prompt.txt"), ReadResource("Starter Prompt.txt"), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(workspace, "Continue Prompt.txt"), ReadResource("Continue Prompt.txt"), new UTF8Encoding(true));

            // Claude's memory: create it once, never overwrite it (setup may be run again later).
            string memFile = Path.Combine(memDir, "MEMORY.md");
            if (!File.Exists(memFile))
            {
                File.WriteAllText(memFile, ReadResource("MEMORY.md"), noBom);
                Log("Created Claude's memory: " + memFile);
            }
            else Log("Claude's memory already exists, kept as it is: " + memFile);

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"permissions\": {\n");
            sb.Append("    \"defaultMode\": \"acceptEdits\",\n");
            sb.Append("    \"allow\": [\n");
            sb.Append("      \"Bash(ls:*)\",\n      \"Bash(mkdir:*)\"\n");
            sb.Append("    ],\n");
            sb.Append("    \"deny\": [\n      \"Edit(./Input/**)\"\n    ]\n");
            sb.Append("  }");
            if (bashExe != null)
                sb.Append(",\n  \"env\": {\n    \"CLAUDE_CODE_GIT_BASH_PATH\": \"" + bashExe.Replace("\\", "\\\\") + "\"\n  }");
            sb.Append("\n}\n");
            File.WriteAllText(Path.Combine(workspace, ".claude", "settings.json"), sb.ToString(), noBom);

            string vs =
                "{\n" +
                "  \"files.exclude\": {\n    \"**/.claude\": true,\n    \"**/.vscode\": true\n  },\n" +
                "  \"workbench.startupEditor\": \"none\",\n" +
                "  \"explorer.confirmDragAndDrop\": false\n" +
                "}\n";
            File.WriteAllText(Path.Combine(workspace, ".vscode", "settings.json"), vs, noBom);

            Log("Folders ready in " + workspace + ": Input, Output, Claude Tools");
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).TrimEnd('\\');
            note = string.Equals(Path.GetDirectoryName(workspace.TrimEnd('\\')), desk, StringComparison.OrdinalIgnoreCase)
                ? "on your Desktop" : "ready";
            return StepState.Done;
        }

        StepState StepShortcut(out string note)
        {
            if (opt.NoShortcut) { note = "skipped (test)"; return StepState.Warning; }
            if (codeExe == null) { note = "needs VS Code"; return StepState.Warning; }

            string iconDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeCodeEasySetup");
            Directory.CreateDirectory(iconDir);
            string iconPath = Path.Combine(iconDir, "app.ico");
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
            using (FileStream f = File.Create(iconPath)) s.CopyTo(f);

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktop, ShortcutName);
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { codeExe });
            lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { EditorArgs("Continue Prompt.txt") });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workspace });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Open VS Code with Claude in your Claude Workspace folder" });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { iconPath + ",0" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            Marshal.FinalReleaseComObject(lnk);
            Marshal.FinalReleaseComObject(shell);
            Log("Desktop shortcut created: " + lnkPath);
            note = "on your Desktop";
            return StepState.Done;
        }

        // Opens the folder in VS Code with one of the prompt files showing.
        string EditorArgs(string promptFile)
        {
            return "\"" + workspace + "\" \"" + Path.Combine(workspace, promptFile) + "\"";
        }

        void LaunchEditor()
        {
            if (opt.NoLaunch || codeExe == null) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(codeExe, EditorArgs("Starter Prompt.txt"));   // first time ever: the Starter Prompt
                psi.UseShellExecute = false;   // keeps the new PATH (Git) for VS Code and Claude
                psi.WorkingDirectory = workspace;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open VS Code: " + ex.Message + "\n\nUse the \"Start Claude Workspace\" shortcut on your Desktop.", "Open Claude Workspace");
            }
        }

        // ---------------------------------------------------------------- finding things

        string FindVSCode()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string[] c = {
                Path.Combine(toolsDir, "Microsoft VS Code", "Code.exe"),
                Path.Combine(la, "Programs", "Microsoft VS Code", "Code.exe"),
                Path.Combine(pf, "Microsoft VS Code", "Code.exe"),
                Path.Combine(pf86, "Microsoft VS Code", "Code.exe")
            };
            foreach (string p in c) if (File.Exists(p)) return p;
            foreach (string d in AllPathDirs())
            {
                if (File.Exists(Path.Combine(d, "code.cmd")))
                {
                    string exe = Path.Combine(Path.GetDirectoryName(d.TrimEnd('\\')) ?? "", "Code.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
            return null;
        }

        string FindGitBash()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] c = {
                Path.Combine(toolsDir, "Git", "bin", "bash.exe"),
                Path.Combine(pf, "Git", "bin", "bash.exe"),
                Path.Combine(la, "Programs", "Git", "bin", "bash.exe")
            };
            foreach (string p in c) if (File.Exists(p)) return p;
            foreach (string d in AllPathDirs())
            {
                if (File.Exists(Path.Combine(d, "git.exe")))
                {
                    string root = Path.GetDirectoryName(d.TrimEnd('\\'));
                    if (root == null) continue;
                    string b = Path.Combine(root, "bin", "bash.exe");
                    if (File.Exists(b)) return b;
                }
            }
            return null;
        }

        IEnumerable<string> AllPathDirs()
        {
            List<string> dirs = new List<string>();
            string[] sources = {
                Environment.GetEnvironmentVariable("PATH") ?? "",
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "",
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? ""
            };
            foreach (string src in sources)
                foreach (string raw in src.Split(';'))
                {
                    string d = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
                    if (d.Length == 0) continue;
                    bool ok = true;
                    try { ok = Directory.Exists(d); } catch { ok = false; }
                    if (ok && !dirs.Contains(d)) dirs.Add(d);
                }
            return dirs;
        }

        // ---------------------------------------------------------------- PATH / environment

        void AddToUserPath(string dir)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Environment"))
            {
                object v = k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames);
                string cur = v as string ?? "";
                foreach (string part in cur.Split(';'))
                {
                    string e = Environment.ExpandEnvironmentVariables(part.Trim()).TrimEnd('\\');
                    if (string.Equals(e, dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { Log("Already on PATH: " + dir); return; }
                }
                string nv = cur.TrimEnd(';');
                nv = nv.Length > 0 ? nv + ";" + dir : dir;
                k.SetValue("Path", nv, RegistryValueKind.ExpandString);
                Log("Added to PATH: " + dir);
            }
        }

        void AddToProcessPath(string dir)
        {
            string p = Environment.GetEnvironmentVariable("PATH") ?? "";
            if (p.IndexOf(dir, StringComparison.OrdinalIgnoreCase) < 0)
                Environment.SetEnvironmentVariable("PATH", dir + ";" + p);
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        void BroadcastEnvironmentChange()
        {
            try
            {
                UIntPtr r;
                SendMessageTimeout((IntPtr)0xFFFF, 0x001A, UIntPtr.Zero, "Environment", 0x0002, 5000, out r);
            }
            catch { }
        }

        // ---------------------------------------------------------------- downloads and processes

        void Download(string url, string dest, string label, long minBytes)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                string part = dest + ".part";
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = UA;
                    req.Timeout = 30000;
                    req.ReadWriteTimeout = 120000;
                    req.AllowAutoRedirect = true;
                    long total, done = 0;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream s = resp.GetResponseStream())
                    using (FileStream f = File.Create(part))
                    {
                        total = resp.ContentLength;
                        byte[] buf = new byte[1 << 16];
                        int n;
                        Stopwatch sw = Stopwatch.StartNew();
                        long lastTick = -1000;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            f.Write(buf, 0, n);
                            done += n;
                            if (sw.ElapsedMilliseconds - lastTick > 250)
                            {
                                lastTick = sw.ElapsedMilliseconds;
                                double mb = done / 1048576.0;
                                double speed = mb / Math.Max(0.5, sw.Elapsed.TotalSeconds);
                                if (total > 0)
                                {
                                    Percent((int)(done * 100 / total));
                                    double left = (total - done) / 1048576.0 / Math.Max(0.05, speed);
                                    Status(string.Format("Downloading {0}: {1:0} of {2:0} MB  ({3:0.0} MB/s, {4} left)",
                                        label, mb, total / 1048576.0, speed, TimeLeft(left)));
                                }
                                else Status(string.Format("Downloading {0}: {1:0} MB", label, mb));
                            }
                        }
                    }
                    if (total > 0 && done != total) throw new Exception("download was cut off (" + done + " of " + total + " bytes)");
                    if (done < minBytes) throw new Exception("downloaded file is too small (" + done + " bytes)");
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(part, dest);
                    Log(string.Format("Downloaded {0} ({1:0} MB)", label, done / 1048576.0));
                    Percent(100);
                    return;
                }
                catch (Exception ex)
                {
                    TryDelete(part);
                    Log("Download of " + label + " failed (try " + attempt + " of 3): " + ex.Message);
                    if (attempt == 3) throw new Exception("Could not download " + label + ": " + ex.Message);
                    Status("Download problem, trying again in a few seconds...");
                    Thread.Sleep(4000 * attempt);
                }
            }
        }

        static string TimeLeft(double seconds)
        {
            if (seconds < 60) return "less than a minute";
            int m = (int)Math.Ceiling(seconds / 60);
            return m == 1 ? "about 1 minute" : "about " + m + " minutes";
        }

        string DownloadString(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UA; req.Timeout = 20000;
            req.Accept = "application/vnd.github+json";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader r = new StreamReader(resp.GetResponseStream()))
                return r.ReadToEnd();
        }

        int RunProcess(string file, string args, int timeoutMs, bool show, string workDir = null)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = !show;
            if (workDir != null) psi.WorkingDirectory = workDir;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new Exception(Path.GetFileName(file) + " took too long and was stopped."); }
                return p.ExitCode;
            }
        }

        int RunCapture(string file, string args, int timeoutMs, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            StringBuilder sb = new StringBuilder();
            object gate = new object();
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (gate) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (gate) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } output = sb.ToString(); return -1; }
                p.WaitForExit();
                lock (gate) output = sb.ToString();
                return p.ExitCode;
            }
        }

        static string OneLine(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 300 ? s.Substring(0, 300) + "..." : s;
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

        static string ReadResource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new Exception("Missing built-in file: " + name);
                using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }
    }
}

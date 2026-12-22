// MissionScriptingManager: one card per block file in blocks\, "Apply" writes MissionScripting.lua.
// Borderless window with 16 px rounded corners, own title bar and resize border.
// The look comes from Controls.cs, the file logic from Core.cs, the import dialog from ImportDialog.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MissionScriptingManager
{
    public class MainForm : Form
    {
        const int CornerRadius = 16, Grip = 6;
        readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string BlocksDir { get { return Path.Combine(baseDir, "blocks"); } }
        string StateFile { get { return Path.Combine(baseDir, "blocks.state"); } }
        string RemoteFile { get { return Path.Combine(baseDir, "remote.state"); } }   // last block list seen on GitHub
        readonly Settings settings;
        readonly MiniToggle autoCheck = new MiniToggle("Check for updates on start");
        RoundButton latestBtn = new RoundButton("Get latest blocks", false);
        RoundButton updateBtn = new RoundButton("Update", true);   // header: shown when a newer release exists
        RoundButton deleteBtn = new RoundButton("Delete file", false);   // only for local files, see UpdateLocal
        IDictionary<string, string> remoteFiles = new Dictionary<string, string>(), knownFiles = new Dictionary<string, string>();
        string loadedPath = "";          // the MissionScripting.lua the cards were read from
        Manifest appUpdate;              // newer app version found, or null
        string notice;                   // result of the last block update, shown in the status line
        bool syncing, restarting;

        Header header = new Header();
        TextBox pathBox = new TextBox();
        FlowLayoutPanel cards = new FlowLayoutPanel();
        TextBox preview = new TextBox();
        Label stateLabel = new Label();
        Label info = new Label();
        RoundButton importLink = new RoundButton("Import now", true);   // action button of the status line
        Action statusAction;
        RoundPanel statusPanel = new RoundPanel();
        RoundButton applyBtn = new RoundButton("Apply", true);
        List<Block> blocks = new List<Block>();
        List<BlockState> states = new List<BlockState>();
        List<MissionCard> cardList = new List<MissionCard>();
        List<string> errors = new List<string>();
        int orphans;    // marked blocks in MissionScripting.lua without a file in blocks\
        int selected = -1;
        bool fileOk;

        static Label MakeLabel(string t, Color c, bool bold)
        {
            Label l = new Label(); l.Text = t; l.AutoSize = true; l.ForeColor = c; l.BackColor = Color.Transparent;
            l.Font = bold ? new Font("Segoe UI Semibold", 9f) : new Font("Segoe UI", 9f);
            return l;
        }

        public MainForm()
        {
            Text = "MissionScripting Manager";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(860, 610);
            MinimumSize = new Size(700, 480);
            Font = new Font("Segoe UI", 9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back; ForeColor = Theme.Text;
            Padding = new Padding(1);
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            try { Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")); } catch { }
            settings = new Settings(Path.Combine(baseDir, "settings.ini"));
            Log.FilePath = Path.Combine(baseDir, "update.log");

            // title bar
            header.Sub = "v" + AppInfo.Version + "  ·  Add or remove mission persistence blocks in DCS World\\Scripts\\MissionScripting.lua";
            header.Size = new Size(ClientSize.Width - 2, 74); header.Dock = DockStyle.Top; header.Radius = CornerRadius;
            CaptionButton minBtn = new CaptionButton(false), closeBtn = new CaptionButton(true);
            closeBtn.Location = new Point(header.Width - 46, 10); minBtn.Location = new Point(header.Width - 82, 10);
            closeBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right; minBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            header.Controls.Add(minBtn); header.Controls.Add(closeBtn);
            autoCheck.BackColor = Theme.Panel; autoCheck.On = settings.GetBool("CheckForUpdates", true);
            autoCheck.Location = new Point(header.Width - autoCheck.Width - 14, 44); autoCheck.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            autoCheck.Changed += delegate { settings.Set("CheckForUpdates", autoCheck.On ? "true" : "false"); settings.Save(); };
            header.Controls.Add(autoCheck);
            updateBtn.Size = new Size(150, 26); updateBtn.Font = new Font("Segoe UI", 9f, FontStyle.Bold); updateBtn.BackColor = Theme.Panel; updateBtn.Visible = false;
            updateBtn.Location = new Point(header.Width - 82 - 12 - updateBtn.Width, 12); updateBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            updateBtn.Click += delegate { InstallAppUpdate(); };
            header.Controls.Add(updateBtn);
            minBtn.Click += delegate { WindowState = FormWindowState.Minimized; };
            closeBtn.Click += delegate { Close(); };

            // path row
            Label l1 = MakeLabel("MISSIONSCRIPTING.LUA", Theme.Orange, true); l1.Location = new Point(20, 92);
            RoundPanel pathPanel = new RoundPanel(); pathPanel.Fill = Theme.Field; pathPanel.Radius = 18;
            pathPanel.Bounds = new Rectangle(20, 114, 466, 38); pathPanel.Padding = new Padding(14, 10, 14, 6);
            pathPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pathBox.BorderStyle = BorderStyle.None; pathBox.BackColor = Theme.Field; pathBox.ForeColor = Theme.Text; pathBox.Dock = DockStyle.Fill;
            pathPanel.Controls.Add(pathBox);
            RoundButton browse = new RoundButton("Browse...", false); browse.Bounds = new Rectangle(496, 114, 104, 38); browse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            RoundButton reload = new RoundButton("Reload", false); reload.Bounds = new Rectangle(608, 114, 96, 38); reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            RoundButton import = new RoundButton("Import blocks...", false); import.Bounds = new Rectangle(712, 114, 128, 38); import.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // mission cards
            Label l2 = MakeLabel("MISSIONS", Theme.Orange, true); l2.Location = new Point(20, 170);
            Label l2b = MakeLabel("on = in the file", Theme.Dim, false); l2b.Location = new Point(96, 170);
            latestBtn.Bounds = new Rectangle(204, 164, 136, 26); latestBtn.Font = new Font("Segoe UI", 8.5f);
            latestBtn.Click += delegate { StartBlockSync(true); };
            RoundPanel listPanel = new RoundPanel(); listPanel.Bounds = new Rectangle(20, 192, 320, 310);
            listPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left; listPanel.Padding = new Padding(8);
            cards.Dock = DockStyle.Fill; cards.FlowDirection = FlowDirection.TopDown; cards.WrapContents = false; cards.AutoScroll = true;
            cards.BackColor = Theme.Panel;
            cards.Resize += delegate { FitCards(); };
            listPanel.Controls.Add(cards);

            // preview
            stateLabel.AutoSize = false; stateLabel.Bounds = new Rectangle(356, 170, 376, 20); stateLabel.AutoEllipsis = true; stateLabel.ForeColor = Theme.Dim;
            stateLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; stateLabel.Font = new Font("Segoe UI Semibold", 9f);
            deleteBtn.Bounds = new Rectangle(740, 164, 100, 26); deleteBtn.Font = new Font("Segoe UI", 8.5f);
            deleteBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            deleteBtn.Click += delegate { DeleteSelected(); };
            RoundPanel prevPanel = new RoundPanel(); prevPanel.Fill = Theme.Field; prevPanel.Bounds = new Rectangle(356, 192, 484, 310);
            prevPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; prevPanel.Padding = new Padding(12, 10, 6, 8);
            preview.Multiline = true; preview.ReadOnly = true; preview.ScrollBars = ScrollBars.Vertical; preview.WordWrap = true;
            preview.Font = new Font("Consolas", 9.5f); preview.BorderStyle = BorderStyle.None; preview.Dock = DockStyle.Fill;
            preview.BackColor = Theme.Field; preview.ForeColor = Color.FromArgb(0xC8, 0xCC, 0xD0);
            prevPanel.Controls.Add(preview);

            // status + buttons
            statusPanel.Bounds = new Rectangle(20, 518, 576, 52); statusPanel.Padding = new Padding(16, 6, 16, 6);
            statusPanel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.BackColor = Theme.Panel;
            importLink.Size = new Size(110, 30); importLink.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            importLink.Location = new Point(statusPanel.Width - 110 - 12, 11); importLink.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            importLink.BackColor = Theme.Panel; importLink.Visible = false;
            info.Dock = DockStyle.None; info.Bounds = new Rectangle(16, 6, statusPanel.Width - 32, 40); info.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            statusPanel.Controls.Add(importLink); statusPanel.Controls.Add(info);
            applyBtn.Bounds = new Rectangle(610, 524, 120, 40); applyBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            RoundButton quit = new RoundButton("Exit", false); quit.Bounds = new Rectangle(740, 524, 100, 40); quit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            Controls.AddRange(new Control[] { l1, pathPanel, browse, reload, import, l2, l2b, latestBtn, listPanel, stateLabel, deleteBtn, prevPanel, statusPanel, applyBtn, quit, header });

            browse.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "MissionScripting.lua|MissionScripting.lua|Lua (*.lua)|*.lua";
                try { d.InitialDirectory = Path.GetDirectoryName(pathBox.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) { pathBox.Text = d.FileName; SaveSettings(); LoadAll(); }
            };
            reload.Click += delegate { SaveSettings(); LoadAll(); };
            import.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Title = "Import blocks from a Lua file";
                d.Filter = "Lua (*.lua)|*.lua|All files (*.*)|*.*";
                try { d.InitialDirectory = Path.GetDirectoryName(pathBox.Text); d.FileName = Path.GetFileName(pathBox.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) ImportFrom(d.FileName);
            };
            importLink.Click += delegate { if (statusAction != null) statusAction(); };
            applyBtn.Click += delegate { DoApply(); };
            quit.Click += delegate { Close(); };
            FormClosing += OnClosing;

            pathBox.Text = LoadSettings();
            SelfUpdate.CleanupOld(Application.ExecutablePath);
            LoadAll();
        }

        // ---- borderless window: drop shadow, minimize from the taskbar, rounded region, resize border

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;            // CS_DROPSHADOW
                cp.Style |= 0x20000 | 0x80000;       // WS_MINIMIZEBOX | WS_SYSMENU (taskbar minimize / restore)
                return cp;
            }
        }

        static GraphicsPath WindowPath(int w, int h)
        {
            GraphicsPath p = new GraphicsPath(); int d = CornerRadius * 2;
            p.AddArc(0, 0, d, d, 180, 90); p.AddArc(w - d, 0, d, d, 270, 90);
            p.AddArc(w - d, h - d, d, d, 0, 90); p.AddArc(0, h - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width > 0 && Height > 0) using (GraphicsPath p = WindowPath(Width, Height)) Region = new Region(p);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), CornerRadius - 0.5f))
            using (Pen pen = new Pen(Theme.Border, 1.2f)) e.Graphics.DrawPath(pen, p);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && (int)m.Result == 1 && WindowState == FormWindowState.Normal)   // WM_NCHITTEST on the client area
            {
                Point p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                bool l = p.X < Grip, r = p.X >= ClientSize.Width - Grip, t = p.Y < Grip, b = p.Y >= ClientSize.Height - Grip;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                if (hit != 0) m.Result = (IntPtr)hit;
            }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(Handle); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.DarkScrollbars(preview); Theme.DarkScrollbars(cards); Theme.TabWidth(preview, 16);
            if (cardList.Count > 0) cardList[0].Focus(); else applyBtn.Focus();
            pathBox.Select(pathBox.Text.Length, 0);
            if (autoCheck.On) { CheckAppUpdate(); StartBlockSync(false); }
        }

        // ---- updates (never write MissionScripting.lua; network errors on the automatic check are only logged)

        void Background(Action work)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { work(); });
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        void CheckAppUpdate()
        {
            string url = settings.Get("UpdateManifestUrl", AppInfo.ManifestUrl);
            Background(delegate
            {
                try
                {
                    Manifest m = Manifest.Parse(Http.GetString(url));
                    Log.Write("manifest: latest " + m.Version + ", running " + AppInfo.Version);
                    if (Manifest.IsNewer(m.Version, AppInfo.Version) && !string.IsNullOrEmpty(m.ExeUrl))
                        Ui(delegate { appUpdate = m; updateBtn.Text = "Update to v" + m.Version; updateBtn.Visible = true; UpdateInfo(); });
                }
                catch (Exception e) { Log.Write("app update check failed: " + e.Message); }
            });
        }

        void InstallAppUpdate()
        {
            Manifest m = appUpdate;
            if (m == null) return;
            if (Pending() && MessageBox.Show(this, "The switch changes have not been applied yet and will be lost. Update anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            importLink.Enabled = false; updateBtn.Enabled = false; info.Text = "Downloading v" + m.Version + "...";
            string exe = Application.ExecutablePath;
            Background(delegate
            {
                try
                {
                    SelfUpdate.Install(m, exe);
                    Log.Write("updated to " + m.Version);
                    Ui(delegate
                    {
                        restarting = true;
                        System.Diagnostics.Process.Start(exe);
                        Close();
                    });
                }
                catch (Exception e)
                {
                    Log.Write("app update failed: " + e.Message);
                    Ui(delegate
                    {
                        importLink.Enabled = true; updateBtn.Enabled = true; UpdateInfo();
                        if (MessageBox.Show(this, "The update could not be installed:\n" + e.Message +
                                "\n\nOpen the download page on GitHub instead?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                            try { System.Diagnostics.Process.Start("https://github.com/" + AppInfo.Repo + "/releases/latest"); } catch { }
                    });
                }
            });
        }

        // manual = button: asks before overwriting locally changed blocks and reports errors; automatic = silent.
        void StartBlockSync(bool manual)
        {
            if (syncing) return;
            syncing = true; latestBtn.Enabled = false; UpdateLocal();
            if (manual) { notice = "Loading the latest blocks from GitHub..."; UpdateInfo(); }
            string api = settings.Get("BlocksApiUrl", AppInfo.BlocksApiUrl), dir = BlocksDir, stateFile = StateFile, remoteFile = RemoteFile;
            Background(delegate
            {
                SyncResult res = new SyncResult(); string error = null;
                try
                {
                    List<RemoteBlock> remote = BlockSync.ParseListing(Http.GetString(api));
                    if (remote.Count > 0) BlockSync.SaveRemote(remoteFile, remote);
                    SyncState state = new SyncState(stateFile);
                    Dictionary<string, string> localShas = BlockSync.LocalShas(dir);
                    BlockSync.AdoptShipped(state.Known, localShas, Path.Combine(baseDir, "shipped.state"));
                    foreach (SyncItem it in BlockSync.Plan(remote, localShas, state.Known))
                    {
                        try
                        {
                            switch (it.Action)
                            {
                                case SyncAction.Add: BlockSync.Download(it.Remote, dir); state.Known[it.Remote.File] = it.Remote.Sha; res.Added++; break;
                                case SyncAction.Update: BlockSync.Download(it.Remote, dir); state.Known[it.Remote.File] = it.Remote.Sha; res.Updated++; break;
                                case SyncAction.Adopt: state.Known[it.Remote.File] = it.Remote.Sha; break;
                                case SyncAction.SkipOwn: res.SkippedOwn++; break;
                                case SyncAction.AskLocalChange:
                                    bool yes = manual && AskOverwrite(it.Remote.File);
                                    if (yes) { BlockSync.Download(it.Remote, dir); state.Known[it.Remote.File] = it.Remote.Sha; res.Updated++; }
                                    else { res.SkippedLocal++; res.AskLater.Add(it); }
                                    break;
                            }
                        }
                        catch (Exception e) { res.Failed++; Log.Write("block " + it.Remote.File + ": " + e.Message); }
                    }
                    state.Save();
                    Log.Write("block sync (" + (manual ? "manual" : "start") + "): " + res.Summary());
                }
                catch (Exception e) { error = e.Message; Log.Write("block sync failed: " + e.Message); }
                Ui(delegate
                {
                    syncing = false; latestBtn.Enabled = true;
                    if (res.Changed) ReloadKeepingSwitches(); else LoadRemoteState();
                    if (error != null) notice = manual ? "Could not load blocks from GitHub: " + error : null;
                    else if (manual || res.Changed || res.SkippedLocal > 0) notice = res.Summary();
                    else notice = null;
                    pendingLocal = res.SkippedLocal;
                    UpdateInfo();
                    // the status line shows "Unsaved changes" first, so a manual result would be hidden: show it here
                    if (manual && notice != null && (errors.Count > 0 || Pending()))
                        MessageBox.Show(this, notice, Text, MessageBoxButtons.OK, error != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                });
            });
        }

        int pendingLocal;   // blocks with a newer version on GitHub that were changed locally

        bool AskOverwrite(string file)
        {
            bool answer = false;
            Invoke((Action)delegate
            {
                answer = MessageBox.Show(this, "blocks\\" + file + " was changed on this computer, and GitHub has a newer version.\n\n" +
                    "Replace your local version with the one from GitHub?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            });
            return answer;
        }

        void ReloadKeepingSwitches()
        {
            Dictionary<string, bool> keep = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < blocks.Count && i < cardList.Count; i++) keep[blocks[i].FileName] = cardList[i].On;
            int sel = selected;
            LoadAll();
            for (int i = 0; i < blocks.Count; i++) if (keep.ContainsKey(blocks[i].FileName)) cardList[i].On = keep[blocks[i].FileName];
            if (sel >= 0 && sel < cardList.Count) Pick(sel);
            UpdateInfo();
        }

        // ---- local files: block files that GitHub does not have (any more)

        void LoadRemoteState()
        {
            remoteFiles = new SyncState(RemoteFile).Known; knownFiles = new SyncState(StateFile).Known;
            UpdateLocal();
        }

        bool IsLocal(int i) { return i >= 0 && i < blocks.Count && BlockSync.IsLocalOnly(blocks[i].FileName, remoteFiles); }

        // Badges on the cards, state line of the selected block and the delete button. A file that is still on GitHub
        // cannot be deleted, because the next update check would download it again (its switch is enough).
        void UpdateLocal()
        {
            for (int i = 0; i < cardList.Count; i++) cardList[i].Badge = IsLocal(i) ? "LOCAL FILE" : "";
            deleteBtn.Enabled = fileOk && !syncing && IsLocal(selected);
            if (selected < 0 || selected >= blocks.Count) { stateLabel.Text = ""; return; }
            BlockState s = states[selected];
            stateLabel.Text = "In the file: " + StateText(s) + (IsLocal(selected)
                ? "  ·  local file, " + (knownFiles.ContainsKey(blocks[selected].FileName) ? "no longer on GitHub" : "not on GitHub")
                : s == BlockState.InstalledOtherVersion ? "  (Apply updates it)" : "");
            stateLabel.ForeColor = StateColor(s);
        }

        void DeleteSelected()
        {
            int i = selected;
            if (syncing || !fileOk || !IsLocal(i)) return;
            Block b = blocks[i];
            string backupDir = Path.Combine(baseDir, "backup");
            string scriptBackup = null;
            try
            {
                // read the file again, it may have changed since the cards were loaded
                bool inUse = Core.StateOf(ScriptFile.Read(loadedPath).Text, b) != BlockState.Missing && !Core.SharesMarkers(blocks, i);
                string ask = "Delete blocks\\" + b.FileName + "?\n\n" + (inUse
                    ? "The block is still in MissionScripting.lua and will be removed there too. Missions that need it can then no longer save.\n\n"
                    : "") + "A copy is kept in backup\\blocks.";
                if (MessageBox.Show(this, ask, Text, MessageBoxButtons.YesNo, inUse ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                // MissionScripting.lua first: if that fails, the block file stays and nothing is lost
                if (inUse) scriptBackup = Core.Apply(loadedPath, new Block[] { b }, new bool[] { false }, backupDir);
                Core.DeleteBlockFile(BlocksDir, b.FileName, Path.Combine(backupDir, "blocks"));
                Log.Write("deleted blocks\\" + b.FileName + (scriptBackup != null ? " and removed it from MissionScripting.lua" : ""));
                notice = b.FileName + " was deleted. A copy is in backup\\blocks.";
            }
            catch (ApplyException e) { MessageBox.Show(this, e.Message + "\n\nThe block file was not deleted.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e)
            {
                MessageBox.Show(this, "Could not delete the block file:\n" + e.Message +
                    (scriptBackup != null ? "\n\nThe block was already removed from MissionScripting.lua. Backup:\n" + scriptBackup : ""),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            ReloadKeepingSwitches();
            if (scriptBackup != null && !File.Exists(Path.Combine(BlocksDir, b.FileName)))
                MessageBox.Show(this, b.FileName + " was deleted and its block removed from MissionScripting.lua.\n\nBackup:\n" + scriptBackup +
                    "\n\nThe change takes effect the next time DCS starts.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---- content

        void FitCards()
        {
            int w = cards.ClientSize.Width - 2;
            foreach (MissionCard c in cardList) c.Width = Math.Max(120, w);
        }

        string LoadSettings()
        {
            string p = settings.Get("MissionScriptingPath", "");
            return p.Length > 0 ? p : DcsLocator.Find();
        }

        void SaveSettings()
        {
            settings.Set("MissionScriptingPath", pathBox.Text.Trim());
            settings.Save();
        }

        static string StateText(BlockState s)
        {
            return s == BlockState.Installed ? "installed"
                 : s == BlockState.InstalledOtherVersion ? "older version installed"
                 : "not installed";
        }

        static Color StateColor(BlockState s)
        {
            return s == BlockState.Installed ? Theme.Good : s == BlockState.InstalledOtherVersion ? Theme.Orange : Theme.Dim;
        }

        void LoadAll()
        {
            errors = new List<string>();
            blocks = Core.LoadBlocks(BlocksDir, errors);
            states = new List<BlockState>();
            cards.SuspendLayout();
            foreach (MissionCard c in cardList) c.Dispose();
            cards.Controls.Clear(); cardList.Clear();
            fileOk = false; orphans = 0;
            string text = null;
            string path = pathBox.Text.Trim();
            loadedPath = path;
            try { if (File.Exists(path)) { text = ScriptFile.Read(path).Text; fileOk = true; } }
            catch (Exception e) { errors.Add("Cannot read the file: " + e.Message); }
            if (!fileOk && errors.Count == 0) errors.Add("MissionScripting.lua not found. Please choose it with Browse...");
            if (fileOk && text.IndexOf(Core.Anchor, StringComparison.Ordinal) < 0)
                errors.Add("The line \"" + Core.Anchor + "\" is missing in the file, blocks cannot be added.");
            if (fileOk)
                foreach (FoundBlock f in Importer.Find(text, blocks, null, new List<string>()))
                    if (f.State == ImportState.New) orphans++;

            for (int i = 0; i < blocks.Count; i++)
            {
                Block b = blocks[i];
                BlockState st = fileOk ? Core.StateOf(text, b) : BlockState.Missing;
                states.Add(st);
                MissionCard c = new MissionCard();
                c.Title = b.Short; c.Desc = b.Description; c.Note = b.FileName + "  ·  " + StateText(st); c.NoteColor = StateColor(st);
                c.On = st != BlockState.Missing; c.Enabled = fileOk;
                c.Margin = new Padding(0, 0, 0, 8);
                c.BackColor = Theme.Panel;
                int idx = i;
                c.Picked += delegate { Pick(idx); };
                c.Toggled += delegate { UpdateInfo(); };
                cardList.Add(c); cards.Controls.Add(c);
            }
            cards.ResumeLayout();
            FitCards();
            LoadRemoteState();
            if (blocks.Count == 0 && orphans == 0) errors.Add("No block files in " + BlocksDir);
            Pick(blocks.Count > 0 ? 0 : -1);
            UpdateInfo();
        }

        void Pick(int i)
        {
            selected = i;
            for (int k = 0; k < cardList.Count; k++) cardList[k].Selected = k == i;
            if (i < 0 || i >= blocks.Count) { preview.Text = ""; UpdateLocal(); return; }
            preview.Text = blocks[i].Body.Replace("\n", "\r\n");
            UpdateLocal();
        }

        List<bool> Wanted()
        {
            List<bool> w = new List<bool>();
            foreach (MissionCard c in cardList) w.Add(c.On);
            return w;
        }

        bool Pending()
        {
            if (!fileOk) return false;
            List<bool> w = Wanted();
            for (int i = 0; i < w.Count; i++)
                if (w[i] != (states[i] != BlockState.Missing) || (w[i] && states[i] == BlockState.InstalledOtherVersion)) return true;
            return false;
        }

        void UpdateInfo()
        {
            applyBtn.Enabled = fileOk && blocks.Count > 0;
            importLink.Visible = false; info.Width = statusPanel.Width - 32; statusAction = null;
            if (errors.Count > 0) { info.ForeColor = Theme.Bad; info.Text = string.Join("\n", errors.ToArray()); statusPanel.Edge = Theme.Bad; }
            else if (Pending()) { info.ForeColor = Theme.Orange; info.Text = "Unsaved changes. \"Apply\" writes the file and makes a backup first."; statusPanel.Edge = Theme.Orange; }
            else if (appUpdate != null)
                ShowAction("Update available: v" + appUpdate.Version + " (you have v" + AppInfo.Version + ").", "Install", InstallAppUpdate);
            else if (pendingLocal > 0)
                ShowAction(pendingLocal == 1 ? "1 block has a newer version on GitHub but was changed here."
                                             : pendingLocal + " blocks have a newer version on GitHub but were changed here.", "Review", delegate { StartBlockSync(true); });
            else if (orphans > 0)
                ShowAction(orphans == 1 ? "The file contains 1 marked block that has no block file yet."
                                        : "The file contains " + orphans + " marked blocks that have no block file yet.", "Import now", delegate { ImportFrom(pathBox.Text.Trim()); });
            else if (notice != null) { info.ForeColor = Theme.Text; info.Text = notice; statusPanel.Edge = Theme.Border; }
            else { info.ForeColor = Theme.Good; info.Text = "✓  The file matches the selection."; statusPanel.Edge = Theme.Border; }
            statusPanel.Invalidate();
        }

        void ShowAction(string text, string button, Action action)
        {
            info.ForeColor = Theme.Text; statusPanel.Edge = Theme.Orange; info.Text = text;
            importLink.Text = button; importLink.Visible = true; importLink.Enabled = true; statusAction = action;
            info.Width = statusPanel.Width - 32 - 120; importLink.Invalidate();
        }

        void ImportFrom(string source)
        {
            try
            {
                if (!File.Exists(source)) { MessageBox.Show(this, "File not found:\n" + source, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                List<string> warnings = new List<string>();
                List<FoundBlock> found = Importer.Find(ScriptFile.Read(source).Text, blocks, BlocksDir, warnings);
                using (ImportDialog d = new ImportDialog(source, found, warnings, BlocksDir))
                    if (d.ShowDialog(this) == DialogResult.OK && d.Imported > 0)
                    {
                        Dictionary<string, bool> keep = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < blocks.Count; i++) keep[blocks[i].FileName] = cardList[i].On;
                        LoadAll();
                        // keep switch changes the user made before importing (new blocks start with their state in the file)
                        for (int i = 0; i < blocks.Count; i++) if (keep.ContainsKey(blocks[i].FileName)) cardList[i].On = keep[blocks[i].FileName];
                        UpdateInfo();
                        MessageBox.Show(this, d.Imported + (d.Imported == 1 ? " block was" : " blocks were") + " saved in blocks\\.", Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
            }
            catch (Exception e) { MessageBox.Show(this, "Import failed:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void DoApply()
        {
            SaveSettings();
            string path = pathBox.Text.Trim();
            int keep = selected;
            try
            {
                string backup = Core.Apply(path, blocks, Wanted(), Path.Combine(baseDir, "backup"));
                LoadAll();
                if (keep >= 0 && keep < cardList.Count) Pick(keep);
                if (backup == null) MessageBox.Show(this, "Nothing to change, the file already matches the selection.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else MessageBox.Show(this, "MissionScripting.lua has been written.\n\nBackup:\n" + backup +
                    "\n\nThe change takes effect the next time DCS starts.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ApplyException e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e) { MessageBox.Show(this, "Unexpected error, nothing was changed:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (!restarting && Pending() && MessageBox.Show(this, "The changes have not been applied yet. Exit anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                e.Cancel = true;
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}

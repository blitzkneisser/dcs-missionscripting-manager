// MissionScriptingManager: one card per block file in blocks\, "Übernehmen" writes MissionScripting.lua.
// The look (rounded, dark, orange) comes from Controls.cs; the file logic from Core.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MissionScriptingManager
{
    public class MainForm : Form
    {
        const string DefaultPath = @"E:\Spiele\DCS World\Scripts\MissionScripting.lua";
        readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string SettingsFile { get { return Path.Combine(baseDir, "settings.ini"); } }

        Header header = new Header();
        TextBox pathBox = new TextBox();
        FlowLayoutPanel cards = new FlowLayoutPanel();
        TextBox preview = new TextBox();
        Label stateLabel = new Label();
        Label info = new Label();
        RoundPanel statusPanel = new RoundPanel();
        RoundButton applyBtn = new RoundButton("Übernehmen", true);
        List<Block> blocks = new List<Block>();
        List<BlockState> states = new List<BlockState>();
        List<MissionCard> cardList = new List<MissionCard>();
        List<string> errors = new List<string>();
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
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(860, 600);
            MinimumSize = new Size(660, 480);
            Font = new Font("Segoe UI", 9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back; ForeColor = Theme.Text;
            DoubleBuffered = true;
            try { Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")); } catch { }

            header.Sub = "Persistenz-Blöcke in DCS World\\Scripts\\MissionScripting.lua ein- und austragen";
            header.Size = new Size(ClientSize.Width, 70); header.Dock = DockStyle.Top;

            // path row
            Label l1 = MakeLabel("MISSIONSCRIPTING.LUA", Theme.Orange, true); l1.Location = new Point(20, 88);
            RoundPanel pathPanel = new RoundPanel(); pathPanel.Fill = Theme.Field; pathPanel.Radius = 18;
            pathPanel.Bounds = new Rectangle(20, 110, 590, 38); pathPanel.Padding = new Padding(14, 10, 14, 6);
            pathPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pathBox.BorderStyle = BorderStyle.None; pathBox.BackColor = Theme.Field; pathBox.ForeColor = Theme.Text; pathBox.Dock = DockStyle.Fill;
            pathPanel.Controls.Add(pathBox);
            RoundButton browse = new RoundButton("Suchen...", false); browse.Bounds = new Rectangle(620, 110, 106, 38); browse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            RoundButton reload = new RoundButton("Neu laden", false); reload.Bounds = new Rectangle(734, 110, 106, 38); reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // mission cards
            Label l2 = MakeLabel("MISSIONEN", Theme.Orange, true); l2.Location = new Point(20, 166);
            Label l2b = MakeLabel("Schalter an = Block in der Datei", Theme.Dim, false); l2b.Location = new Point(104, 166);
            RoundPanel listPanel = new RoundPanel(); listPanel.Bounds = new Rectangle(20, 188, 320, 310);
            listPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left; listPanel.Padding = new Padding(8);
            cards.Dock = DockStyle.Fill; cards.FlowDirection = FlowDirection.TopDown; cards.WrapContents = false; cards.AutoScroll = true;
            cards.BackColor = Theme.Panel;
            cards.Resize += delegate { FitCards(); };
            listPanel.Controls.Add(cards);

            // preview
            stateLabel.AutoSize = false; stateLabel.Bounds = new Rectangle(356, 166, 484, 20); stateLabel.ForeColor = Theme.Dim;
            stateLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; stateLabel.Font = new Font("Segoe UI Semibold", 9f);
            RoundPanel prevPanel = new RoundPanel(); prevPanel.Fill = Theme.Field; prevPanel.Bounds = new Rectangle(356, 188, 484, 310);
            prevPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; prevPanel.Padding = new Padding(12, 10, 6, 8);
            preview.Multiline = true; preview.ReadOnly = true; preview.ScrollBars = ScrollBars.Both; preview.WordWrap = false;
            preview.Font = new Font("Consolas", 9.5f); preview.BorderStyle = BorderStyle.None; preview.Dock = DockStyle.Fill;
            preview.BackColor = Theme.Field; preview.ForeColor = Color.FromArgb(0xC8, 0xCC, 0xD0);
            prevPanel.Controls.Add(preview);

            // status + buttons
            statusPanel.Bounds = new Rectangle(20, 514, 576, 52); statusPanel.Padding = new Padding(16, 6, 16, 6);
            statusPanel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            info.Dock = DockStyle.Fill; info.TextAlign = ContentAlignment.MiddleLeft; info.BackColor = Theme.Panel;
            statusPanel.Controls.Add(info);
            applyBtn.Bounds = new Rectangle(610, 520, 120, 40); applyBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            RoundButton quit = new RoundButton("Beenden", false); quit.Bounds = new Rectangle(740, 520, 100, 40); quit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            Controls.AddRange(new Control[] { l1, pathPanel, browse, reload, l2, l2b, listPanel, stateLabel, prevPanel, statusPanel, applyBtn, quit, header });

            browse.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "MissionScripting.lua|MissionScripting.lua|Lua (*.lua)|*.lua";
                try { d.InitialDirectory = Path.GetDirectoryName(pathBox.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) { pathBox.Text = d.FileName; SaveSettings(); LoadAll(); }
            };
            reload.Click += delegate { SaveSettings(); LoadAll(); };
            applyBtn.Click += delegate { DoApply(); };
            quit.Click += delegate { Close(); };
            FormClosing += OnClosing;

            pathBox.Text = LoadSettings();
            LoadAll();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(Handle); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.DarkScrollbars(preview); Theme.DarkScrollbars(cards); Theme.TabWidth(preview, 16);
            if (cardList.Count > 0) cardList[0].Focus();
        }

        void FitCards()
        {
            int w = cards.ClientSize.Width - 2;
            foreach (MissionCard c in cardList) c.Width = Math.Max(120, w);
        }

        string LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsFile))
                    foreach (string line in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                        if (line.StartsWith("MissionScriptingPath=", StringComparison.OrdinalIgnoreCase))
                        {
                            string v = line.Substring(line.IndexOf('=') + 1).Trim();
                            if (v.Length > 0) return v;
                        }
            }
            catch { }
            return DefaultPath;
        }

        void SaveSettings()
        {
            try
            {
                File.WriteAllText(SettingsFile, "[MissionScriptingManager]\r\nMissionScriptingPath=" + pathBox.Text.Trim() + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        static string StateText(BlockState s)
        {
            return s == BlockState.Installed ? "eingetragen"
                 : s == BlockState.InstalledOtherVersion ? "ältere Version eingetragen"
                 : "nicht eingetragen";
        }

        static Color StateColor(BlockState s)
        {
            return s == BlockState.Installed ? Theme.Good : s == BlockState.InstalledOtherVersion ? Theme.Orange : Theme.Dim;
        }

        void LoadAll()
        {
            errors = new List<string>();
            blocks = Core.LoadBlocks(Path.Combine(baseDir, "blocks"), errors);
            states = new List<BlockState>();
            cards.SuspendLayout();
            foreach (MissionCard c in cardList) c.Dispose();
            cards.Controls.Clear(); cardList.Clear();
            fileOk = false;
            string text = null;
            string path = pathBox.Text.Trim();
            try { if (File.Exists(path)) { text = ScriptFile.Read(path).Text; fileOk = true; } }
            catch (Exception e) { errors.Add("Datei nicht lesbar: " + e.Message); }
            if (!fileOk && errors.Count == 0) errors.Add("MissionScripting.lua nicht gefunden. Bitte Pfad angeben (Suchen...).");
            if (fileOk && text.IndexOf(Core.Anchor, StringComparison.Ordinal) < 0)
                errors.Add("Die Zeile \"" + Core.Anchor + "\" fehlt in der Datei, Eintragen ist nicht möglich.");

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
            if (blocks.Count == 0) errors.Add("Keine Block-Dateien in " + Path.Combine(baseDir, "blocks"));
            Pick(blocks.Count > 0 ? 0 : -1);
            UpdateInfo();
        }

        void Pick(int i)
        {
            selected = i;
            for (int k = 0; k < cardList.Count; k++) cardList[k].Selected = k == i;
            if (i < 0 || i >= blocks.Count) { preview.Text = ""; stateLabel.Text = ""; return; }
            preview.Text = blocks[i].Body.Replace("\n", "\r\n");
            BlockState s = states[i];
            stateLabel.Text = "In der Datei: " + StateText(s) + (s == BlockState.InstalledOtherVersion ? "  (Übernehmen aktualisiert)" : "");
            stateLabel.ForeColor = StateColor(s);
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
            if (errors.Count > 0) { info.ForeColor = Theme.Bad; info.Text = string.Join("\n", errors.ToArray()); statusPanel.Edge = Theme.Bad; }
            else if (Pending()) { info.ForeColor = Theme.Orange; info.Text = "Ungespeicherte Änderungen. \"Übernehmen\" schreibt die Datei, vorher wird ein Backup angelegt."; statusPanel.Edge = Theme.Orange; }
            else { info.ForeColor = Theme.Good; info.Text = "✓  Die Datei entspricht der Auswahl."; statusPanel.Edge = Theme.Border; }
            statusPanel.Invalidate();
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
                if (backup == null) MessageBox.Show(this, "Keine Änderung nötig, die Datei entspricht bereits der Auswahl.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else MessageBox.Show(this, "MissionScripting.lua wurde geschrieben.\n\nBackup:\n" + backup +
                    "\n\nDie Änderung gilt ab dem nächsten DCS-Start.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ApplyException e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e) { MessageBox.Show(this, "Unerwarteter Fehler, nichts geändert:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (Pending() && MessageBox.Show(this, "Die Änderungen wurden noch nicht übernommen. Trotzdem beenden?", Text,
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

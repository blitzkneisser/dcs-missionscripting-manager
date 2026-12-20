// "Import blocks" dialog: lists the marked blocks found in a Lua file, writes the chosen ones to blocks\.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MissionScriptingManager
{
    public class ImportDialog : Form
    {
        readonly List<FoundBlock> found;
        readonly string blocksDir;
        readonly List<MissionCard> cardList = new List<MissionCard>();
        readonly TextBox preview = new TextBox();
        readonly RoundButton importBtn = new RoundButton("Import selected", true);
        public int Imported;

        static string StateText(FoundBlock f)
        {
            return f.State == ImportState.New ? "new  ·  will be saved as blocks\\" + f.TargetFile
                 : f.State == ImportState.AlreadyPresent ? "already present (blocks\\" + f.TargetFile + ")"
                 : "differs from blocks\\" + f.TargetFile + "  ·  overwrite?";
        }

        public ImportDialog(string source, List<FoundBlock> found, List<string> warnings, string blocksDir)
        {
            this.found = found; this.blocksDir = blocksDir;
            Text = "Import blocks";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(820, 520); MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = new Font("Segoe UI", 9.5f);
            try { Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")); } catch { }

            Label title = new Label(); title.Text = "IMPORT BLOCKS"; title.ForeColor = Theme.Orange; title.AutoSize = true;
            title.Font = new Font("Segoe UI Semibold", 13f); title.Location = new Point(18, 14);
            Label src = new Label(); src.Text = "From: " + source; src.ForeColor = Theme.Dim; src.AutoEllipsis = true;
            src.Bounds = new Rectangle(20, 46, 780, 20); src.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            RoundPanel listPanel = new RoundPanel(); listPanel.Bounds = new Rectangle(20, 76, 340, 330); listPanel.Padding = new Padding(8);
            listPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            FlowLayoutPanel cards = new FlowLayoutPanel(); cards.Dock = DockStyle.Fill; cards.FlowDirection = FlowDirection.TopDown;
            cards.WrapContents = false; cards.AutoScroll = true; cards.BackColor = Theme.Panel;
            listPanel.Controls.Add(cards);

            RoundPanel prevPanel = new RoundPanel(); prevPanel.Fill = Theme.Field; prevPanel.Bounds = new Rectangle(376, 76, 424, 330);
            prevPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; prevPanel.Padding = new Padding(12, 10, 6, 8);
            preview.Multiline = true; preview.ReadOnly = true; preview.ScrollBars = ScrollBars.Vertical; preview.WordWrap = true;
            preview.Font = new Font("Consolas", 9.5f); preview.BorderStyle = BorderStyle.None; preview.Dock = DockStyle.Fill;
            preview.BackColor = Theme.Field; preview.ForeColor = Color.FromArgb(0xC8, 0xCC, 0xD0);
            prevPanel.Controls.Add(preview);

            Label warn = new Label(); warn.ForeColor = warnings.Count > 0 ? Theme.Orange : Theme.Dim; warn.AutoEllipsis = true;
            warn.Bounds = new Rectangle(20, 414, 780, 46); warn.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            warn.Text = warnings.Count > 0 ? "Warnings:\n" + string.Join("\n", warnings.ToArray())
                      : found.Count == 0 ? "No marked blocks (\"--Name begin\" ... \"--Name end\") found in this file." : "";
            if (warnings.Count > 0) new ToolTip().SetToolTip(warn, string.Join("\n", warnings.ToArray()));

            importBtn.Bounds = new Rectangle(560, 468, 140, 38); importBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            RoundButton cancel = new RoundButton("Cancel", false); cancel.Bounds = new Rectangle(710, 468, 90, 38); cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.AddRange(new Control[] { title, src, listPanel, prevPanel, warn, importBtn, cancel });

            for (int i = 0; i < found.Count; i++)
            {
                FoundBlock f = found[i];
                MissionCard c = new MissionCard();
                c.Title = f.Block.Short; c.Desc = f.Block.Description; c.Note = StateText(f);
                c.NoteColor = f.State == ImportState.New ? Theme.Good : f.State == ImportState.Differs ? Theme.Orange : Theme.Dim;
                c.On = f.State == ImportState.New; c.Locked = f.State == ImportState.AlreadyPresent;
                c.Margin = new Padding(0, 0, 0, 8); c.BackColor = Theme.Panel; c.Width = 318;
                int idx = i;
                c.Picked += delegate { Pick(idx); };
                c.Toggled += delegate { UpdateButton(); };

                cardList.Add(c); cards.Controls.Add(c);
            }
            cards.Resize += delegate { foreach (MissionCard c in cardList) c.Width = Math.Max(120, cards.ClientSize.Width - 2); };
            if (found.Count > 0) Pick(0);
            UpdateButton();

            importBtn.Click += delegate { DoImport(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            CancelButton = null;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.StyleWindow(Handle);
            Theme.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.DarkScrollbars(preview); Theme.TabWidth(preview, 16);
        }

        void Pick(int i)
        {
            for (int k = 0; k < cardList.Count; k++) cardList[k].Selected = k == i;
            preview.Text = found[i].Block.Body.Replace("\n", "\r\n");
        }

        void UpdateButton()
        {
            bool any = false;
            foreach (MissionCard c in cardList) if (c.On && !c.Locked) any = true;
            importBtn.Enabled = any;
        }

        void DoImport()
        {
            List<FoundBlock> chosen = new List<FoundBlock>(); List<string> overwrite = new List<string>();
            for (int i = 0; i < found.Count; i++)
                if (cardList[i].On && !cardList[i].Locked)
                {
                    chosen.Add(found[i]);
                    if (found[i].State == ImportState.Differs) overwrite.Add("blocks\\" + found[i].TargetFile);
                }
            if (overwrite.Count > 0 && MessageBox.Show(this, "These block files already exist with different content and will be overwritten:\n\n" +
                    string.Join("\n", overwrite.ToArray()) + "\n\nOverwrite them?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            try
            {
                foreach (FoundBlock f in chosen) { Importer.Write(f, blocksDir); Imported++; }
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "Could not write the block file:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}

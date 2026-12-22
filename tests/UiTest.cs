// UI test: opens the real main window on a synthetic installation in tests\work_ui, works through the local-file and
// delete functions and saves screenshots there. Offline: the "GitHub" block list is a local JSON file (BlocksApiUrl).
// Private members of MainForm are reached by reflection: after renaming one, adjust the names used here.
// Message boxes are answered by a background thread (Watch) and collected in "dialogs". DCS must not be running.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MissionScriptingManager;

static class UiTest
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    const int Ok = 2, Yes = 6, No = 7;      // a box with only OK closes with 2 (cancel)
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string blocksDir = Path.Combine(dir, "blocks"), target = Path.Combine(dir, "MissionScripting.lua");
    static readonly List<string> dialogs = new List<string>();
    static volatile int answer = No;        // for "Delete ...?" questions
    static MainForm form;
    static int fails;

    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static object Field(string name) { return typeof(MainForm).GetField(name, Hidden).GetValue(form); }
    static void Call(string method, params object[] args) { typeof(MainForm).GetMethod(method, Hidden).Invoke(form, args); }
    static object Card(string file) { return ((IList)Field("cardList"))[Index(file)]; }
    static int Index(string file) { return ((List<Block>)Field("blocks")).FindIndex(b => b.FileName == file); }
    static bool Badge(string file) { object c = Card(file); return ((string)c.GetType().GetProperty("Badge").GetValue(c, null)).Length > 0; }
    static bool On(string file) { object c = Card(file); return (bool)c.GetType().GetProperty("On").GetValue(c, null); }
    static void Switch(string file, bool on) { object c = Card(file); c.GetType().GetProperty("On").SetValue(c, on, null); }
    static Control DeleteBtn { get { return (Control)Field("deleteBtn"); } }
    static string StateLine { get { return ((Control)Field("stateLabel")).Text; } }
    static void Pick(string file) { Call("Pick", Index(file)); }
    static void Pump(int ms) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(10); } }

    // like a mouse click: focus first, then Click; ignored while disabled
    static void ClickDelete()
    {
        if (!DeleteBtn.Enabled) return;
        DeleteBtn.Focus();
        typeof(Control).GetMethod("OnClick", Hidden).Invoke(DeleteBtn, new object[] { EventArgs.Empty });
        Pump(200);
    }

    static void Sync()
    {
        Call("StartBlockSync", true);
        for (int i = 0; i < 100 && (bool)Field("syncing"); i++) Pump(50);
        Pump(200);
    }

    static void Shot(string name)
    {
        Pump(200);
        using (Bitmap b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(Point.Empty, form.Size)); b.Save(Path.Combine(dir, name)); }
    }

    static void Watch()
    {
        uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        while (true)
        {
            Thread.Sleep(80);
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "#32770", null)) != IntPtr.Zero)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pid != me) continue;
                string text = ""; IntPtr s = IntPtr.Zero;
                while ((s = FindWindowEx(h, s, "Static", null)) != IntPtr.Zero) { StringBuilder sb = new StringBuilder(2000); GetWindowText(s, sb, 2000); text += sb; }
                lock (dialogs) dialogs.Add(text);
                PostMessage(h, 0x111, (IntPtr)(text.StartsWith("Delete ") ? answer : Ok), IntPtr.Zero);   // WM_COMMAND
                Thread.Sleep(300);
            }
        }
    }

    static bool Asked(string part) { lock (dialogs) return dialogs.Exists(d => d.Contains(part)); }

    static void Setup()
    {
        Directory.CreateDirectory(blocksDir);
        foreach (string n in new[] { "Kept", "Gone", "Own" })
            File.WriteAllText(Path.Combine(blocksDir, n.ToLowerInvariant() + ".lua"), "--" + n + " begin (test block)\r\nlocal x = 1\r\n--" + n + " end\r\n");
        string keptPath = Path.Combine(blocksDir, "kept.lua"), sha = Hash.GitBlob(File.ReadAllBytes(keptPath));
        File.WriteAllText(target, "dofile('Scripts/ScriptingSystem.lua')\r\n\r\n" + Core.Anchor + "\r\ndo\r\nend\r\n");
        // GitHub has only kept.lua; gone.lua was downloaded earlier, own.lua never came from there
        string listing = Path.Combine(dir, "listing.json");
        File.WriteAllText(listing, "[{\"name\":\"kept.lua\",\"type\":\"file\",\"sha\":\"" + sha + "\",\"download_url\":\"" + new Uri(keptPath).AbsoluteUri + "\"}]");
        File.WriteAllLines(Path.Combine(dir, "blocks.state"), new[] { "kept.lua=" + sha, "gone.lua=" + sha });
        File.WriteAllLines(Path.Combine(dir, "settings.ini"), new[] { "[MissionScriptingManager]", "MissionScriptingPath=" + target,
            "CheckForUpdates=false", "BlocksApiUrl=" + new Uri(listing).AbsoluteUri });
    }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        Setup();
        Thread t = new Thread(Watch); t.IsBackground = true; t.Start();
        form = new MainForm(); form.Show(); Pump(300);

        Pick("gone.lua");
        Check("GitHub never checked: no label, delete off", !Badge("gone.lua") && !Badge("own.lua") && !DeleteBtn.Enabled);
        Sync();
        Check("after the check: gone.lua and own.lua are local files, kept.lua is not", Badge("gone.lua") && Badge("own.lua") && !Badge("kept.lua"));
        Pick("kept.lua");
        Check("block on GitHub cannot be deleted", !DeleteBtn.Enabled);
        Pick("own.lua");
        Check("own block: \"not on GitHub\", delete on", DeleteBtn.Enabled && StateLine.EndsWith(", not on GitHub"));
        Pick("gone.lua");
        Check("removed block: \"no longer on GitHub\", delete on", DeleteBtn.Enabled && StateLine.EndsWith("no longer on GitHub"));
        Shot("local_file.png");

        answer = No; ClickDelete();
        Check("answer No: file stays, card stays selected", File.Exists(Path.Combine(blocksDir, "gone.lua")) && (int)Field("selected") == Index("gone.lua"));

        // own.lua goes into MissionScripting.lua, then it is deleted while another switch change is still pending
        string before = File.ReadAllText(target);
        Switch("own.lua", true); Call("DoApply"); Pump(200);
        Check("own.lua is in MissionScripting.lua (needs DCS closed)", File.ReadAllText(target).Contains("--Own begin"));
        Switch("kept.lua", true);
        answer = Yes; Pick("own.lua"); ClickDelete();
        Check("delete of an active block says so", Asked("still in MissionScripting.lua"));
        Check("active block: file gone, MissionScripting.lua as before", !File.Exists(Path.Combine(blocksDir, "own.lua")) && File.ReadAllText(target) == before);
        Check("pending switch of the other card is kept, not applied", On("kept.lua"));

        Pick("gone.lua"); ClickDelete();
        Check("unused block: file gone, MissionScripting.lua untouched", Index("gone.lua") < 0 && !File.Exists(Path.Combine(blocksDir, "gone.lua")) && File.ReadAllText(target) == before);
        Check("copies in backup\\blocks", Directory.GetFiles(Path.Combine(dir, "backup", "blocks")).Length == 2);
        Sync();
        Check("next check does not bring them back", ((IList)Field("cardList")).Count == 1);
        Shot("after_delete.png");

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        foreach (string d in dialogs) if (fails > 0) Console.WriteLine("      dialog: " + d.Replace("\n", " | "));
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }
}

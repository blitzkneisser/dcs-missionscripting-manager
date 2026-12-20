// Console test for Core.cs. Works only on copies in tests\work, never on the real DCS file.
// Usage: CoreTest.exe <blocks dir> <work dir> <file with block (installed)> <original without block> [<file with older block version>]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MissionScriptingManager;

static class CoreTest
{
    static int fails;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static bool Same(string a, string b) { return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b)); }

    static int Main(string[] a)
    {
        string blocksDir = a[0], work = a[1], withBlock = a[2], original = a[3], older = a.Length > 4 ? a[4] : null;
        if (Directory.Exists(work))
        {
            foreach (string p in Directory.GetFiles(work, "*", SearchOption.AllDirectories)) File.SetAttributes(p, FileAttributes.Normal);
            Directory.Delete(work, true);
        }
        Directory.CreateDirectory(work);
        string target = Path.Combine(work, "MissionScripting.lua");
        string backups = Path.Combine(work, "backup");
        List<string> err = new List<string>();
        List<Block> blocks = Core.LoadBlocks(blocksDir, err);
        Check("blocks loaded without errors (" + blocks.Count + ")", err.Count == 0 && blocks.Count > 0);
        Block hs = blocks.First(b => b.FileName == "hawgsave.lua");
        List<Block> one = new List<Block> { hs };
        List<bool> on = new List<bool> { true }, off = new List<bool> { false };

        // 1. copy of the current file (block installed): on -> off -> on -> off -> on
        File.Copy(withBlock, target);
        Check("state of copy = Installed", Core.StateOf(ScriptFile.Read(target).Text, hs) == BlockState.Installed);
        Check("on while on: nothing written", Core.Apply(target, one, on, backups) == null && Same(target, withBlock));
        string bk = Core.Apply(target, one, off, backups);
        Check("off: backup made and equals the file before", bk != null && Same(bk, withBlock));
        Check("off: bytes equal the original without block", Same(target, original));
        Check("off while off: nothing written", Core.Apply(target, one, off, backups) == null);
        Core.Apply(target, one, on, backups);
        Check("on: bytes equal the file the old installer wrote", Same(target, withBlock));
        Core.Apply(target, one, off, backups);
        Check("off again: bytes equal the original", Same(target, original));
        Core.Apply(target, one, on, backups);
        Check("on again: bytes equal the installer result", Same(target, withBlock));
        Check("CRLF kept, no lone LF", !File.ReadAllText(target).Replace("\r\n", "").Contains("\n"));
        Check("io/os/lfs still sanitized", File.ReadAllText(target).Contains("sanitizeModule('io')") && File.ReadAllText(target).Contains("_G['require'] = nil"));

        // 2. older block version gets replaced by the current one
        if (older != null)
        {
            File.Copy(older, target, true);
            Check("older file: state = InstalledOtherVersion", Core.StateOf(ScriptFile.Read(target).Text, hs) == BlockState.InstalledOtherVersion);
            Core.Apply(target, one, on, backups);
            Check("older file: updated to the current block = installer result", Same(target, withBlock));
            File.Copy(older, target, true);
            Core.Apply(target, one, off, backups);
            Check("older file: off gives the original", Same(target, original));
        }

        // 3. LF file and UTF-8 BOM stay as they are
        string lf = File.ReadAllText(original).Replace("\r\n", "\n");
        File.WriteAllText(target, lf, new System.Text.UTF8Encoding(true));
        byte[] before = File.ReadAllBytes(target);
        Core.Apply(target, one, on, backups);
        byte[] mid = File.ReadAllBytes(target);
        Check("LF+BOM file: BOM kept, no CR added", mid[0] == 0xEF && !mid.Contains((byte)13));
        Core.Apply(target, one, off, backups);
        Check("LF+BOM file: on/off gives identical bytes", File.ReadAllBytes(target).SequenceEqual(before));

        // 4. file without anchor: refuse, unchanged
        File.WriteAllText(target, "dofile('Scripts/ScriptingSystem.lua')\r\n");
        before = File.ReadAllBytes(target);
        bool refused = false;
        try { Core.Apply(target, one, on, backups); } catch (ApplyException) { refused = true; }
        Check("no anchor: refused and unchanged", refused && File.ReadAllBytes(target).SequenceEqual(before));

        // 5. read-only file: clear message, unchanged
        File.Copy(original, target, true);
        File.SetAttributes(target, FileAttributes.ReadOnly);
        string msg = null;
        try { Core.Apply(target, one, on, backups); } catch (ApplyException e) { msg = e.Message; }
        File.SetAttributes(target, FileAttributes.Normal);
        Check("read-only: message about rights, unchanged", msg != null && msg.Contains("Schreibrechte") && Same(target, original));

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}

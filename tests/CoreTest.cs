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
        Check("read-only: message about rights, unchanged", msg != null && msg.Contains("write access") && Same(target, original));

        // 6. import: detection, already present, differs, broken pairs, round trip
        List<string> warn = new List<string>();
        List<FoundBlock> fb = Importer.Find(ScriptFile.Read(withBlock).Text, blocks, blocksDir, warn);
        Check("import: 1 block found in the installed file, no warnings", fb.Count == 1 && warn.Count == 0 && fb[0].Block.Short == "HawgSave");
        Check("import: same content as blocks\\hawgsave.lua = AlreadyPresent", fb[0].State == ImportState.AlreadyPresent && fb[0].TargetFile == "hawgsave.lua");
        Check("import: nothing found in the original file", Importer.Find(ScriptFile.Read(original).Text, blocks, blocksDir, warn).Count == 0 && warn.Count == 0);
        if (older != null)
        {
            fb = Importer.Find(ScriptFile.Read(older).Text, blocks, blocksDir, warn);
            Check("import: older version = Differs, target hawgsave.lua", fb.Count == 1 && fb[0].State == ImportState.Differs && fb[0].TargetFile == "hawgsave.lua");
        }

        string importDir = Path.Combine(work, "blocks_import");
        Directory.CreateDirectory(importDir);
        fb = Importer.Find(ScriptFile.Read(withBlock).Text, new List<Block>(), importDir, warn);
        Check("import: unknown block in an empty blocks dir = New, hawgsave.lua", fb.Count == 1 && fb[0].State == ImportState.New && fb[0].TargetFile == "hawgsave.lua");
        string written = Importer.Write(fb[0], importDir);
        Check("import: written file is byte-equal to blocks\\hawgsave.lua", Same(written, Path.Combine(blocksDir, "hawgsave.lua")));
        List<Block> imp = Core.LoadBlocks(importDir, err);
        File.Copy(withBlock, target, true);
        Core.Apply(target, imp, off, backups);
        bool rtOff = Same(target, original);
        Core.Apply(target, imp, on, backups);
        Check("import round trip: imported block off/on gives original / installer result", rtOff && Same(target, withBlock));
        fb = Importer.Find(ScriptFile.Read(withBlock).Text, imp, importDir, warn);
        Check("import: after import the block counts as AlreadyPresent", fb.Count == 1 && fb[0].State == ImportState.AlreadyPresent);

        string broken = "x = 1\r\n--Foo begin (a)\r\nprint(1)\r\n--Bar begin\r\nprint(2)\r\n--Bar end\r\n--Foo end\r\n" +
                        "--Baz end\r\n--Qux begin\r\nprint(3)\r\n--Quux end\r\n--Ok begin (fine)\r\nprint(4)\r\n--OK END\r\n--Open begin\r\nprint(5)\r\n";
        warn = new List<string>();
        fb = Importer.Find(broken, new List<Block>(), null, warn);
        Check("broken pairs: only the good block imported", fb.Count == 1 && fb[0].Block.Short == "Ok" && fb[0].Block.Description == "fine");
        Check("broken pairs: nested, stray end, wrong end, unfinished = 4 warnings", warn.Count == 4);
        foreach (string w in warn) Console.WriteLine("      warning: " + w);
        Check("broken pairs: raw text keeps CRLF", fb.Count == 1 && fb[0].Raw == "--Ok begin (fine)\r\nprint(4)\r\n--OK END");

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}

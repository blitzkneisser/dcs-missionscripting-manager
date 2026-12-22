// Console test for Core.cs and Updater.cs. Works only on copies in tests\work, never on the real DCS file.
// Usage: CoreTest.exe <blocks dir> <work dir>                         self-contained: writes a synthetic MissionScripting.lua
//        CoreTest.exe <blocks dir> <work dir> <file with block (installed)> <original without block> [<file with older block version>]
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
    static bool Throws(Action f) { try { f(); return false; } catch { return true; } }
    static string FileUrl(string path) { return new Uri(Path.GetFullPath(path)).AbsoluteUri; }

    static void UpdaterTests(string work)
    {
        // versions and manifest
        Check("version: 1.3.0 newer than 1.2.0", Manifest.IsNewer("1.3.0", "1.2.0"));
        Check("version: v1.10.0 newer than 1.9.9", Manifest.IsNewer("v1.10.0", "1.9.9"));
        Check("version: same / older / junk are not newer", !Manifest.IsNewer("1.2.0", "1.2.0") && !Manifest.IsNewer("1.1.9", "1.2.0") && !Manifest.IsNewer("abc", "1.2.0"));
        Manifest m = Manifest.Parse("{\"version\":\"1.3.0\",\"exe\":{\"url\":\"https://x/a.exe\",\"sha256\":\"AB\"},\"setup\":{\"url\":\"https://x/s.exe\",\"sha256\":\"CD\"},\"blocks\":[]}");
        Check("manifest parsed", m.Version == "1.3.0" && m.ExeUrl == "https://x/a.exe" && m.ExeSha256 == "AB" && m.SetupUrl == "https://x/s.exe");

        // hashes
        byte[] hello = System.Text.Encoding.ASCII.GetBytes("hello\n");
        Check("git blob sha of \"hello\\n\" (same as git hash-object)", Hash.GitBlob(hello) == "ce013625030ba8dba906f756967f9e9ca394464a");
        Check("sha256 matches, case ignored", Hash.Matches(hello, Hash.Sha256(hello).ToUpperInvariant()));
        Check("sha256 mismatch / empty rejected", !Hash.Matches(hello, Hash.Sha256(new byte[] { 1 })) && !Hash.Matches(hello, "") && !Hash.Matches(hello, null));

        // self update: wrong SHA is rejected and the exe stays, right SHA swaps it
        string up = Path.Combine(work, "selfupdate"); Directory.CreateDirectory(up);
        string exe = Path.Combine(up, "App.exe"), fresh = Path.Combine(up, "download.bin");
        File.WriteAllText(exe, "old version"); File.WriteAllText(fresh, "new version");
        Manifest bad = new Manifest(); bad.Version = "9.9.9"; bad.ExeUrl = FileUrl(fresh); bad.ExeSha256 = Hash.Sha256(new byte[] { 1, 2, 3 });
        Check("self update: SHA mismatch is rejected, exe unchanged", Throws(() => SelfUpdate.Install(bad, exe)) && File.ReadAllText(exe) == "old version" && !File.Exists(exe + ".new.ok"));
        Manifest good = new Manifest(); good.Version = "9.9.9"; good.ExeUrl = FileUrl(fresh); good.ExeSha256 = Hash.Sha256(File.ReadAllBytes(fresh));
        SelfUpdate.Install(good, exe);
        Check("self update: correct SHA replaces the exe, old one kept as .old", File.ReadAllText(exe) == "new version" && File.ReadAllText(exe + ".old") == "old version");
        SelfUpdate.CleanupOld(exe);
        Check("self update: cleanup removes .old and .new", !File.Exists(exe + ".old") && !File.Exists(exe + ".new"));

        // block listing of the GitHub contents API
        List<RemoteBlock> listing = BlockSync.ParseListing("[{\"name\":\"a.lua\",\"type\":\"file\",\"sha\":\"11\",\"download_url\":\"u1\"}," +
            "{\"name\":\"README.md\",\"type\":\"file\",\"sha\":\"22\",\"download_url\":\"u2\"},{\"name\":\"sub\",\"type\":\"dir\",\"sha\":\"33\",\"download_url\":null}]");
        Check("listing: only .lua files are taken", listing.Count == 1 && listing[0].File == "a.lua" && listing[0].Sha == "11");

        // update rules
        Func<string, string, RemoteBlock> R = (f, s) => { RemoteBlock b = new RemoteBlock(); b.File = f; b.Sha = s; b.Url = "u"; return b; };
        List<RemoteBlock> remote = new List<RemoteBlock> { R("new.lua", "n1"), R("same.lua", "s1"), R("adopt.lua", "a1"), R("own.lua", "o2"), R("repo.lua", "r2"), R("mine.lua", "m2") };
        Dictionary<string, string> local = new Dictionary<string, string> { { "same.lua", "s1" }, { "adopt.lua", "a1" }, { "own.lua", "o1" }, { "repo.lua", "r1" }, { "mine.lua", "mX" } };
        Dictionary<string, string> state = new Dictionary<string, string> { { "same.lua", "s1" }, { "repo.lua", "r1" }, { "mine.lua", "m1" } };
        Dictionary<string, SyncAction> plan = BlockSync.Plan(remote, local, state).ToDictionary(i => i.Remote.File, i => i.Action);
        Check("rule: block only on GitHub = Add", plan["new.lua"] == SyncAction.Add);
        Check("rule: same version, known = UpToDate", plan["same.lua"] == SyncAction.UpToDate);
        Check("rule: same content, not yet known = Adopt (no download)", plan["adopt.lua"] == SyncAction.Adopt);
        Check("rule: different file never downloaded = SkipOwn (own/imported block)", plan["own.lua"] == SyncAction.SkipOwn);
        Check("rule: unchanged since download, newer on GitHub = Update", plan["repo.lua"] == SyncAction.Update);
        Check("rule: changed locally, newer on GitHub = AskLocalChange", plan["mine.lua"] == SyncAction.AskLocalChange);

        // blocks that came with the installer: unchanged copy becomes updatable, edited copy stays the user's
        string shipped = Path.Combine(work, "shipped.state");
        File.WriteAllLines(shipped, new[] { "# test", "orig.lua=a0,aaa", "edited.lua=bbb", "known.lua=ccc" });
        Dictionary<string, string> st2 = new Dictionary<string, string> { { "known.lua", "zzz" } };
        Dictionary<string, string> loc2 = new Dictionary<string, string> { { "orig.lua", "a0" },{ "edited.lua", "b2" }, { "known.lua", "ccc" } };
        int adopted = BlockSync.AdoptShipped(st2, loc2, shipped);
        Dictionary<string, SyncAction> plan2 = BlockSync.Plan(new List<RemoteBlock> { R("orig.lua", "a2"), R("edited.lua", "b3") }, loc2, st2).ToDictionary(i => i.Remote.File, i => i.Action);
        Check("shipped: untouched (older) installer block gets updated, edited one is skipped, known state kept",
              adopted == 1 && st2["orig.lua"] == "a0" && plan2["orig.lua"] == SyncAction.Update && plan2["edited.lua"] == SyncAction.SkipOwn && st2["known.lua"] == "zzz");

        // block download checks the git blob SHA and the block format
        string bdir = Path.Combine(work, "sync_blocks"), src = Path.Combine(work, "remote_block.lua");
        File.WriteAllText(src, "--Test begin (x)\r\nlocal a = 1\r\n--Test end\r\n");
        RemoteBlock rb = R("test.lua", "0000"); rb.Url = FileUrl(src);
        Check("block download: SHA mismatch rejected, nothing written", Throws(() => BlockSync.Download(rb, bdir)) && !File.Exists(Path.Combine(bdir, "test.lua")));
        rb.Sha = Hash.GitBlob(File.ReadAllBytes(src));
        BlockSync.Download(rb, bdir);
        Check("block download: correct SHA written byte-exact", Same(src, Path.Combine(bdir, "test.lua")));
        File.WriteAllText(src, "no block markers here\r\n"); rb.Sha = Hash.GitBlob(File.ReadAllBytes(src));
        Check("block download: file without markers rejected", Throws(() => BlockSync.Download(rb, Path.Combine(work, "sync_bad"))) && !File.Exists(Path.Combine(work, "sync_bad", "test.lua")));

        // sync state round trip
        string sf = Path.Combine(work, "blocks.state");
        SyncState st = new SyncState(sf); st.Known["a.lua"] = "abc"; st.Save();
        Check("sync state saved and read back", new SyncState(sf).Known["a.lua"] == "abc");

        Check("sync state: comment line is not taken as an entry", new SyncState(sf).Known.Count == 1);

        // local files: marked when GitHub has no file with that name, never when the list is unknown
        string rf = Path.Combine(work, "remote.state");
        BlockSync.SaveRemote(rf, remote);
        Dictionary<string, string> rk = new SyncState(rf).Known;
        Check("local file: gone from GitHub = marked, still there (any case) = not marked",
              BlockSync.IsLocalOnly("shantysave.lua", rk) && !BlockSync.IsLocalOnly("SAME.lua", rk));
        Check("local file: GitHub never checked = nothing marked",
              !BlockSync.IsLocalOnly("shantysave.lua", new SyncState(Path.Combine(work, "missing.state")).Known) && !BlockSync.IsLocalOnly("x.lua", null));

        // settings keep unknown keys
        string ini = Path.Combine(work, "settings.ini");
        File.WriteAllText(ini, "[MissionScriptingManager]\r\nMissionScriptingPath=C:\\x\\MissionScripting.lua\r\nFoo=bar\r\n");
        Settings s1 = new Settings(ini); s1.Set("CheckForUpdates", "false"); s1.Save();
        Settings s2 = new Settings(ini);
        Check("settings: new key saved, old keys kept", !s2.GetBool("CheckForUpdates", true) && s2.Get("Foo", "") == "bar" && s2.Get("MissionScriptingPath", "") == "C:\\x\\MissionScripting.lua");
    }

    static int Main(string[] a)
    {
        string blocksDir = a[0], work = a[1];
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

        string withBlock, original, older;
        if (a.Length >= 4) { withBlock = a[2]; original = a[3]; older = a.Length > 4 ? a[4] : null; Console.WriteLine("---- fixtures: " + Path.GetDirectoryName(Path.GetFullPath(withBlock))); }
        else
        {
            // Synthetic file with the same structure as DCS's MissionScripting.lua; the "installed" version is built
            // the way the original HawgSave installer does it (block + blank line before the anchor), independent of Core.
            Console.WriteLine("---- fixtures: synthetic");
            string fx = Path.Combine(work, "fixtures"); Directory.CreateDirectory(fx);
            string orig = "--Initialization script (synthetic test fixture)\r\n\r\ndofile('Scripts/ScriptingSystem.lua')\r\n\r\n" + Core.Anchor + "\r\n" +
                          "--Test fixture, not the DCS file.\r\n\r\nlocal function sanitizeModule(name)\r\n\t_G[name] = nil\r\n\tpackage.loaded[name] = nil\r\nend\r\n\r\n" +
                          "do\r\n\tsanitizeModule('os')\r\n\tsanitizeModule('io')\r\n\tsanitizeModule('lfs')\r\n\t_G['require'] = nil\r\n\t_G['loadlib'] = nil\r\n\t_G['package'] = nil\r\nend\r\n";
            string with = orig.Replace(Core.Anchor, hs.Body.Replace("\n", "\r\n") + "\r\n\r\n" + Core.Anchor);
            string old = with.Replace("65536", "32768");
            original = Path.Combine(fx, "original.lua"); withBlock = Path.Combine(fx, "with_block.lua"); older = Path.Combine(fx, "older_block.lua");
            File.WriteAllText(original, orig); File.WriteAllText(withBlock, with); File.WriteAllText(older, old);
        }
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

        // 7. delete: block leaves MissionScripting.lua, other text stays, the block file is moved to the backup folder
        string delDir = Path.Combine(work, "blocks_delete"), delBackup = Path.Combine(work, "backup", "blocks");
        Directory.CreateDirectory(delDir);
        foreach (string p in Directory.GetFiles(blocksDir, "*.lua")) File.Copy(p, Path.Combine(delDir, Path.GetFileName(p)));
        string gone = "--Gone begin (removed on GitHub)\r\nlocal a = 1\r\n--Gone end\r\n";
        File.WriteAllText(Path.Combine(delDir, "gone.lua"), gone);
        List<Block> all = Core.LoadBlocks(delDir, err);
        int gi = all.FindIndex(b => b.FileName == "gone.lua");
        File.Copy(withBlock, target, true);
        Core.Apply(target, new List<Block> { all[gi] }, on, backups);
        bool wasIn = Core.StateOf(ScriptFile.Read(target).Text, all[gi]) == BlockState.Installed;
        Core.Apply(target, new List<Block> { all[gi] }, off, backups);
        Check("delete: only this block leaves MissionScripting.lua, HawgSave stays byte-exact", wasIn && Same(target, withBlock));
        string moved = Core.DeleteBlockFile(delDir, "gone.lua", delBackup);
        Check("delete: file gone from blocks, exact copy in the backup folder", !File.Exists(Path.Combine(delDir, "gone.lua")) && File.ReadAllText(moved) == gone);
        Check("delete: the other block files stay", Directory.GetFiles(delDir).Length == all.Count - 1);
        Check("delete: file already gone = no error", Core.DeleteBlockFile(delDir, "gone.lua", delBackup) == null);
        File.WriteAllText(Path.Combine(delDir, "gone.lua"), gone);
        Check("delete: same name again keeps both copies", Core.DeleteBlockFile(delDir, "gone.lua", delBackup) != moved && File.Exists(moved));
        Check("delete: two files with the same markers are recognised",
              Core.SharesMarkers(new List<Block> { hs, all[gi], Block.Parse(gone, "copy.lua") }, 1) && !Core.SharesMarkers(all, gi));

        UpdaterTests(work);

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}

// Core logic of MissionScriptingManager: reads the block files and adds / removes them in MissionScripting.lua.
// Plain C# 5 so it builds with the csc.exe of .NET Framework 4.x (no install needed).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MissionScriptingManager
{
    public enum BlockState { Missing, Installed, InstalledOtherVersion }

    public class Block
    {
        public string FileName;   // e.g. hawgsave.lua
        public string Name;       // begin marker without "--" and "begin"
        public string Short;      // card title, e.g. HawgSave
        public string Description;// text in parentheses of the begin marker, may be empty
        public string Begin;      // first line of the block, e.g. --HawgSave begin (...)
        public string End;        // last line of the block, e.g. --HawgSave end
        public string Body;       // Begin .. End, lines joined with "\n", no trailing newline

        public override string ToString() { return Name; }

        public static Block Load(string path)
        {
            string text = Encoding.UTF8.GetString(File.ReadAllBytes(path));
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            return Parse(text, Path.GetFileName(path));
        }

        public static Block Parse(string text, string fileName)
        {
            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
            List<string> lines = new List<string>(text.Split('\n'));
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
            if (lines.Count < 2) throw new Exception("Block too short (needs a begin and an end marker line).");
            Block b = new Block();
            b.FileName = fileName;
            b.Begin = lines[0].TrimEnd();
            b.End = lines[lines.Count - 1].TrimEnd();
            if (!b.Begin.StartsWith("--") || !b.End.StartsWith("--"))
                throw new Exception("First and last line must be Lua comments (begin / end marker).");
            if (b.Begin == b.End) throw new Exception("Begin and end marker must differ.");
            lines[0] = b.Begin; lines[lines.Count - 1] = b.End;
            b.Body = string.Join("\n", lines.ToArray());
            if (b.Body.Contains(Core.Anchor)) throw new Exception("The block must not contain the anchor line.");
            // "--HawgSave begin (Tankbuster Tuesday campaign save)" -> "HawgSave (Tankbuster Tuesday campaign save)"
            string n = b.Begin.Substring(2).Trim();
            n = Regex.Replace(n, @"\s+begin\b", "", RegexOptions.IgnoreCase).Trim();
            b.Name = n.Length > 0 ? n : b.FileName;
            // "HawgSave (Tankbuster Tuesday campaign save)" -> Short "HawgSave", Description "Tankbuster Tuesday campaign save"
            Match m = Regex.Match(b.Name, @"^(.*?)\s*\((.*)\)\s*$");
            b.Short = m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : b.Name;
            b.Description = m.Success ? m.Groups[2].Value : "";
            return b;
        }
    }

    public class ScriptFile
    {
        public string Text;     // decoded file content, exactly as on disk (line endings untouched)
        public bool Bom;
        public string Nl;       // "\r\n" or "\n"

        public static ScriptFile Read(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            ScriptFile f = new ScriptFile();
            f.Bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            f.Text = new UTF8Encoding(false).GetString(raw, f.Bom ? 3 : 0, raw.Length - (f.Bom ? 3 : 0));
            f.Nl = f.Text.Contains("\r\n") ? "\r\n" : "\n";
            return f;
        }

        public byte[] ToBytes()
        {
            byte[] body = new UTF8Encoding(false).GetBytes(Text);
            if (!Bom) return body;
            byte[] r = new byte[body.Length + 3];
            r[0] = 0xEF; r[1] = 0xBB; r[2] = 0xBF;
            Buffer.BlockCopy(body, 0, r, 3, body.Length);
            return r;
        }
    }

    public static class Core
    {
        public const string Anchor = "--Sanitize Mission Scripting environment";

        public static List<Block> LoadBlocks(string dir, List<string> errors)
        {
            List<Block> list = new List<Block>();
            if (!Directory.Exists(dir)) return list;
            string[] files = Directory.GetFiles(dir, "*.lua");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string p in files)
            {
                try { list.Add(Block.Load(p)); }
                catch (Exception e) { errors.Add(Path.GetFileName(p) + ": " + e.Message); }
            }
            return list;
        }

        // Begin .. End plus the line break and the one blank line that follow it (as the old installers write it).
        static Regex BlockRegex(Block b)
        {
            return new Regex(Regex.Escape(b.Begin) + ".*?" + Regex.Escape(b.End) + @"(\r?\n(\r?\n)?)?", RegexOptions.Singleline);
        }

        public static BlockState StateOf(string text, Block b)
        {
            Match m = new Regex(Regex.Escape(b.Begin) + ".*?" + Regex.Escape(b.End), RegexOptions.Singleline).Match(text);
            if (!m.Success) return BlockState.Missing;
            string found = m.Value.Replace("\r\n", "\n");
            return found == b.Body ? BlockState.Installed : BlockState.InstalledOtherVersion;
        }

        static string Remove(string text, Block b) { return BlockRegex(b).Replace(text, ""); }

        static string Insert(string text, Block b, string nl)
        {
            int count = Regex.Matches(text, Regex.Escape(Anchor)).Count;
            if (count != 1)
                throw new ApplyException("MissionScripting.lua does not look as expected (the line \"" + Anchor +
                    "\" occurs " + count + " times instead of exactly once). Nothing was changed, please check the file by hand.");
            int i = text.IndexOf(Anchor, StringComparison.Ordinal);
            return text.Substring(0, i) + b.Body.Replace("\n", nl) + nl + nl + text.Substring(i);
        }

        // Returns the new text for the wanted set of blocks; blocks not in the list are never touched.
        public static string Compute(ScriptFile f, IList<Block> blocks, IList<bool> wanted)
        {
            string text = f.Text;
            for (int k = 0; k < blocks.Count; k++)
            {
                Block b = blocks[k];
                BlockState st = StateOf(text, b);
                if (!wanted[k]) { if (st != BlockState.Missing) text = Remove(text, b); }
                else if (st == BlockState.Missing) text = Insert(text, b, f.Nl);
                else if (st == BlockState.InstalledOtherVersion) text = Insert(Remove(text, b), b, f.Nl);
            }
            return text;
        }

        public static bool DcsRunning()
        {
            foreach (string n in new string[] { "DCS", "DCS_server" })
            {
                Process[] p = Process.GetProcessesByName(n);
                if (p.Length > 0) return true;
            }
            return false;
        }

        // Writes the file. Returns the backup path, or null when nothing had to change.
        public static string Apply(string target, IList<Block> blocks, IList<bool> wanted, string backupDir)
        {
            if (!File.Exists(target)) throw new ApplyException("File not found:\n" + target);
            ScriptFile f = ScriptFile.Read(target);
            string next = Compute(f, blocks, wanted);
            if (next == f.Text) return null;
            if (DcsRunning()) throw new ApplyException("DCS is running. Please close DCS and click Apply again.\nNothing was changed.");

            string backup;
            try
            {
                Directory.CreateDirectory(backupDir);
                backup = Path.Combine(backupDir, "MissionScripting_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".lua");
                int n = 1;
                while (File.Exists(backup))
                    backup = Path.Combine(backupDir, "MissionScripting_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + (n++) + ".lua");
                File.Copy(target, backup);
                File.SetAttributes(backup, FileAttributes.Normal);
            }
            catch (Exception e)
            {
                throw new ApplyException("Could not create the backup, so nothing was changed:\n" + e.Message);
            }

            ScriptFile o = new ScriptFile();
            o.Text = next; o.Bom = f.Bom; o.Nl = f.Nl;
            try { File.WriteAllBytes(target, o.ToBytes()); }
            catch (UnauthorizedAccessException)
            {
                throw new ApplyException("No write access to:\n" + target +
                    "\n\nStart the tool with right-click > \"Run as administrator\" (needed when DCS is installed under \"Program Files\", for example) or remove the read-only flag of the file.\nNothing was changed.");
            }
            catch (IOException e)
            {
                throw new ApplyException("The file could not be written (maybe it is open in another program):\n" + e.Message +
                    "\n\nBackup:\n" + backup);
            }
            return backup;
        }

        // Another block file with the same markers: the text in MissionScripting.lua then belongs to that one as well.
        public static bool SharesMarkers(IList<Block> blocks, int index)
        {
            for (int k = 0; k < blocks.Count; k++)
                if (k != index && blocks[k].Begin == blocks[index].Begin && blocks[k].End == blocks[index].End) return true;
            return false;
        }

        // Takes a block file out of blocks\ by moving it to the backup folder, so it can be imported again.
        // Returns the path of the copy, or null when the file was already gone.
        public static string DeleteBlockFile(string blocksDir, string fileName, string backupDir)
        {
            string source = Path.Combine(blocksDir, fileName);
            if (!File.Exists(source)) return null;
            Directory.CreateDirectory(backupDir);
            string stem = Path.Combine(backupDir, Path.GetFileNameWithoutExtension(fileName) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            string copy = stem + ".lua"; int n = 1;
            while (File.Exists(copy)) copy = stem + "_" + (n++) + ".lua";
            File.Move(source, copy);
            return copy;
        }
    }

    public class ApplyException : Exception { public ApplyException(string m) : base(m) { } }

    // ---- import of marked blocks from an existing Lua file (e.g. a MissionScripting.lua patched by an old installer)

    public enum ImportState { New, AlreadyPresent, Differs }

    public class FoundBlock
    {
        public Block Block;        // parsed block (Body with "\n")
        public string Raw;         // exact text of the block lines in the source file, original line endings
        public string Nl;          // line ending of the source file
        public ImportState State;
        public string TargetFile;  // file name in blocks\ that Import writes
    }

    public static class Importer
    {
        // "--HawgSave begin (anything)" / "--HawgSave end"; the name is one word, case is ignored when pairing.
        static readonly Regex BeginRx = new Regex(@"^--\s*([A-Za-z0-9_.\-]+)\s+begin\b", RegexOptions.IgnoreCase);
        static readonly Regex EndRx = new Regex(@"^--\s*([A-Za-z0-9_.\-]+)\s+end\s*$", RegexOptions.IgnoreCase);

        public static List<FoundBlock> Find(string text, IList<Block> existing, string blocksDir, List<string> warnings)
        {
            List<FoundBlock> found = new List<FoundBlock>();
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            // line start offsets, so the raw text can be cut out byte-exact
            List<int> starts = new List<int>(); List<string> lines = new List<string>();
            int pos = 0;
            while (pos <= text.Length)
            {
                int e = text.IndexOf('\n', pos);
                string line = e < 0 ? text.Substring(pos) : text.Substring(pos, e - pos);
                starts.Add(pos); lines.Add(line.TrimEnd('\r'));
                if (e < 0) break;
                pos = e + 1;
            }

            int open = -1; string openName = null;
            string skipTo = null;   // after a nested begin: ignore everything up to the end of the outer block
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                Match mb = BeginRx.Match(t), me = EndRx.Match(t);
                if (skipTo != null)
                {
                    if (me.Success && string.Equals(me.Groups[1].Value, skipTo, StringComparison.OrdinalIgnoreCase)) skipTo = null;
                    continue;
                }
                if (mb.Success)
                {
                    if (open >= 0)
                    {
                        warnings.Add("Line " + (open + 1) + ": \"" + openName + " begin\" has another begin inside (line " + (i + 1) +
                            ", nested or unfinished), skipped up to \"" + openName + " end\".");
                        skipTo = openName; open = -1;
                        continue;
                    }
                    open = i; openName = mb.Groups[1].Value;
                }
                else if (me.Success)
                {
                    string n = me.Groups[1].Value;
                    if (open < 0) { warnings.Add("Line " + (i + 1) + ": \"" + n + " end\" without a begin, skipped."); continue; }
                    if (!string.Equals(n, openName, StringComparison.OrdinalIgnoreCase))
                    {
                        warnings.Add("Line " + (i + 1) + ": \"" + n + " end\" does not match \"" + openName + " begin\" in line " + (open + 1) + ", skipped.");
                        open = -1; continue;
                    }
                    int from = starts[open], to = starts[i] + lines[i].Length;
                    string raw = text.Substring(from, to - from);
                    try
                    {
                        FoundBlock f = new FoundBlock();
                        f.Raw = raw; f.Nl = nl;
                        f.Block = Block.Parse(raw, "");
                        found.Add(f);
                    }
                    catch (Exception ex) { warnings.Add("Line " + (open + 1) + ": " + ex.Message); }
                    open = -1;
                }
            }
            if (open >= 0) warnings.Add("Line " + (open + 1) + ": \"" + openName + " begin\" has no end, skipped.");
            if (skipTo != null) warnings.Add("\"" + skipTo + " end\" never found, the rest of the file was skipped.");

            foreach (FoundBlock f in found) Classify(f, existing, blocksDir);
            return found;
        }

        static void Classify(FoundBlock f, IList<Block> existing, string blocksDir)
        {
            foreach (Block b in existing)
                if (string.Equals(b.Begin, f.Block.Begin, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(b.End, f.Block.End, StringComparison.OrdinalIgnoreCase))
                {
                    f.State = b.Body == f.Block.Body ? ImportState.AlreadyPresent : ImportState.Differs;
                    f.TargetFile = b.FileName; f.Block.FileName = b.FileName;
                    return;
                }
            f.State = ImportState.New;
            string baseName = Regex.Replace(f.Block.Short.ToLowerInvariant(), @"[^a-z0-9_\-]+", "_").Trim('_');
            if (baseName.Length == 0) baseName = "block";
            string name = baseName + ".lua"; int n = 2;
            while (blocksDir != null && File.Exists(Path.Combine(blocksDir, name))) name = baseName + "_" + (n++) + ".lua";
            f.TargetFile = name; f.Block.FileName = name;
        }

        // Writes the block lines exactly as they are in the source file, plus one line break.
        public static string Write(FoundBlock f, string blocksDir)
        {
            Directory.CreateDirectory(blocksDir);
            string path = Path.Combine(blocksDir, f.TargetFile);
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(f.Raw + f.Nl));
            return path;
        }
    }
}

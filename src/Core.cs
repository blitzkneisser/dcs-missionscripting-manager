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
            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
            List<string> lines = new List<string>(text.Split('\n'));
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
            if (lines.Count < 2) throw new Exception("Block too short (needs a begin and an end marker line).");
            Block b = new Block();
            b.FileName = Path.GetFileName(path);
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
                throw new ApplyException("MissionScripting.lua sieht anders aus als erwartet (die Zeile \"" + Anchor +
                    "\" kommt " + count + "-mal vor statt genau einmal). Nichts geändert, bitte von Hand prüfen.");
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
            if (!File.Exists(target)) throw new ApplyException("Datei nicht gefunden:\n" + target);
            ScriptFile f = ScriptFile.Read(target);
            string next = Compute(f, blocks, wanted);
            if (next == f.Text) return null;
            if (DcsRunning()) throw new ApplyException("DCS läuft gerade. Bitte DCS beenden und dann erneut auf Übernehmen klicken.\nEs wurde nichts geändert.");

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
                throw new ApplyException("Backup konnte nicht angelegt werden, deshalb wurde nichts geändert:\n" + e.Message);
            }

            ScriptFile o = new ScriptFile();
            o.Text = next; o.Bom = f.Bom; o.Nl = f.Nl;
            try { File.WriteAllBytes(target, o.ToBytes()); }
            catch (UnauthorizedAccessException)
            {
                throw new ApplyException("Keine Schreibrechte für:\n" + target +
                    "\n\nDas Tool bitte per Rechtsklick > \"Als Administrator ausführen\" starten (nötig, wenn DCS z. B. unter \"Programme\" liegt) oder den Schreibschutz der Datei entfernen.\nEs wurde nichts geändert.");
            }
            catch (IOException e)
            {
                throw new ApplyException("Die Datei konnte nicht geschrieben werden (evtl. von einem anderen Programm geöffnet):\n" + e.Message +
                    "\n\nBackup liegt unter:\n" + backup);
            }
            return backup;
        }
    }

    public class ApplyException : Exception { public ApplyException(string m) : base(m) { } }
}

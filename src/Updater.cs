// Settings, DCS path detection, update check for the app (manifest.json of the latest release, SHA256)
// and for the block files (blocks\ folder on the main branch, git blob SHA). Never writes MissionScripting.lua.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MissionScriptingManager
{
    // ---- settings.ini next to the exe: simple key=value lines, unknown keys are kept
    public class Settings
    {
        readonly string path;
        readonly List<string> lines = new List<string>();
        public Settings(string path)
        {
            this.path = path;
            try { if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, Encoding.UTF8)); } catch { }
            if (lines.Count == 0) lines.Add("[MissionScriptingManager]");
        }
        public string Get(string key, string def)
        {
            foreach (string l in lines)
                if (l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { string v = l.Substring(key.Length + 1).Trim(); return v.Length > 0 ? v : def; }
            return def;
        }
        public bool GetBool(string key, bool def)
        {
            string v = Get(key, def ? "true" : "false").ToLowerInvariant();
            return v == "true" || v == "1" || v == "yes" || v == "on";
        }
        public void Set(string key, string value)
        {
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { lines[i] = key + "=" + value; return; }
            lines.Add(key + "=" + value);
        }
        public void Save()
        {
            try { File.WriteAllText(path, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false)); } catch { }
        }
    }

    // ---- find <DCS>\Scripts\MissionScripting.lua without a hard-coded path
    public static class DcsLocator
    {
        public static string Find()
        {
            foreach (string dir in Candidates())
            {
                try
                {
                    string f = Path.Combine(dir, "Scripts", "MissionScripting.lua");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return "";
        }

        static IEnumerable<string> Candidates()
        {
            List<string> c = new List<string>();
            foreach (string k in new string[] { @"Software\Eagle Dynamics\DCS World", @"Software\Eagle Dynamics\DCS World OpenBeta", @"Software\Eagle Dynamics\DCS World Server" })
                foreach (RegistryKey root in new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine })
                    try { using (RegistryKey rk = root.OpenSubKey(k)) if (rk != null) { object v = rk.GetValue("Path"); if (v != null) c.Add(v.ToString()); } } catch { }
            // Steam: default library and the ones listed in libraryfolders.vdf
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    if (rk != null && rk.GetValue("SteamPath") != null)
                    {
                        string steam = rk.GetValue("SteamPath").ToString().Replace('/', '\\');
                        c.Add(Path.Combine(steam, @"steamapps\common\DCSWorld"));
                        string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdf))
                            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                                c.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), @"steamapps\common\DCSWorld"));
                    }
            }
            catch { }
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try { if (d.DriveType != DriveType.Fixed || !d.IsReady) continue; } catch { continue; }
                string r = d.RootDirectory.FullName;
                foreach (string sub in new string[] { @"Program Files\Eagle Dynamics\DCS World", @"Program Files\Eagle Dynamics\DCS World OpenBeta",
                                                      @"DCS World", @"DCS World OpenBeta", @"Games\DCS World", @"Spiele\DCS World", @"Eagle Dynamics\DCS World" })
                    c.Add(Path.Combine(r, sub));
            }
            return c;
        }
    }

    public static class Log
    {
        public static string FilePath;
        public static void Write(string msg)
        {
            try
            {
                if (FilePath == null) return;
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 200000) File.Delete(FilePath);
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n");
            }
            catch { }
        }
    }

    public static class Http
    {
        static Http() { try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } } // TLS 1.2

        static WebClient Client()
        {
            WebClient w = new WebClient();
            w.Headers[HttpRequestHeader.UserAgent] = "MissionScriptingManager/" + AppInfo.Version;
            w.Encoding = Encoding.UTF8;
            return w;
        }
        public static string GetString(string url) { using (WebClient w = Client()) return w.DownloadString(url); }
        public static byte[] GetBytes(string url) { using (WebClient w = Client()) return w.DownloadData(url); }
    }

    public static class Hash
    {
        public static string Sha256(byte[] data)
        {
            using (SHA256 s = SHA256.Create()) return Hex(s.ComputeHash(data));
        }
        // the SHA git (and the GitHub contents API) uses for a file: sha1("blob <len>\0" + content)
        public static string GitBlob(byte[] data)
        {
            byte[] head = Encoding.ASCII.GetBytes("blob " + data.Length + "\0");
            byte[] all = new byte[head.Length + data.Length];
            Buffer.BlockCopy(head, 0, all, 0, head.Length); Buffer.BlockCopy(data, 0, all, head.Length, data.Length);
            using (SHA1 s = SHA1.Create()) return Hex(s.ComputeHash(all));
        }
        static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        public static bool Matches(byte[] data, string expectedSha256)
        {
            return !string.IsNullOrEmpty(expectedSha256) && string.Equals(Sha256(data), expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- app update via manifest.json
    public class Manifest
    {
        public string Version, ExeUrl, ExeSha256, SetupUrl, SetupSha256, Notes;

        public static Manifest Parse(string json)
        {
            Dictionary<string, object> d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            Manifest m = new Manifest();
            m.Version = Str(d, "version");
            Dictionary<string, object> exe = d.ContainsKey("exe") ? d["exe"] as Dictionary<string, object> : null;
            Dictionary<string, object> setup = d.ContainsKey("setup") ? d["setup"] as Dictionary<string, object> : null;
            if (exe != null) { m.ExeUrl = Str(exe, "url"); m.ExeSha256 = Str(exe, "sha256"); }
            if (setup != null) { m.SetupUrl = Str(setup, "url"); m.SetupSha256 = Str(setup, "sha256"); }
            m.Notes = Str(d, "notes");
            return m;
        }
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }

        public static bool IsNewer(string remote, string local)
        {
            Version r, l;
            if (!System.Version.TryParse((remote ?? "").TrimStart('v', 'V'), out r)) return false;
            if (!System.Version.TryParse((local ?? "").TrimStart('v', 'V'), out l)) return true;
            return r > l;
        }
    }

    public static class SelfUpdate
    {
        // Downloads the new exe, checks SHA256, swaps it in (a running exe can be renamed) and returns the path to start.
        public static string Install(Manifest m, string exePath)
        {
            byte[] data = Http.GetBytes(m.ExeUrl);
            if (!Hash.Matches(data, m.ExeSha256))
                throw new Exception("The download does not match the SHA256 in manifest.json. Nothing was changed.");
            string dir = Path.GetDirectoryName(exePath);
            string fresh = exePath + ".new", old = exePath + ".old";
            File.WriteAllBytes(fresh, data);
            if (File.Exists(old)) File.Delete(old);
            File.Move(exePath, old);
            try { File.Move(fresh, exePath); }
            catch { File.Move(old, exePath); throw; }
            return exePath;
        }

        public static void CleanupOld(string exePath)
        {
            try { if (File.Exists(exePath + ".old")) File.Delete(exePath + ".old"); } catch { }
            try { if (File.Exists(exePath + ".new")) File.Delete(exePath + ".new"); } catch { }
        }
    }

    // ---- block updates from the blocks\ folder on GitHub
    public class RemoteBlock { public string File, Sha, Url; }

    public enum SyncAction { UpToDate, Add, Update, AskLocalChange, SkipOwn, Adopt }

    public class SyncItem
    {
        public RemoteBlock Remote;
        public SyncAction Action;
        public override string ToString() { return Remote.File + ": " + Action; }
    }

    public class SyncState   // remembers which block files came from GitHub and in which version (git blob SHA)
    {
        public readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly string path;
        public SyncState(string path)
        {
            this.path = path;
            try
            {
                if (path != null && File.Exists(path))
                    foreach (string l in File.ReadAllLines(path))
                    {
                        if (l.StartsWith("#")) continue;
                        int i = l.IndexOf('=');
                        if (i > 0) Known[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
                    }
            }
            catch { }
        }
        public void Save()
        {
            List<string> o = new List<string>();
            o.Add("# block files that came from GitHub: file=git blob sha of the downloaded version");
            foreach (KeyValuePair<string, string> kv in Known) o.Add(kv.Key + "=" + kv.Value);
            File.WriteAllLines(path, o.ToArray());
        }
    }

    public static class BlockSync
    {
        public static List<RemoteBlock> ParseListing(string json)
        {
            List<RemoteBlock> r = new List<RemoteBlock>();
            object[] arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
            if (arr == null) return r;
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                string name = d.ContainsKey("name") ? (string)d["name"] : null, type = d.ContainsKey("type") ? (string)d["type"] : "file";
                if (name == null || type != "file" || !name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)) continue;
                RemoteBlock b = new RemoteBlock();
                b.File = name; b.Sha = d.ContainsKey("sha") ? (string)d["sha"] : null; b.Url = d.ContainsKey("download_url") ? (string)d["download_url"] : null;
                if (b.Sha != null && b.Url != null) r.Add(b);
            }
            return r;
        }

        // localSha: file -> git blob sha of the local file (missing = no local file); state: file -> sha last downloaded.
        public static List<SyncItem> Plan(IList<RemoteBlock> remote, IDictionary<string, string> localSha, IDictionary<string, string> state)
        {
            List<SyncItem> plan = new List<SyncItem>();
            foreach (RemoteBlock r in remote)
            {
                SyncItem it = new SyncItem(); it.Remote = r;
                string local, known;
                bool hasLocal = localSha.TryGetValue(r.File, out local), hasState = state.TryGetValue(r.File, out known);
                if (!hasLocal) it.Action = SyncAction.Add;
                else if (Eq(local, r.Sha)) it.Action = hasState && Eq(known, r.Sha) ? SyncAction.UpToDate : SyncAction.Adopt;
                else if (!hasState) it.Action = SyncAction.SkipOwn;             // own / imported block with the same file name
                else if (Eq(local, known)) it.Action = SyncAction.Update;       // unchanged since download
                else it.Action = SyncAction.AskLocalChange;                     // changed locally
                plan.Add(it);
            }
            return plan;
        }

        // remote.state remembers the last block list seen on GitHub, so local files are marked offline too.
        public static void SaveRemote(string path, IList<RemoteBlock> remote)
        {
            List<string> o = new List<string>();
            o.Add("# block files on GitHub at the last check: file=git blob sha");
            foreach (RemoteBlock r in remote) o.Add(r.File + "=" + r.Sha);
            File.WriteAllLines(path, o.ToArray());
        }

        // True when GitHub has no block file with this name. An empty list means "never checked": nothing is marked then.
        public static bool IsLocalOnly(string file, IDictionary<string, string> remote)
        {
            return remote != null && remote.Count > 0 && !remote.ContainsKey(file);
        }

        static bool Eq(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // shipped.state (written by the release build next to the exe) lists every version the repo ever had of each
        // block: file=sha,sha,... A local block that is byte-identical to one of them counts as "from GitHub", so a newer
        // version may replace it; an edited one stays the user's.
        public static int AdoptShipped(IDictionary<string, string> state, IDictionary<string, string> localSha, string shippedFile)
        {
            int n = 0;
            if (shippedFile == null || !File.Exists(shippedFile)) return 0;
            foreach (KeyValuePair<string, string> kv in new SyncState(shippedFile).Known)
            {
                string local;
                if (state.ContainsKey(kv.Key) || !localSha.TryGetValue(kv.Key, out local)) continue;
                foreach (string sha in kv.Value.Split(','))
                    if (Eq(local, sha.Trim())) { state[kv.Key] = local; n++; break; }
            }
            return n;
        }

        public static Dictionary<string, string> LocalShas(string blocksDir)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(blocksDir))
                foreach (string f in Directory.GetFiles(blocksDir, "*.lua")) d[Path.GetFileName(f)] = Hash.GitBlob(File.ReadAllBytes(f));
            return d;
        }

        // Downloads one block, checks it against the listed git blob SHA and writes it.
        public static void Download(RemoteBlock r, string blocksDir)
        {
            byte[] data = Http.GetBytes(r.Url);
            if (!string.Equals(Hash.GitBlob(data), r.Sha, StringComparison.OrdinalIgnoreCase))
                throw new Exception(r.File + ": download does not match the SHA listed by GitHub, skipped.");
            Block.Parse(Encoding.UTF8.GetString(data), r.File);   // must be a valid block
            Directory.CreateDirectory(blocksDir);
            File.WriteAllBytes(Path.Combine(blocksDir, r.File), data);
        }
    }

    public class SyncResult
    {
        public int Updated, Added, SkippedLocal, SkippedOwn, Failed;
        public List<SyncItem> AskLater = new List<SyncItem>();
        public string Summary()
        {
            List<string> p = new List<string>();
            if (Updated > 0) p.Add(Updated + " updated");
            if (Added > 0) p.Add(Added + " new");
            if (SkippedLocal > 0) p.Add(SkippedLocal + " skipped (local changes)");
            if (SkippedOwn > 0) p.Add(SkippedOwn + " skipped (own block with the same name)");
            if (Failed > 0) p.Add(Failed + " failed");
            return p.Count == 0 ? "Blocks are up to date." : "Blocks from GitHub: " + string.Join(", ", p.ToArray()) + ".";
        }
        public bool Changed { get { return Updated + Added > 0; } }
    }
}

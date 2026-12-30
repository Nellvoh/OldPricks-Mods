// Downloads the OldPricks mods from GitHub Releases and keeps them equal to the list "manifest.txt" of the latest release.
//   file|sha256|size|relative path            one mod file, followed by its parts
//   part|asset name|release tag|size|sha256|unpacked size     one gzip piece; unchanged files keep pointing to older releases
// Only data files (.pak, .sig, .txt) are accepted, every piece and every finished file is checked by SHA-256.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public class ModPart { public string Name, Tag, Sha; public long Size, Raw; }
public class ModFile { public string Sha, Path; public long Size; public List<ModPart> Parts = new List<ModPart>(); }

public class Updater
{
    public static string Source = "https://github.com/Nellvoh/OldPricks-Mods/releases/";
    public volatile string Status = "Checking for updates..."; public volatile bool Stop;
    public volatile HashSet<string> Mine;       // relative paths of the approved files, known after the list was read
    public static readonly Regex Ours = new Regex(@"^(OldPricks_(Main|Core|Bases|Vehicles|System)_.*|pakchunk9[01]0-.*)\.(pak|sig)$", RegexOptions.IgnoreCase);
    readonly Dictionary<string, string> known = new Dictionary<string, string>();       // checksums already calculated: "path|size|time" -> sha256
    long total, done; DateTime since;

    public static List<ModFile> Parse(string text)
    {
        var all = new List<ModFile>();
        foreach (var line in text.Split('\n').Select(x => x.Trim()).Where(x => x != ""))
        {
            var p = line.Split('|');
            if (p[0] == "file" && p.Length == 4)
            {
                if (!Regex.IsMatch(p[3], @"^[\w \-.]+(\\[\w \-.]+)*\.(pak|sig|txt)$") || p[3].Contains("..") || !Regex.IsMatch(p[1], "^[0-9a-f]{64}$")) throw new InvalidDataException("bad entry in the list: " + p[3]);
                all.Add(new ModFile { Sha = p[1], Size = long.Parse(p[2]), Path = p[3] });
            }
            else if (p[0] == "part" && p.Length == 6)
            {
                if (!Regex.IsMatch(p[1] + p[2], @"^[\w\-.]+$")) throw new InvalidDataException("bad piece in the list: " + p[1]);
                all[all.Count - 1].Parts.Add(new ModPart { Name = p[1], Tag = p[2], Size = long.Parse(p[3]), Sha = p[4], Raw = long.Parse(p[5]) });
            }
            else if (p[0] != "version") throw new InvalidDataException("unknown line in the list");
        }
        if (all.Count == 0 || all.Any(f => f.Parts.Sum(x => x.Raw) != f.Size)) throw new InvalidDataException("the list of mods is incomplete");
        return all;
    }

    // mods = folder of the mods outside the game, work = folder for unfinished downloads on the same drive
    // install = false only compares; returns the bytes to download, -1 = everything is up to date
    public long Run(string mods, string work, bool install = true)
    {
        var wanted = Parse(GetText(Source + "latest/download/manifest.txt")); Mine = new HashSet<string>(wanted.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(mods); var cache = Path.Combine(mods, "launcher_cache.txt");
        if (File.Exists(cache)) foreach (var l in File.ReadAllLines(cache)) { int i = l.LastIndexOf('|'); if (i > 0) known[l.Substring(0, i)] = l.Substring(i + 1); }

        Status = "Checking the mods...";
        var need = wanted.Where(f => !Same(mods, Path.Combine(mods, f.Path), f)).ToList();
        var old = Old(mods, wanted);
        if (!install) { SaveCache(cache, mods); return need.Count == 0 && old.Count == 0 ? -1 : need.Sum(f => f.Parts.Sum(p => p.Size)); }
        // the same file under another name or in another folder needs no download
        foreach (var f in need.ToList())
        {
            var twin = Directory.GetFiles(mods, "*", SearchOption.AllDirectories).FirstOrDefault(x => !wanted.Any(k => Equal(Path.Combine(mods, k.Path), x)) && Same(mods, x, f));
            if (twin == null) continue;
            Place(twin, Path.Combine(mods, f.Path)); need.Remove(f);
        }
        if (need.Count > 0)
        {
            Directory.CreateDirectory(work); long size = need.Sum(f => f.Size) + 600000000L, free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(work))).AvailableFreeSpace;
            if (free < size) throw new IOException("not enough free space, needed: " + Gb(size) + " GB");
            total = need.Sum(f => f.Parts.Sum(p => p.Size)); since = DateTime.Now;
            foreach (var f in need) Download(f, work);
            Status = "Installing the mods...";
            foreach (var f in need) { var to = Path.Combine(mods, f.Path); Place(Path.Combine(work, f.Sha + ".tmp"), to); known[Key(mods, new FileInfo(to))] = f.Sha; }
        }
        // older versions of our own packs would clash with the new ones; files of other mods are never touched
        foreach (var x in Old(mods, wanted)) File.Delete(x);
        foreach (var f in wanted) if (!Same(mods, Path.Combine(mods, f.Path), f)) throw new IOException("wrong file after the update: " + f.Path);
        SaveCache(cache, mods);
        if (Directory.Exists(work) && !Directory.EnumerateFileSystemEntries(work).Any()) Directory.Delete(work);
        return -1;
    }
    static List<string> Old(string mods, List<ModFile> wanted) { return Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Where(x => Ours.IsMatch(Path.GetFileName(x)) && !wanted.Any(k => Equal(Path.Combine(mods, k.Path), x))).ToList(); }
    void SaveCache(string cache, string mods)
    {
        File.WriteAllLines(cache, known.Where(k => File.Exists(Path.Combine(mods, k.Key.Split('|')[0]))).Select(k => k.Key + "|" + k.Value).ToArray());
    }

    static bool Equal(string a, string b) { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
    public static string Size(long n) { return n < 1000000000L ? Math.Max(1, n / 1000000) + " MB" : Gb(n) + " GB"; }
    static string Gb(long n) { return (n / 1e9).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    static void Place(string from, string to) { Directory.CreateDirectory(Path.GetDirectoryName(to)); if (File.Exists(to)) File.Delete(to); File.Move(from, to); }
    void Check() { if (Stop) throw new OperationCanceledException(); }

    static string Key(string mods, FileInfo i) { return i.FullName.Substring(Path.GetFullPath(mods).Length).TrimStart('\\') + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks; }
    bool Same(string mods, string path, ModFile f)
    {
        var i = new FileInfo(path); if (!i.Exists || i.Length != f.Size) return false;
        var key = Key(mods, i); string sha;
        if (!known.TryGetValue(key, out sha)) known[key] = sha = Hash(path);
        return sha == f.Sha;
    }
    string Hash(string path)
    {
        using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) using (var h = new SHA256Cng())
        {
            var b = new byte[1 << 20]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { Check(); h.TransformBlock(b, 0, n, b, 0); }
            h.TransformFinalBlock(b, 0, 0); return Hex(h.Hash);
        }
    }

    static WebResponse Open(string address)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(address); r.UserAgent = "OldPricks-Launcher"; r.Timeout = 20000; r.ReadWriteTimeout = 30000;
        r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore); return r.GetResponse();
    }
    public static byte[] GetBytes(string address, int most)
    {
        using (var r = Open(address)) using (var s = r.GetResponseStream()) using (var m = new MemoryStream()) { var b = new byte[1 << 16]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > most) throw new IOException("too big"); } return m.ToArray(); }
    }
    public static string GetText(string address) { using (var r = Open(address)) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd(); }

    // finished pieces are kept in <sha>.tmp, so a broken download goes on where it stopped
    void Download(ModFile f, string work)
    {
        var tmp = Path.Combine(work, f.Sha + ".tmp"); var gz = Path.Combine(work, "piece.gz");
        using (var o = new FileStream(tmp, FileMode.OpenOrCreate, FileAccess.ReadWrite))
        {
            long start = 0; int next = 0; while (next < f.Parts.Count && start + f.Parts[next].Raw <= o.Length) { start += f.Parts[next].Raw; total -= f.Parts[next].Size; next++; }
            o.SetLength(start); o.Position = start;
            for (; next < f.Parts.Count; next++)
            {
                var p = f.Parts[next];
                for (int attempt = 1; ; attempt++)
                {
                    long before = done;
                    try { Piece(p, gz); break; }
                    catch (Exception ex) { if (Stop || attempt == 4 || !(ex is IOException || ex is WebException)) throw; done = before; Status = "Connection lost, trying again..."; for (int i = 0; i < 20 * attempt; i++) { Check(); Thread.Sleep(100); } }
                }
                using (var i = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress)) i.CopyTo(o, 1 << 20);
                start += p.Raw; if (o.Position != start) { o.SetLength(0); throw new InvalidDataException("damaged piece " + p.Name); }
                File.Delete(gz);
            }
        }
        Status = "Checking the download...";
        if (Hash(tmp) != f.Sha) { File.Delete(tmp); throw new InvalidDataException("damaged download: " + f.Path); }
    }

    void Piece(ModPart p, string file)
    {
        using (var r = Open(Source + "download/" + p.Tag + "/" + p.Name)) using (var s = r.GetResponseStream()) using (var o = File.Create(file)) using (var h = new SHA256Cng())
        {
            var b = new byte[1 << 16]; int n; long got = 0;
            while ((n = s.Read(b, 0, b.Length)) > 0)
            {
                Check(); o.Write(b, 0, n); h.TransformBlock(b, 0, n, b, 0); got += n; done += n; if (got > p.Size) break;
                double speed = done / 1e6 / Math.Max(1, (DateTime.Now - since).TotalSeconds);
                Status = "Downloading the mods\n" + done * 100 / Math.Max(1, total) + "%   " + Size(done) + " of " + Size(total) + "\n" + speed.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB/s";
            }
            h.TransformFinalBlock(b, 0, 0); if (got != p.Size || Hex(h.Hash) != p.Sha) throw new IOException("damaged piece " + p.Name);
        }
    }
}

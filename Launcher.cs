// OldPricks Launcher: starts SCUM through Steam with the options the mods need. 
// The mods wait in <SCUM>\OldPricks_Mods. PLAY moves that folder to Paks\~mods, after the game it is moved back, so a start from Steam is clean.
// Before that it keeps the mods up to date (Updater.cs), except in the offline mode.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
[assembly: System.Reflection.AssemblyTitle("OldPricks Launcher")]
[assembly: System.Reflection.AssemblyProduct("OldPricks Launcher")]
[assembly: System.Reflection.AssemblyDescription("Starts SCUM with the mods of the OldPricks server")]
[assembly: System.Reflection.AssemblyCompany("OldPricks")]
[assembly: System.Reflection.AssemblyCopyright("OldPricks 2026")]
[assembly: System.Reflection.AssemblyVersion("0.15.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.15.0.0")]

public static class Game
{
    public const string AppId = "513710", Options = "-fileopenlog -nobattleye";
    static readonly string[,] Packs = {
        { "Core", @"^OldPricks_Core_V.*\.pak$" }, { "Bases Main", @"^OldPricks_Bases_Main_V.*\.pak$" }, { "Bases Floors", @"^OldPricks_Bases_Floors_V.*\.pak$" }, { "Bases Walls", @"^OldPricks_Bases_Walls_V.*\.pak$" },
        { "Vehicles Cars", @"^OldPricks_Vehicles_Cars_V.*\.pak$" }, { "Vehicles Flying", @"^OldPricks_Vehicles_Flying_V.*\.pak$" }, { "Vehicles Motorcycles", @"^OldPricks_Vehicles_Motorcycles_V.*\.pak$" },
        { "System", @"^OldPricks_System_V.*\.pak$" }, { "CC (map)", @"^pakchunk900-.*\.pak$" }, { "CC (spawns)", @"^pakchunk910-.*\.pak$" } };

    static string steamExe;
    public static string SteamExe() { return steamExe ?? (steamExe = FindSteam()); }
    static string FindSteam()
    {
        var dirs = new[] {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string };
        return dirs.Where(d => !string.IsNullOrEmpty(d)).Select(d => Path.Combine(d.Replace('/', '\\'), "steam.exe")).FirstOrDefault(File.Exists);
    }

    public static string Folder(string steamExe)
    {
        if (steamExe == null) return null;
        var libs = new List<string> { Path.GetDirectoryName(steamExe) };
        var list = Path.Combine(libs[0], @"steamapps\libraryfolders.vdf");
        if (File.Exists(list))
            foreach (Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        foreach (var lib in libs)
        {
            var manifest = Path.Combine(lib, @"steamapps\appmanifest_" + AppId + ".acf");
            if (!File.Exists(manifest)) continue;
            var dir = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
            var game = Path.Combine(lib, @"steamapps\common", dir.Success ? dir.Groups[1].Value : "SCUM");
            if (Directory.Exists(game)) return game;
        }
        return null;
    }

    public static string Active(string game) { return Path.Combine(game, @"SCUM\Content\Paks\~mods"); }
    public static string Parked(string game) { return Path.Combine(game, "OldPricks_Mods"); }
    // on one drive only the path changes, so this takes a moment and works as a whole or not at all (for example while the game still uses the files)
    public static void Move(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        if (Directory.Exists(to))
        {
            if (Directory.EnumerateFileSystemEntries(to).Any()) throw new IOException("Mods are in two places, keep only one folder:\nOldPricks_Mods and Paks\\~mods");
            Directory.Delete(to);
        }
        Directory.Move(from, to);
    }

    // mods that are not ours: in the mods folder everything outside the approved list, in Paks everything that is not a file of SCUM itself
    public static List<string> Foreign(string game, HashSet<string> mine)
    {
        var found = new List<string>(); var pak = new Regex(@"\.(pak|sig|ucas|utoc)$", RegexOptions.IgnoreCase); var paks = Path.Combine(game, @"SCUM\Content\Paks");
        foreach (var mods in new[] { Parked(game), Active(game) }.Where(Directory.Exists))
            found.AddRange(Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Where(f => pak.IsMatch(f) && !(mine != null ? mine.Contains(f.Substring(mods.Length + 1)) : Updater.Ours.IsMatch(Path.GetFileName(f)))));
        if (Directory.Exists(paks))
        {
            found.AddRange(Directory.GetFiles(paks).Where(f => f.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(Path.GetFileName(f), @"^(pakchunk\d+.*-WindowsNoEditor|global.*)\.pak$", RegexOptions.IgnoreCase)));
            foreach (var d in Directory.GetDirectories(paks).Where(d => !string.Equals(d, Active(game), StringComparison.OrdinalIgnoreCase))) found.AddRange(Directory.GetFiles(d, "*", SearchOption.AllDirectories).Where(f => pak.IsMatch(f)));
        }
        return found;
    }
    // nothing is deleted: the files go to <SCUM>\Removed_Mods\<time>
    public static void Remove(string game, List<string> files)
    {
        var to = Path.Combine(game, "Removed_Mods", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
        foreach (var f in files) { var t = Path.Combine(to, f.Substring(game.Length).TrimStart('\\')); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Move(f, t); }
    }

    public static string Lines(IEnumerable<string> names) { return string.Concat(names.Select(n => "\n•  " + n)); }
    // empty text = every pack is there exactly once
    public static string ModProblem(string game)
    {
        var mods = Directory.Exists(Parked(game)) ? Parked(game) : Active(game);
        var files = Directory.Exists(mods) ? Directory.GetFiles(mods, "*.pak", SearchOption.AllDirectories).Select(Path.GetFileName).ToList() : new List<string>();
        var missing = new List<string>(); var twice = new List<string>();
        for (int i = 0; i < Packs.GetLength(0); i++)
        {
            var name = Packs[i, 0];
            int n = files.Count(f => Regex.IsMatch(f, Packs[i, 1], RegexOptions.IgnoreCase));
            if (n == 0) missing.Add(name); else if (n > 1) twice.Add(name);
        }
        twice.AddRange(files.Where(f => Regex.IsMatch(f, @"^OldPricks_(Main|Bases|Vehicles)_V", RegexOptions.IgnoreCase)));       // the big packs before V15.305
        if (missing.Count == Packs.GetLength(0) && twice.Count == 0) return "OldPricks mods are not installed";
        if (missing.Count > 0) return "Missing packs:" + Lines(missing) + (twice.Count > 0 ? "\n\nOld packs:" + Lines(twice) : "");
        return twice.Count > 0 ? "Two versions at once, remove the older one:" + Lines(twice) : "";
    }

    public static bool Running() { var all = Process.GetProcessesByName("SCUM"); foreach (var p in all) p.Dispose(); return all.Length > 0; }
    public static ProcessStartInfo Command(string steamExe) { return new ProcessStartInfo(steamExe, "-applaunch " + AppId + " " + Options) { UseShellExecute = false }; }
}

// logo and texts are inside the exe; news.txt, server.txt and background.jpg are read from the GitHub repository at every start
public static class Files
{
    public static string Source = "https://raw.githubusercontent.com/Nellvoh/OldPricks-Mods/main/", NewsText = Built("news.txt"), Server = Built("server.txt");
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OldPricks Launcher");
    public static string Background { get { return Path.Combine(Folder, "background.jpg"); } }
    // the last picture is kept in Folder, so it is there at once and without internet; returns true if a new one came
    public static bool RefreshBackground()
    {
        try
        {
            var now = Updater.GetBytes(Source + "background.jpg", 10000000); if (File.Exists(Background) && File.ReadAllBytes(Background).SequenceEqual(now)) return false;
            using (Image.FromStream(new MemoryStream(now))) { }          // not a picture: keep the old one
            Directory.CreateDirectory(Folder); File.WriteAllBytes(Background, now); return true;
        }
        catch (Exception) { return false; }
    }
    public static Stream Open(string name) { return typeof(Files).Assembly.GetManifestResourceStream(name); }
    public static string Built(string name) { using (var r = new StreamReader(Open(name))) return r.ReadToEnd(); }
    public static string[] ServerLines() { return Server.Split('\n').Select(x => x.Trim()).ToArray(); }
    public static void Refresh()
    {
        try { var s = Updater.GetText(Source + "server.txt"); if (Regex.IsMatch(s, @"^[\w.\-]+:\d+\s")) Server = s; } catch (Exception) { }
        try { var n = Updater.GetText(Source + "news.txt"); if (n.TrimStart().StartsWith("#")) NewsText = n; } catch (Exception) { }
    }
}

// restarts of the server: line "restart 00:00 04:00 ..." of server.txt in Polish time, shown in the time of the player
public static class Restart
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time");
    // all restarts from yesterday to tomorrow, UTC
    static List<DateTime> All(DateTime utc)
    {
        var line = Files.ServerLines().Concat(Files.Built("server.txt").Split('\n')).FirstOrDefault(x => x.StartsWith("restart ")) ?? ""; var day = TimeZoneInfo.ConvertTimeFromUtc(utc, Zone).Date;
        return (from Match m in Regex.Matches(line, @"\b([01]\d|2[0-3]):([0-5]\d)\b") from d in new[] { -1, 0, 1 }
                let at = day.AddDays(d).AddHours(int.Parse(m.Groups[1].Value)).AddMinutes(int.Parse(m.Groups[2].Value)) where !Zone.IsInvalidTime(at) select TimeZoneInfo.ConvertTimeToUtc(at, Zone)).OrderBy(x => x).ToList();
    }
    public static string Times(DateTime utc)
    {
        var t = All(utc).Where(x => x > utc && x <= utc.AddDays(1)).Select(x => x.ToLocalTime().ToString("HH\\:mm")).Distinct().OrderBy(x => x).ToList();
        return string.Join("\n", Enumerable.Range(0, (t.Count + 1) / 2).Select(i => t[i] + (i + (t.Count + 1) / 2 < t.Count ? "        " + t[i + (t.Count + 1) / 2] : "")));
    }
    // minutes to the next one, -1 = unknown
    public static int Next(DateTime utc) { var n = All(utc).Where(x => x > utc).Take(1).ToList(); return n.Count == 0 ? -1 : (int)Math.Ceiling((n[0] - utc).TotalMinutes); }
    public static bool Now(DateTime utc) { return All(utc).Any(x => x <= utc && utc < x.AddMinutes(10)); }
}

public class News { public string Version = "", Date = ""; public List<string> Lines = new List<string>();
    // "# version | date" starts an entry, every other line is one change; the newest entry stands first
    public static List<News> Load(string text)
    {
        var all = new List<News>();
        foreach (var line in text.Split('\n').Select(x => x.Trim()).Where(x => x != ""))
            if (line[0] == '#') { var p = line.TrimStart('#').Split('|'); all.Add(new News { Version = p[0].Trim(), Date = p.Length > 1 ? p[1].Trim() : "" }); }
            else if (all.Count > 0) all[all.Count - 1].Lines.Add(line);
        return all.Take(10).ToList();
    }
}

// a panel that lets the background picture through without flicker
public class Glass : Panel
{
    public Color Border = Color.Empty;
    public Glass() { DoubleBuffered = true; BackColor = Color.Transparent; }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); if (!Border.IsEmpty) ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Border, 2, ButtonBorderStyle.Solid, Border, 2, ButtonBorderStyle.Solid, Border, 2, ButtonBorderStyle.Solid, Border, 2, ButtonBorderStyle.Solid); }
}

public class MainForm : Form
{
    static readonly Color Back = Color.FromArgb(17, 19, 22), Card = Color.FromArgb(27, 30, 34), CardGlass = Color.FromArgb(215, 20, 22, 26), Yellow = Color.FromArgb(255, 192, 20), Grey = Color.FromArgb(160, 163, 166), Green = Color.FromArgb(125, 185, 90), Red = Color.FromArgb(235, 110, 85);
    const int Bar = 36;        // own title bar and scroll bar: always dark, whatever Windows is set to
    readonly Label modLine = new Label(); readonly Button play = new Button(); readonly Panel news = new Glass(), list = new Glass(), track = new Panel(), thumb = new Panel(); readonly Timer timer = new Timer { Interval = 1000 }, serverTimer = new Timer { Interval = 60000 }; readonly Label serverState = new Label(), serverInfo = new Label(), serverName = new Label(), serverMode = new Label(), restartTimes = new Label(), restartNext = new Label(), newsHead = Head("Latest changes", 250, 700), serverHead = Head("Server", 970, 210);
    readonly Label offline = new Label(); readonly ToolTip tip = new ToolTip { AutoPopDelay = 30000 }; static readonly string OfflineFile = Path.Combine(Files.Folder, "offline.txt"); Updater updater; bool upToDate; long toDownload = -1; int serverCheck; HashSet<string> mine; bool foreign; string updateError; DateTime nextCheck = DateTime.MinValue;
    readonly string steam; string error; bool canPlay; bool closeAfterGame; DateTime started = DateTime.MinValue; Point grab; int grabY;

    public MainForm()
    {
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = "OldPricks Launcher"; ClientSize = new Size(1200, 640 + Bar); BackColor = Back; ForeColor = Color.White; Font = new Font("Segoe UI", 11f);
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
        var bar = new Panel { Bounds = new Rectangle(0, 0, 1200, Bar), BackColor = Card }; var title = new Label { Text = Text, ForeColor = Grey, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(20, 0, 600, Bar) };
        foreach (Control c in new Control[] { bar, title }) { c.MouseDown += (s, e) => { grab = e.Location; }; c.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y); }; }
        bar.Controls.AddRange(new Control[] { title, BarButton("—", 1104, Color.FromArgb(55, 59, 64), delegate { WindowState = FormWindowState.Minimized; }), BarButton("✕", 1152, Color.FromArgb(190, 50, 40), delegate { Close(); }) });
        // left: logo, state of the mods, start button
        var logo = new PictureBox { Bounds = new Rectangle(20, Bar + 20, 100, 100), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Image = Image.FromStream(Files.Open("logo.png")) };
        modLine.Bounds = new Rectangle(15, Bar + 270, 220, 230); modLine.TextAlign = ContentAlignment.BottomCenter; modLine.BackColor = Color.Transparent; DoubleBuffered = true;
        play.Bounds = new Rectangle(20, Bar + 545, 210, 75); play.Font = new Font("Segoe UI", 20f, FontStyle.Bold); play.FlatStyle = FlatStyle.Flat; play.FlatAppearance.BorderSize = 0; play.Click += delegate { Play(); };
        offline.Bounds = new Rectangle(20, Bar + 508, 210, 30); offline.TextAlign = ContentAlignment.MiddleCenter; offline.BackColor = Color.Transparent; offline.Cursor = Cursors.Hand; offline.Click += delegate { SwitchOffline(); };
        // middle: list of changes, 250 px from both sides
        news.Bounds = new Rectangle(250, Bar + 65, 700, 555); track.Bounds = new Rectangle(692, 0, 8, 555); track.BackColor = Card; thumb.BackColor = Color.FromArgb(90, 95, 101); track.Controls.Add(thumb); news.Controls.Add(track); news.Controls.Add(list);
        thumb.MouseDown += (s, e) => { grabY = e.Y; }; thumb.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left && track.Height > thumb.Height) ScrollTo((int)((long)(thumb.Top + e.Y - grabY) * (list.Height - news.Height) / (track.Height - thumb.Height))); };
        // right: the server
        var box = new Glass { Bounds = new Rectangle(970, Bar + 65, 210, 170), BackColor = CardGlass, Border = Yellow }; box.Controls.Add(serverName); box.Controls.Add(serverMode); box.Controls.Add(serverState); box.Controls.Add(serverInfo);
        serverName.Bounds = new Rectangle(5, 10, 200, 32); serverName.Font = new Font("Segoe UI", 16f, FontStyle.Bold); serverMode.Bounds = new Rectangle(5, 42, 200, 24); serverName.UseMnemonic = serverMode.UseMnemonic = false; serverName.BackColor = serverMode.BackColor = Color.Transparent; serverState.Bounds = new Rectangle(5, 78, 200, 30); serverState.Font = new Font("Segoe UI", 13f, FontStyle.Bold); serverInfo.Bounds = new Rectangle(5, 111, 200, 50); serverInfo.ForeColor = Grey; serverState.BackColor = serverInfo.BackColor = Color.Transparent;
        // below it: link to Discord, the address is the fourth line of server.txt
        var discord = new Button { Text = "  Join our Discord", Bounds = new Rectangle(970, Bar + 250, 210, 52), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(88, 101, 242), Font = new Font("Segoe UI", 11f, FontStyle.Bold), Cursor = Cursors.Hand, TextImageRelation = TextImageRelation.ImageBeforeText };
        discord.FlatAppearance.BorderSize = 0; discord.FlatAppearance.MouseOverBackColor = Color.FromArgb(113, 125, 250); discord.Click += delegate { OpenDiscord(); };
        Load += delegate { using (var i = Image.FromStream(Files.Open("discord.png"))) discord.Image = new Bitmap(i, discord.Height / 2, discord.Height / 2); };
        // below Discord: restarts of the server
        var restarts = new Glass { Bounds = new Rectangle(970, Bar + 317, 210, 178), BackColor = CardGlass, Border = Yellow };
        restarts.Controls.Add(new Label { Text = "Restart schedule", Font = new Font("Segoe UI", 13f, FontStyle.Bold), BackColor = Color.Transparent, TextAlign = ContentAlignment.TopCenter, Bounds = new Rectangle(5, 10, 200, 28) });
        restarts.Controls.Add(new Label { Text = "your local time", ForeColor = Grey, Font = new Font("Segoe UI", 9f), BackColor = Color.Transparent, TextAlign = ContentAlignment.TopCenter, Bounds = new Rectangle(5, 38, 200, 20) });
        restartTimes.Bounds = new Rectangle(5, 64, 200, 72); restartNext.Bounds = new Rectangle(5, 142, 200, 26); restartTimes.TextAlign = restartNext.TextAlign = ContentAlignment.TopCenter; restartTimes.BackColor = restartNext.BackColor = Color.Transparent; restarts.Controls.Add(restartTimes); restarts.Controls.Add(restartNext);
        serverTimer.Tick += delegate { if (WindowState != FormWindowState.Minimized) CheckServer(); };
        serverHead.TextAlign = serverName.TextAlign = serverMode.TextAlign = serverState.TextAlign = serverInfo.TextAlign = ContentAlignment.TopCenter;
        Controls.AddRange(new Control[] { bar, logo, modLine, offline, play, newsHead, news, serverHead, box, discord, restarts }); AcceptButton = play;
        steam = Game.SteamExe(); timer.Tick += delegate { ShowState(); }; Activated += delegate { ShowState(); }; ShowState(); timer.Start();
    }
    // a window without the Windows frame: shadow, and minimising by a click on the task bar
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.Style |= 0x20000; p.ClassStyle |= 0x20000; return p; } }
    static Button BarButton(string text, int x, Color over, EventHandler click)
    {
        var b = new Button { Text = text, Bounds = new Rectangle(x, 0, 48, Bar), FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Color.White, TabStop = false, Font = new Font("Segoe UI", 10f) };
        b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = over; b.Click += click; return b;
    }
    void ScrollTo(int top)
    {
        int free = Math.Max(0, list.Height - news.Height); top = Math.Max(0, Math.Min(free, top)); list.Top = -top; track.Visible = free > 0;
        if (free > 0) { thumb.Height = Math.Max(track.Width * 4, track.Height * news.Height / list.Height); thumb.Top = (int)((long)top * (track.Height - thumb.Height) / free); }
    }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(-list.Top - e.Delta * Font.Height / 30); }

    static Label Head(string text, int x, int w) { return new Label { Text = text, Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = Yellow, BackColor = Color.Transparent, Bounds = new Rectangle(x, Bar + 22, w, 34) }; }

    protected override void OnLoad(EventArgs e) { base.OnLoad(e); thumb.Width = track.Width; FillBackground(); FillNews(); ActiveControl = play; CheckServer(); serverTimer.Start(); RefreshTexts(); }
    async void RefreshTexts()
    {
        string news = Files.NewsText, server = Files.Server; await Task.Run((Action)Files.Refresh); if (IsDisposed) return;
        if (Files.NewsText != news) FillNews(); if (Files.Server != server) CheckServer();
        bool picture = await Task.Run((Func<bool>)Files.RefreshBackground); if (picture && !IsDisposed) { FillBackground(); Invalidate(true); }
    }

    static string DiscordLink() { return Files.ServerLines().FirstOrDefault(x => x.StartsWith("https://discord.gg/")); }
    void OpenDiscord()
    {
        try { using (Process.Start(new ProcessStartInfo(DiscordLink()) { UseShellExecute = true })) { } }
        catch (Exception ex) { error = "Cannot open the Discord link: " + ex.Message; ShowState(); }
    }

    // server.txt = address:port, second line = name of the server, third = small line below it. Only opens a connection to the game port and closes it: works = online. Nothing is sent.
    async void CheckServer()
    {
        string address = ""; int number = ++serverCheck;       // only the newest check may show its result
        try
        {
            var lines = Files.ServerLines(); serverName.Text = lines.Length > 1 ? lines[1].Trim() : ""; serverMode.Text = lines.Length > 2 ? lines[2].Trim() : ""; address = lines[0].Trim(); var p = address.Split(':'); int port = int.Parse(p[1]);
            if (serverState.Text == "") { serverState.Text = "Checking..."; serverState.ForeColor = Grey; serverInfo.Text = address; }
            using (var c = new TcpClient())
            {
                var watch = Stopwatch.StartNew(); var connect = c.ConnectAsync(p[0], port); bool online = await Task.WhenAny(connect, Task.Delay(4000)) == connect && !connect.IsFaulted; long ms = watch.ElapsedMilliseconds;
                if (!online) { var ignore = connect.ContinueWith(x => x.Exception, TaskContinuationOptions.OnlyOnFaulted); }
                if (IsDisposed || number != serverCheck) return;
                bool restart = !online && Restart.Now(DateTime.UtcNow);
                serverState.Text = online ? "●  Online" : restart ? "●  Restarting" : "●  Offline"; serverState.ForeColor = online ? Green : restart ? Yellow : Red; serverInfo.Text = address + (online ? "\nPing: " + ms + " ms" : restart ? "\nBack in a few minutes" : "\nNo answer");
            }
        }
        catch (Exception) { if (IsDisposed || number != serverCheck) return; serverState.Text = "No data"; serverState.ForeColor = Grey; serverInfo.Text = address; }
    }

    // background.jpg fills the window, darkened so the text stays readable; plain dark until it is downloaded
    void FillBackground()
    {
        if (!File.Exists(Files.Background)) return;
        try
        {
            using (var picture = Image.FromStream(new MemoryStream(File.ReadAllBytes(Files.Background))))
            {
                var all = ClientRectangle; var b = new Bitmap(all.Width, all.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                float k = Math.Max((float)all.Width / picture.Width, (float)all.Height / picture.Height), w = picture.Width * k, h = picture.Height * k;
                using (var g = Graphics.FromImage(b)) using (var dark = new SolidBrush(Color.FromArgb(120, 10, 12, 15)))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(picture, (all.Width - w) / 2, (all.Height - h) / 2, w, h); g.FillRectangle(dark, all);
                }
                BackgroundImageLayout = ImageLayout.None; BackgroundImage = b;
            }
        }
        catch (Exception) { }
    }

    // built after scaling, so the text is measured with the real sizes
    void FillNews()
    {
        List<News> all;
        try { all = News.Load(Files.NewsText); } catch (Exception ex) { all = new List<News> { new News { Version = "Cannot read the list of changes", Lines = { ex.Message } } }; }
        int pad = Font.Height * 3 / 4, y = 0, w = track.Left - pad / 2; var bold = new Font(Font.FontFamily, 13f, FontStyle.Bold);
        list.SuspendLayout(); while (list.Controls.Count > 0) list.Controls[0].Dispose();
        foreach (var n in all)
        {
            var card = new Glass { BackColor = CardGlass }; int inner = w - 2 * pad, h = pad, dateW = TextRenderer.MeasureText(n.Date + "  ", Font).Width;
            card.Controls.Add(new Label { BackColor = Color.Transparent, Text = n.Version, Font = bold, Bounds = new Rectangle(pad, h, inner - dateW, bold.Height + 2) });
            card.Controls.Add(new Label { BackColor = Color.Transparent, Text = n.Date, ForeColor = Grey, TextAlign = ContentAlignment.MiddleRight, Bounds = new Rectangle(pad + inner - dateW, h, dateW, bold.Height + 2) });
            h += bold.Height + pad / 2;
            foreach (var line in n.Lines)
            {
                int th = TextRenderer.MeasureText(line, Font, new Size(inner - pad, 0), TextFormatFlags.WordBreak).Height + 4; card.Controls.Add(new Label { BackColor = Color.Transparent, Text = "•", Bounds = new Rectangle(pad, h, pad, th) });
                card.Controls.Add(new Label { BackColor = Color.Transparent, Text = line, ForeColor = Color.FromArgb(220, 222, 224), UseMnemonic = false, Bounds = new Rectangle(2 * pad, h, inner - pad, th) }); h += th;
            }
            card.Bounds = new Rectangle(0, y, w, h + pad); list.Controls.Add(card); y += card.Height + pad;
        }
        list.Bounds = new Rectangle(0, 0, w, Math.Max(0, y - pad)); list.ResumeLayout(); ScrollTo(0);
    }

    void ShowRestart()
    {
        var now = DateTime.UtcNow; int m = Restart.Next(now); bool soon = m >= 0 && m <= 15; restartTimes.Text = Restart.Times(now);
        restartNext.Text = Restart.Now(now) ? "Restarting now" : m < 0 ? "" : "Next in " + (m >= 60 ? m / 60 + " h " : "") + m % 60 + " min"; restartNext.ForeColor = soon || Restart.Now(now) ? Red : Yellow;
    }

    void ShowState()
    {
        ShowRestart();
        bool running = Game.Running(); if (running && started != DateTime.MinValue) { started = DateTime.MinValue; closeAfterGame = true; }      // started by PLAY: tidy up and close after the game
        bool waiting = !running && (DateTime.Now - started).TotalSeconds < 45;
        bool isOffline = File.Exists(OfflineFile); offline.Text = (isOffline ? "☑" : "☐") + "  Offline mode"; offline.ForeColor = isOffline ? Yellow : Grey;
        canPlay = steam != null && !running && !waiting && updater == null; bool download = !isOffline && toDownload >= 0;
        foreign = false;
        play.Text = updater != null ? (toDownload >= 0 ? "UPDATING" : "CHECKING") : running ? "IN GAME" : waiting ? "START..." : download ? "DOWNLOAD" : "PLAY"; play.Cursor = canPlay ? Cursors.Hand : Cursors.Default;
        play.BackColor = canPlay ? Yellow : Color.FromArgb(60, 63, 67); play.ForeColor = canPlay ? Color.Black : Grey; play.FlatAppearance.MouseOverBackColor = canPlay ? Color.FromArgb(255, 210, 80) : play.BackColor; play.FlatAppearance.MouseDownBackColor = play.BackColor;
        try
        {
            var game = Game.Folder(steam);
            if (steam == null) { Say("Steam not found", Red); return; }
            if (game == null) { Say("SCUM not found in Steam", Red); return; }
            if (Busy(running))
            {
                if (Directory.Exists(Game.Active(game))) { Say(KeepOpen, Yellow); return; }
                if (running) { Say("The game runs without mods", Grey); return; }
            }
            else
            {
                try { Game.Move(Game.Active(game), Game.Parked(game)); }
                catch (Exception ex) { Say("Cannot move the mods out of the game yet: " + ex.Message, Red); return; }
                if (closeAfterGame) { Close(); return; }
            }
            if (error != null) { Say(error, Red); return; }
            if (updater != null) { Say(updater.Status, Yellow); return; }
            if (!running && !isOffline && !upToDate && DateTime.Now >= nextCheck && toDownload < 0 && IsHandleCreated) { Update(game, false); return; }
            if (!running && download) { Say((updateError == null ? "" : "Download failed, try again\n\n") + "New mods available: " + Updater.Size(toDownload) + "\nor play in offline mode", Yellow, updateError ?? ""); return; }
            var strange = running || isOffline || Busy(running) ? new List<string>() : Game.Foreign(game, mine);
            if (strange.Count > 0)
            {
                foreign = true; play.Text = "REMOVE";
                Say("Unapproved mods found: " + strange.Count + "\n\nThey make the game unstable and must be uninstalled before you play.\n\nREMOVE moves them to the folder SCUM\\Removed_Mods", Yellow, "Unapproved mods:" + Game.Lines(strange.Select(Path.GetFileName))); return;
            }
            var problem = upToDate && !isOffline ? "" : Game.ModProblem(game); if (problem != "") Say(problem.StartsWith("OldPricks mods") ? "Mods are not installed" : isOffline ? "Outdated mods\nOffline mode is on" : "Outdated mods\nUpdate or play offline", Yellow, problem + (updateError == null ? "" : "\n\n" + updateError));
            else if (isOffline) Say("Mods: complete\nNo updates in offline mode", Green);
            else if (updateError != null) Say("Mods: complete\nUpdate server not available", Yellow, updateError);
            else Say(upToDate ? "Mods: up to date" : "Mods: complete", Green);
        }
        catch (Exception ex) { Say("Cannot check the game files: " + ex.Message, Red); }
    }
    async void Update(string game, bool install)
    {
        var u = updater = new Updater(); updateError = null; ShowState();
        try { long left = await Task.Run(() => u.Run(Game.Parked(game), Path.Combine(game, "OldPricks_Download"), install)); toDownload = left; upToDate = left < 0; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { updateError = "Update not possible: " + ex.Message; nextCheck = DateTime.Now.AddMinutes(2); }
        updater = null; if (u.Mine != null) mine = u.Mine; if (IsDisposed) return;
        ShowState();
    }
    void SwitchOffline()
    {
        try { if (File.Exists(OfflineFile)) File.Delete(OfflineFile); else { Directory.CreateDirectory(Path.GetDirectoryName(OfflineFile)); File.WriteAllText(OfflineFile, "delete this file to get updates again"); if (updater != null) updater.Stop = true; } nextCheck = DateTime.MinValue; error = null; }
        catch (Exception ex) { error = "Cannot save the offline mode: " + ex.Message; }
        ShowState();
    }

    // the game runs or Steam may still be starting it: the mods stay where they are
    bool Busy(bool running) { return running || (DateTime.Now - started).TotalSeconds < 180; }
    const string KeepOpen = "KEEP THIS LAUNCHER OPEN\n\nAfter the game it takes the mods out of the game folder and closes by itself.\n\nEnding it early can cause a PAK file error. It does not lower your FPS.";

    // closing during the game only minimises: the launcher moves the mods back after the game and then closes itself
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        var game = Game.Folder(steam);
        if (e.CloseReason == CloseReason.UserClosing && Busy(Game.Running()) && game != null && Directory.Exists(Game.Active(game))) { e.Cancel = true; closeAfterGame = true; WindowState = FormWindowState.Minimized; }
    }

    // details = shown when the mouse rests on the text
    void Say(string text, Color c, string details = "") { modLine.Text = text; modLine.ForeColor = c; if (tip.GetToolTip(modLine) != details) tip.SetToolTip(modLine, details); }

    void Play()
    {
        if (!canPlay) return;
        var button = play.Text; var game = Game.Folder(steam); error = null; closeAfterGame = false;
        if (game != null && toDownload >= 0 && !File.Exists(OfflineFile) && !Directory.Exists(Game.Active(game))) { Update(game, true); return; }
        ShowState();       // looks for unapproved mods once more, right before the start
        if (foreign)
        {
            if (button == "REMOVE") try { Game.Remove(game, Game.Foreign(game, mine)); } catch (Exception ex) { error = "Cannot remove the mods: " + ex.Message; }
            ShowState(); return;
        }
        if (!canPlay) return;
        try { if (game != null) Game.Move(Game.Parked(game), Game.Active(game)); }
        catch (Exception ex) { error = "Cannot prepare the mods: " + ex.Message; ShowState(); return; }
        try { using (Process.Start(Game.Command(steam))) { } started = DateTime.Now; }
        catch (Exception ex) { error = "Could not start Steam: " + ex.Message; }
        ShowState();
    }

    [STAThread]
    static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm()); }
}
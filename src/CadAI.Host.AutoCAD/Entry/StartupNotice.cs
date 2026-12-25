using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;

namespace CadAI.Host.AutoCAD
{
    /// <summary>单个 Release 的展示信息（纯文本条目）。</summary>
    public sealed class NoticeUpdateInfo
    {
        public string Version = "";
        public string ReleasedAt = "";
        public string Title = "";
        public List<string> Notes = new List<string>();
        public string DownloadUrl = "";
        public string NotesUrl = "";
    }

    public sealed class NoticeConfig
    {
        public string AppName = "";
        public string ProductSlug = "";
        public string Repo = "";
        public string Subtitle = "";
        public string Description = "";
        public string CurrentVersion = "";
        public string GiteeUrl = "";
        public string BaiduUrl = "https://pan.baidu.com/s/1iJSH0z4QNAA484NPdoNZqA?pwd=dnwm";
        public string LicenseName = "GPL-3.0 License";
        public string LicenseUrl = "https://www.gnu.org/licenses/gpl-3.0.html";
        public string Author = "zly258 (zhangly1403)";
        public string Email = "zhangly1403@qq.com";
        public string QrPath = "";
        public string SponsorUrl = "https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377";
        public string CreatorUrl = "https://ifdian.net/a/zhangly1403";
    }

    /// <summary>
    /// 通用启动提示服务（C# / WPF，柔和原生风格）：
    ///  * 启动后异步检查 GitHub 最新 Release；
    ///  * 首次显示赞助提示，之后每 7 天最多一次；勾选不再显示后永久关闭赞助提示；
    ///  * 有新版本时在同一窗口显示更新区（前 3 条摘要，可展开滚动查看全部）；
    ///  * 状态写入 %AppData%&lt;Product&gt;\startup-notice.json，零额外依赖，兼容 net48 / net8。
    /// </summary>
    public static class StartupNotice
    {
        public const string SponsorDontShowKey = "sponsor_dont_show";
        public const string UpdateCheckEnabledKey = "update_check_enabled";
        public const string LastSponsorShownKey = "last_sponsor_shown_utc";
        public const string LastCheckKey = "last_update_check_utc";
        public const string SkippedVersionKey = "skipped_version";
        public const string LastNotifiedVersionKey = "last_update_notified_version";
        public const string LastNotifiedUtcKey = "last_update_notified_utc";

        private const long SponsorIntervalSeconds = 7L * 86400L;
        private const long CheckCacheSeconds = 24L * 3600L;
        private const long UpdateRepromptSeconds = 24L * 3600L;

        public static NoticeConfig Config = new NoticeConfig();
        private static readonly object SyncRoot = new object();
        private static int _started;

        // ---------- 状态读写 ----------
        private static string StateFolder
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(root, string.IsNullOrEmpty(Config.ProductSlug) ? Config.AppName : Config.ProductSlug);
            }
        }

        private static string StateFile { get { return Path.Combine(StateFolder, "startup-notice.json"); } }

        private static Dictionary<string, string> LoadState()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(StateFile)) return map;
                string json = File.ReadAllText(StateFile, Encoding.UTF8);
                foreach (Match m in Regex.Matches(json, "\"([^\"]+)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                {
                    map[m.Groups[1].Value] = Unescape(m.Groups[2].Value);
                }
            }
            catch { }
            return map;
        }

        private static void SaveState(Dictionary<string, string> map)
        {
            try
            {
                Directory.CreateDirectory(StateFolder);
                var sb = new StringBuilder();
                sb.Append("{\n");
                bool first = true;
                foreach (var kv in map)
                {
                    if (!first) sb.Append(",\n");
                    first = false;
                    sb.Append("  \"").Append(Escape(kv.Key)).Append("\": \"").Append(Escape(kv.Value ?? "")).Append('"');
                }
                sb.Append("\n}\n");
                File.WriteAllText(StateFile, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private static string GetStr(Dictionary<string, string> map, string key, string fallback)
        {
            string v;
            return map.TryGetValue(key, out v) && v != null ? v : fallback;
        }

        private static bool GetBool(Dictionary<string, string> map, string key, bool fallback)
        {
            string v = GetStr(map, key, null);
            if (v == null) return fallback;
            return v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1";
        }

        private static long GetLong(Dictionary<string, string> map, string key)
        {
            long n;
            return long.TryParse(GetStr(map, key, "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        public static string GetStateFilePath() { return StateFile; }

        public static long GetLastCheckUtc() { return GetLong(LoadState(), LastCheckKey); }

        public static bool UpdateCheckEnabled
        {
            get { return GetBool(LoadState(), UpdateCheckEnabledKey, true); }
            set
            {
                lock (SyncRoot)
                {
                    var map = LoadState();
                    map[UpdateCheckEnabledKey] = value ? "true" : "false";
                    if (value) map[LastCheckKey] = "0";
                    SaveState(map);
                }
            }
        }

        public static bool SponsorDontShow
        {
            get { return GetBool(LoadState(), SponsorDontShowKey, false); }
            set
            {
                lock (SyncRoot)
                {
                    var map = LoadState();
                    map[SponsorDontShowKey] = value ? "true" : "false";
                    if (!value) map[LastSponsorShownKey] = "0";
                    SaveState(map);
                }
            }
        }

        /// <summary>供“跳过此版本”在更新窗口外直接记录。</summary>
        public static void SkipVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return;
            lock (SyncRoot)
            {
                var map = LoadState();
                map[SkippedVersionKey] = version.Trim();
                SaveState(map);
            }
        }

        // ---------- 版本比较与 Release 解析 ----------
        private static readonly Regex SemVerRe = new Regex(@"^\s*[vV]?(\d+(?:\.\d+)*)(?:-([0-9A-Za-z.\-]+))?", RegexOptions.Compiled);

        private static int[] ParseNumeric(string text, out string pre)
        {
            pre = null;
            if (string.IsNullOrEmpty(text)) return null;
            Match m = SemVerRe.Match(text);
            if (!m.Success) return null;
            string[] parts = m.Groups[1].Value.Split('.');
            int[] nums = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out nums[i])) return null;
            }
            if (m.Groups[2].Success) pre = m.Groups[2].Value;
            return nums;
        }

        public static bool IsNewerVersion(string remote, string local)
        {
            string rp, lp;
            int[] r = ParseNumeric(remote, out rp);
            int[] l = ParseNumeric(local, out lp);
            if (r == null || l == null) return false;
            int n = Math.Max(r.Length, l.Length);
            for (int i = 0; i < n; i++)
            {
                int rv = i < r.Length ? r[i] : 0;
                int lv = i < l.Length ? l[i] : 0;
                if (rv != lv) return rv > lv;
            }
            if (rp == null && lp == null) return false;
            if (rp == null) return true;
            if (lp == null) return false;
            return string.CompareOrdinal(rp, lp) > 0;
        }

        private static string NormalizeVersion(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return "";
            string t = tag.Trim();
            if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t.Substring(1);
            return t;
        }

        private static string HttpGet(string url, string userAgent, string accept)
        {
#if NET8_0_OR_GREATER
            using (var handler = new System.Net.Http.HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            })
            using (var client = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd(accept);
                using (var resp = client.GetAsync(url).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                }
            }
#else
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = userAgent;
                req.Accept = accept;
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return null;
                    using (Stream stream = resp.GetResponseStream())
                    {
                        if (stream == null) return null;
                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                            return reader.ReadToEnd();
                    }
                }
            }
            catch { return null; }
#endif
        }

        /// <summary>提取顶层 JSON 字符串字段（不依赖第三方 JSON 库）。</summary>
        private static string ExtractTopLevelString(string json, string field)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int depth = 0;
            int i = 0;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '{' || ch == '[') { depth++; i++; continue; }
                if (ch == '}' || ch == ']') { depth--; i++; continue; }
                if (ch != '"') { i++; continue; }
                int start = i + 1;
                i++;
                var sb = new StringBuilder();
                while (i < json.Length)
                {
                    char c = json[i];
                    if (c == '\\' && i + 1 < json.Length)
                    {
                        char e = json[i + 1];
                        if (e == 'n') sb.Append('\n');
                        else if (e == 'r') sb.Append('\r');
                        else if (e == 't') sb.Append('\t');
                        else if (e == 'u' && i + 5 < json.Length)
                        {
                            int code;
                            if (int.TryParse(json.Substring(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                        else sb.Append(e);
                        i += 2;
                        continue;
                    }
                    if (c == '"')
                    {
                        i++;
                        break;
                    }
                    sb.Append(c);
                    i++;
                }
                string token = sb.ToString();
                if (depth == 1)
                {
                    int j = i;
                    while (j < json.Length && char.IsWhiteSpace(json[j])) j++;
                    if (j < json.Length && json[j] == ':')
                    {
                        if (string.Equals(token, field, StringComparison.Ordinal))
                        {
                            j++;
                            while (j < json.Length && char.IsWhiteSpace(json[j])) j++;
                            if (j < json.Length && json[j] == '"')
                            {
                                // 解析值字符串
                                j++;
                                var val = new StringBuilder();
                                while (j < json.Length)
                                {
                                    char vc = json[j];
                                    if (vc == '\\' && j + 1 < json.Length)
                                    {
                                        char ve = json[j + 1];
                                        if (ve == 'n') val.Append('\n');
                                        else if (ve == 'r') val.Append('\r');
                                        else if (ve == 't') val.Append('\t');
                                        else if (ve == 'u' && j + 5 < json.Length)
                                        {
                                            int code;
                                            if (int.TryParse(json.Substring(j + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                                val.Append((char)code);
                                            j += 4;
                                        }
                                        else val.Append(ve);
                                        j += 2;
                                        continue;
                                    }
                                    if (vc == '"') break;
                                    val.Append(vc);
                                    j++;
                                }
                                return val.ToString();
                            }
                            return null;
                        }
                    }
                }
            }
            return null;
        }

        private static readonly Regex HtmlTagRe = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex MdLinkRe = new Regex(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled);
        private static readonly Regex MdDecoRe = new Regex(@"[`*_~]+", RegexOptions.Compiled);
        private static readonly Regex BulletRe = new Regex(@"^[-•+]\s+", RegexOptions.Compiled);
        private static readonly Regex NumRe = new Regex(@"^\d+[.)]\s+", RegexOptions.Compiled);
        private static readonly Regex SpaceRe = new Regex(@"\s+", RegexOptions.Compiled);

        public static List<string> CleanReleaseNotes(string body)
        {
            var notes = new List<string>();
            if (string.IsNullOrEmpty(body)) return notes;
            string text = WebUtility.HtmlDecode(HtmlTagRe.Replace(body, ""));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("```")) continue;
                bool onlyTable = true;
                foreach (char ch in line)
                {
                    if (ch != '|' && ch != '-' && ch != ':' && ch != ' ') { onlyTable = false; break; }
                }
                if (onlyTable) continue;
                line = line.TrimStart('#').Trim();
                line = MdLinkRe.Replace(line, "$1");
                line = MdDecoRe.Replace(line, "");
                line = BulletRe.Replace(line, "");
                line = NumRe.Replace(line, "");
                line = SpaceRe.Replace(line, " ").Trim();
                if (line.Length < 4) continue;
                if (line == "---" || line == "***") continue;
                if (line.IndexOf("简体中文", StringComparison.Ordinal) >= 0 &&
                    line.IndexOf("English", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (line.StartsWith("|") || line.Split('|').Length >= 3) continue;
                if (line.Equals("简体中文", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("English", StringComparison.OrdinalIgnoreCase)) continue;
                if (!seen.Add(line)) continue;
                notes.Add(line);
                if (notes.Count >= 60) break;
            }
            return notes;
        }

        private static NoticeUpdateInfo FetchLatest(string currentVersion, out bool requestOk)
        {
            requestOk = false;
            string url = "https://api.github.com/repos/" + Config.Repo + "/releases/latest";
            string json = HttpGet(url, Config.AppName + "/" + currentVersion, "application/vnd.github+json");
            if (string.IsNullOrEmpty(json)) return null;
            requestOk = true;
            string tag = ExtractTopLevelString(json, "tag_name");
            if (string.IsNullOrWhiteSpace(tag)) return null;
            if (!IsNewerVersion(tag, currentVersion)) return null;
            string htmlUrl = ExtractTopLevelString(json, "html_url");
            string published = ExtractTopLevelString(json, "published_at");
            return new NoticeUpdateInfo
            {
                Version = NormalizeVersion(tag),
                Title = ExtractTopLevelString(json, "name") ?? tag,
                ReleasedAt = string.IsNullOrEmpty(published) ? "" : (published.Length >= 10 ? published.Substring(0, 10) : published),
                Notes = CleanReleaseNotes(ExtractTopLevelString(json, "body")),
                DownloadUrl = string.IsNullOrEmpty(htmlUrl) ? "https://github.com/" + Config.Repo + "/releases/latest" : htmlUrl,
                NotesUrl = string.IsNullOrEmpty(htmlUrl) ? "https://github.com/" + Config.Repo + "/releases" : htmlUrl,
            };
        }

        private static bool ShouldShowSponsor(Dictionary<string, string> map, long now)
        {
            if (GetBool(map, SponsorDontShowKey, false)) return false;
            long last = GetLong(map, LastSponsorShownKey);
            if (last == 0) return true;
            return (now - last) >= SponsorIntervalSeconds || now < last;
        }

        /// <summary>
        /// 启动后台检查。invokeOnUi 用于把“创建并显示窗口”切回宿主 UI 线程
        /// （AutoCAD/ZWCAD 宿主中传入一次性的 Idle 调度，避免直接跨线程操作 WPF）。
        /// </summary>
        public static void ScheduleStartupCheck(Action<Window> showWindow, int delayMs = 2200)
        {
            if (Interlocked.Exchange(ref _started, 1) != 0) return;
            Task.Run(() =>
            {
                try
                {
                    Thread.Sleep(delayMs);
                    var map = LoadState();
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    bool sponsorDue = ShouldShowSponsor(map, now);
                    bool updateEnabled = GetBool(map, UpdateCheckEnabledKey, true);
                    long lastCheck = GetLong(map, LastCheckKey);
                    bool needFetch = updateEnabled && (lastCheck == 0 || (now - lastCheck) >= CheckCacheSeconds || now < lastCheck);

                    NoticeUpdateInfo update = null;
                    if (needFetch)
                    {
                        bool ok;
                        update = FetchLatest(Config.CurrentVersion, out ok);
                        if (ok) map[LastCheckKey] = now.ToString(CultureInfo.InvariantCulture);
                        if (update != null)
                        {
                            string skipped = GetStr(map, SkippedVersionKey, "");
                            string lastVer = GetStr(map, LastNotifiedVersionKey, "");
                            long lastUtc = GetLong(map, LastNotifiedUtcKey);
                            bool skip = !string.IsNullOrEmpty(skipped) &&
                                        skipped.Trim().Equals(update.Version, StringComparison.OrdinalIgnoreCase);
                            bool throttled = lastVer == update.Version && (now - lastUtc) < UpdateRepromptSeconds && now >= lastUtc;
                            if (skip || throttled) update = null;
                        }
                        if (update != null)
                        {
                            map[LastNotifiedVersionKey] = update.Version;
                            map[LastNotifiedUtcKey] = now.ToString(CultureInfo.InvariantCulture);
                        }
                        SaveState(map);
                    }

                    bool updateDue = update != null && updateEnabled;
                    if (!updateDue && !sponsorDue) return;
                    if (sponsorDue)
                    {
                        map[LastSponsorShownKey] = now.ToString(CultureInfo.InvariantCulture);
                        SaveState(map);
                    }

                    NoticeUpdateInfo showUpdate = updateDue ? update : null;
                    bool showSponsor = sponsorDue;
                    // 回到 UI 线程创建窗口（由宿主通过 Idle 调度）
                    InvokeOnUi(delegate
                    {
                        try
                        {
                            Window win = BuildWindow(showUpdate, showSponsor);
                            showWindow(win);
                        }
                        catch { }
                    });
                }
                catch { /* 断网/限流/解析失败静默忽略，绝不影响主程序 */ }
            });
        }

        /// <summary>由各宿主在 <c>ScheduleStartupCheck</c> 前设置为自身 UI 线程调度器。</summary>
        public static Action<Action> InvokeOnUi = delegate(Action action) { action(); };

        /// <summary>立即检查更新（绕过 24h 缓存与跳过版本）；有新版本时通过 onFound 回调，否则 onDone(success, info)。</summary>
        public static void CheckNowAsync(Action<bool, NoticeUpdateInfo> onDone)
        {
            Task.Run(() =>
            {
                bool ok;
                NoticeUpdateInfo info = null;
                try
                {
                    info = FetchLatest(Config.CurrentVersion, out ok);
                    var map = LoadState();
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (ok) map[LastCheckKey] = now.ToString(CultureInfo.InvariantCulture);
                    SaveState(map);
                }
                catch { ok = false; }
                try { onDone(ok, info); } catch { }
            });
        }

        /// <summary>手动检查发现新版本后，显示仅更新区的启动提示窗口。</summary>
        public static Window BuildWindow(NoticeUpdateInfo update, bool sponsor)
        {
            bool zh = true;
            return BuildNoticeWindow(update, sponsor, zh);
        }

        private const string UnifiedStylesXaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
  <Style x:Key=""SoftPrimaryButton"" TargetType=""Button"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Foreground"" Value=""White""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""Background"" Value=""#3B82F6""/>
    <Setter Property=""Padding"" Value=""14,6""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#2563EB""/></Trigger>
            <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#1D4ED8""/></Trigger>
            <Trigger Property=""IsEnabled"" Value=""False""><Setter TargetName=""Bd"" Property=""Background"" Value=""#93C5FD""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""SoftRoseButton"" TargetType=""Button"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Foreground"" Value=""White""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""Background"" Value=""#F43F5E""/>
    <Setter Property=""Height"" Value=""36""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""6"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#E11D48""/></Trigger>
            <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#BE123C""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""SoftSecondaryButton"" TargetType=""Button"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Foreground"" Value=""#374151""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""Background"" Value=""White""/>
    <Setter Property=""BorderBrush"" Value=""#D1D5DB""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""16,6""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#F9FAFB""/><Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#9CA3AF""/></Trigger>
            <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""Bd"" Property=""Background"" Value=""#F3F4F6""/></Trigger>
            <Trigger Property=""IsEnabled"" Value=""False""><Setter Property=""Foreground"" Value=""#9CA3AF""/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key=""SoftLinkButton"" TargetType=""Button"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Foreground"" Value=""#2563EB""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""BorderThickness"" Value=""0""/>
    <Setter Property=""Padding"" Value=""0,2""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border Background=""Transparent"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""Left"" VerticalAlignment=""Center""/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property=""IsMouseOver"" Value=""True""><Setter Property=""Foreground"" Value=""#1D4ED8""/></Trigger>
    </Style.Triggers>
  </Style>
  <Style x:Key=""SoftLinkMuted"" TargetType=""Button"" BasedOn=""{StaticResource SoftLinkButton}"">
    <Setter Property=""Foreground"" Value=""#9CA3AF""/>
    <Style.Triggers>
      <Trigger Property=""IsMouseOver"" Value=""True""><Setter Property=""Foreground"" Value=""#6B7280""/></Trigger>
    </Style.Triggers>
  </Style>
  <Style x:Key=""SoftCheckBox"" TargetType=""CheckBox"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Foreground"" Value=""#4B5563""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""CheckBox"">
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width=""Auto""/>
              <ColumnDefinition Width=""*""/>
            </Grid.ColumnDefinitions>
            <Border x:Name=""Box"" Width=""16"" Height=""16"" CornerRadius=""4"" Background=""White""
                    BorderBrush=""#CBD5E1"" BorderThickness=""1"" VerticalAlignment=""Center"">
              <Path x:Name=""CheckMark"" Data=""M 3,8 L 6.5,11.5 L 13,4"" Stroke=""White"" StrokeThickness=""2""
                    StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""
                    Visibility=""Collapsed"" VerticalAlignment=""Center"" HorizontalAlignment=""Center""/>
            </Border>
            <ContentPresenter Grid.Column=""1"" Margin=""6,0,0,0"" VerticalAlignment=""Center""/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""Box"" Property=""Background"" Value=""#3B82F6""/>
              <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#3B82F6""/>
              <Setter TargetName=""CheckMark"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#93C5FD""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";

        /// <summary>
        /// 让窗口在显示完成后居中到宿主（AutoCAD/ZWCAD）所在显示器的工作区。
        /// 使用 Win32 GetWindowRect/SetWindowPos 按物理像素定位，兼容高 DPI 与多显示器，
        /// 并在 Loaded / ContentRendered 后各校准一次，确保 SizeToContent 最终尺寸生效。
        /// </summary>
        public static void CenterWindowOnScreen(Window win)
        {
            if (win == null) return;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            RoutedEventHandler recenter = delegate(object s, RoutedEventArgs e)
            {
                try { CenterWindowNow(win); } catch { }
            };
            win.SourceInitialized += delegate(object s, EventArgs e)
            {
                try
                {
                    win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try { CenterWindowNow(win); } catch { }
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                }
                catch { }
            };
            win.Loaded += recenter;
            win.ContentRendered += delegate(object s, EventArgs e)
            {
                try { CenterWindowNow(win); } catch { }
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;

        private static void CenterWindowNow(Window win)
        {
            if (win == null || !win.IsLoaded && win.ActualWidth <= 0 && win.ActualHeight <= 0) return;
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;

            IntPtr host = new System.Windows.Interop.WindowInteropHelper(win).Owner;
            if (host == IntPtr.Zero)
            {
                try { host = Process.GetCurrentProcess().MainWindowHandle; } catch { }
            }
            System.Windows.Forms.Screen scr = host != IntPtr.Zero
                ? System.Windows.Forms.Screen.FromHandle(host)
                : System.Windows.Forms.Screen.PrimaryScreen;
            if (scr == null) return;
            System.Drawing.Rectangle work = scr.WorkingArea;

            NativeRect rect;
            if (!GetWindowRect(hwnd, out rect)) return;
            int w = Math.Max(100, rect.Right - rect.Left);
            int h = Math.Max(100, rect.Bottom - rect.Top);
            if (w > work.Width) w = work.Width;
            if (h > work.Height) h = work.Height;
            int x = work.Left + Math.Max(0, (work.Width - w) / 2);
            int y = work.Top + Math.Max(0, (work.Height - h) / 2);
            SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SwpNoZOrder | SwpNoActivate);
        }

        private static void EnsureStyles(Window win)
        {
            try
            {
                if (win.Resources.Contains("SoftPrimaryButton")) return;
                var dict = (ResourceDictionary)XamlReader.Parse(UnifiedStylesXaml);
                win.Resources.MergedDictionaries.Add(dict);
            }
            catch { }
        }

        // ---------- WPF 窗口（柔和原生风格） ----------
        public static Window BuildNoticeWindow(NoticeUpdateInfo update, bool sponsor, bool zh = true)
        {
            NoticeConfig c = Config;
            var win = new Window
            {
                Title = zh ? c.AppName + " — 更新与赞助" : c.AppName + " — Updates & Sponsor",
                Width = 560,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false,
                Background = Brushes.White,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            };

            var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            win.Content = root;
            EnsureStyles(win);

            // 顶部应用信息
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
                Child = new TextBlock
                {
                    Text = string.IsNullOrEmpty(c.AppName) ? "?" : c.AppName.Substring(0, 1).ToUpperInvariant(),
                    Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                }
            };
            header.Children.Add(icon);
            var titleStack = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            nameRow.Children.Add(new TextBlock { Text = c.AppName, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)), VerticalAlignment = VerticalAlignment.Center });
            nameRow.Children.Add(new TextBlock { Text = "v" + c.CurrentVersion, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            titleStack.Children.Add(nameRow);
            if (!string.IsNullOrEmpty(c.Subtitle))
                titleStack.Children.Add(new TextBlock { Text = c.Subtitle, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)), Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(titleStack, 1);
            header.Children.Add(titleStack);
            root.Children.Add(header);

            // 更新区
            if (update != null)
                root.Children.Add(BuildUpdateCard(win, update, zh));

            // 赞助区
            if (sponsor)
                root.Children.Add(BuildSponsorBlock(win, zh));

            // 底部操作栏（原生控件）
            var footer = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            if (sponsor)
            {
                var chk = new CheckBox
                {
                    Content = zh ? "不再显示赞助提示" : "Don't show sponsor prompt again",
                    Style = (Style)win.FindResource("SoftCheckBox"),
                    VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand,
                };
                chk.Checked += delegate { SponsorDontShow = true; };
                chk.Unchecked += delegate { SponsorDontShow = false; };
                footer.Children.Add(chk);
            }
            var later = new Button
            {
                Content = zh ? "稍后" : "Later", MinWidth = 72,
                Style = (Style)win.FindResource("SoftSecondaryButton"),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            later.Click += delegate { win.Close(); };
            footer.Children.Add(later);
            root.Children.Add(footer);
            CenterWindowOnScreen(win);
            return win;
        }

        private static Border BuildUpdateCard(Window win, NoticeUpdateInfo update, bool zh)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 12, 14, 12),
            };
            var lay = new StackPanel();
            card.Child = lay;

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(new TextBlock { Text = zh ? "发现新版本" : "New version available", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)), VerticalAlignment = VerticalAlignment.Center });
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xEF, 0xF6, 0xFF)), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = "v" + update.Version, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)) },
            };
            Grid.SetColumn(chip, 1);
            top.Children.Add(chip);
            if (!string.IsNullOrEmpty(update.ReleasedAt))
            {
                var date = new TextBlock { Text = update.ReleasedAt, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(date, 3);
                top.Children.Add(date);
            }
            lay.Children.Add(top);

            var notes = update.Notes ?? new List<string>();
            if (notes.Count > 0)
            {
                var preview = new TextBlock
                {
                    Margin = new Thickness(0, 6, 0, 0), FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)),
                    TextWrapping = TextWrapping.Wrap, LineHeight = 19,
                };
                int previewCount = Math.Min(3, notes.Count);
                var lines = new List<string>();
                for (int i = 0; i < previewCount; i++) lines.Add("• " + notes[i]);
                preview.Text = string.Join("\n", lines);
                lay.Children.Add(preview);

                var scroll = new ScrollViewer
                {
                    MaxHeight = 170, Margin = new Thickness(0, 6, 0, 0),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Visibility = Visibility.Collapsed, Padding = new Thickness(0, 0, 6, 0),
                };
                var all = new TextBlock
                {
                    FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)),
                    TextWrapping = TextWrapping.Wrap, LineHeight = 19,
                };
                var allLines = new List<string>();
                foreach (string n in notes) allLines.Add("• " + n);
                all.Text = string.Join("\n", allLines);
                scroll.Content = all;
                lay.Children.Add(scroll);

                if (notes.Count > 3)
                {
                    bool expanded = false;
                    var toggle = new Button
                    {
                        Content = string.Format(zh ? "展开全部（{0} 条）▾" : "Show all ({0}) ▾", notes.Count),
                        Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                        Style = (Style)win.FindResource("SoftLinkButton"),
                        Cursor = System.Windows.Input.Cursors.Hand,
                    };
                    toggle.Click += delegate
                    {
                        expanded = !expanded;
                        preview.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
                        scroll.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                        toggle.Content = expanded ? (zh ? "收起 ▴" : "Collapse ▴")
                            : string.Format(zh ? "展开全部（{0} 条）▾" : "Show all ({0}) ▾", notes.Count);
                    };
                    lay.Children.Add(toggle);
                }
            }

            var actions = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var view = MakeLinkButton(win, zh ? "查看更新内容" : "View release notes", "SoftLinkButton");
            view.Click += delegate { OpenUrl(update.NotesUrl); };
            left.Children.Add(view);
            var skip = MakeLinkButton(win, zh ? "跳过此版本" : "Skip this version", "SoftLinkMuted");
            skip.Margin = new Thickness(12, 0, 0, 0);
            skip.Click += delegate { SkipVersion(update.Version); Window w = Window.GetWindow(card); if (w != null) w.Close(); };
            left.Children.Add(skip);
            actions.Children.Add(left);
            var dl = new Button
            {
                Content = zh ? "前往下载" : "Download",
                Style = (Style)win.FindResource("SoftPrimaryButton"),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            dl.Click += delegate { OpenUrl(update.DownloadUrl); };
            Grid.SetColumn(dl, 1);
            actions.Children.Add(dl);
            lay.Children.Add(actions);
            return card;
        }

        private static Button MakeLinkButton(Window win, string text, string styleKey)
        {
            return new Button
            {
                Content = text,
                Style = (Style)win.FindResource(styleKey),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
        }

        private static Border BuildSponsorBlock(Window win, bool zh)
        {
            NoticeConfig c = Config;
            var box = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(0xFD, 0xF8, 0xF8)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xF3, 0xE8, 0xEA)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 12, 14, 12),
            };
            var lay = new StackPanel();
            box.Child = lay;
            lay.Children.Add(new TextBlock
            {
                Text = zh ? "如果这个工具有用，欢迎赞助支持作者" : "If this tool is useful, consider sponsoring the author",
                FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)),
            });
            lay.Children.Add(new TextBlock
            {
                Text = zh ? "完全自愿，不影响任何功能。未勾选时每周最多提示一次。" : "Completely voluntary, no features locked. Shown at most once a week.",
                FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0), LineHeight = 19,
            });

            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var qrStack = new StackPanel();
            var qr = new Image { Width = 122, Height = 122, Stretch = Stretch.Uniform };
            var qrBorder = new Border
            {
                Width = 132, Height = 132, Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4), Child = qr,
            };
            string qrPath = ResolveQrImagePath(
                c.QrPath,
                Path.GetDirectoryName(typeof(StartupNotice).Assembly.Location),
                AppDomain.CurrentDomain.BaseDirectory);
            if (!string.IsNullOrEmpty(qrPath) && File.Exists(qrPath))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(qrPath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    qr.Source = bmp;
                }
                catch { }
            }
            qrStack.Children.Add(qrBorder);
            qrStack.Children.Add(new TextBlock
            {
                Text = zh ? "支付宝扫码赞助" : "Scan with Alipay to sponsor",
                FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
            });
            row.Children.Add(qrStack);

            var right = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var sponsorBtn = new Button
            {
                Content = zh ? "♥  爱发电赞助" : "♥  Sponsor via Afdian",
                Style = (Style)win.FindResource("SoftRoseButton"),
            };
            sponsorBtn.Click += delegate { OpenUrl(c.SponsorUrl); };
            right.Children.Add(sponsorBtn);
            right.Children.Add(new TextBlock
            {
                Text = zh ? "点击在浏览器打开爱发电" : "Opens Afdian in your browser",
                FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF)),
                Margin = new Thickness(0, 5, 0, 0),
            });
            Grid.SetColumn(right, 1);
            row.Children.Add(right);
            lay.Children.Add(row);

            var alt = new TextBlock { Margin = new Thickness(0, 8, 0, 0), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF)), TextWrapping = TextWrapping.Wrap };
            alt.Inlines.Add(new System.Windows.Documents.Run(zh ? "其他下载：" : "Other downloads: "));
            if (!string.IsNullOrEmpty(c.BaiduUrl))
                alt.Inlines.Add(MakeHyperlink(zh ? "百度网盘（提取码 dnwm）" : "Baidu Netdisk (code: dnwm)", c.BaiduUrl));
            if (!string.IsNullOrEmpty(c.BaiduUrl) && !string.IsNullOrEmpty(c.GiteeUrl))
                alt.Inlines.Add(new System.Windows.Documents.Run(" ｜ "));
            if (!string.IsNullOrEmpty(c.GiteeUrl))
                alt.Inlines.Add(MakeHyperlink(zh ? "Gitee 镜像" : "Gitee mirror", c.GiteeUrl));
            lay.Children.Add(alt);
            return box;
        }

        private static System.Windows.Documents.Hyperlink MakeHyperlink(string text, string url)
        {
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text))
            {
                NavigateUri = new Uri(url),
                Foreground = new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63)),
                TextDecorations = null,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            link.RequestNavigate += delegate(object s, System.Windows.Navigation.RequestNavigateEventArgs e)
            {
                OpenUrl(e.Uri.AbsoluteUri);
                e.Handled = true;
            };
            return link;
        }

        /// <summary>
        /// 解析支付宝赞助二维码图片路径：除程序目录与宿主目录外，还兼容
        /// AutoCAD/ZWCAD Bundle 布局（DLL 位于 Contents\2025-2027，Resources 可能位于
        /// Contents\Resources 或 Contents\2025-2027\Resources）。
        /// </summary>
        public static string ResolveQrImagePath(string explicitQrPath, params string[] baseDirs)
        {
            if (!string.IsNullOrWhiteSpace(explicitQrPath) && File.Exists(explicitQrPath))
                return explicitQrPath;
            if (baseDirs == null || baseDirs.Length == 0) return "";

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rawDir in baseDirs)
            {
                if (string.IsNullOrWhiteSpace(rawDir)) continue;
                var dirs = new List<string>();
                try
                {
                    string full = Path.GetFullPath(rawDir.Trim());
                    dirs.Add(full);
                    DirectoryInfo parent = Directory.GetParent(full);
                    for (int i = 0; i < 3 && parent != null; i++)
                    {
                        dirs.Add(parent.FullName);
                        parent = parent.Parent;
                    }
                }
                catch
                {
                    dirs.Add(rawDir.Trim());
                }
                foreach (string dir in dirs)
                {
                    if (!visited.Add(dir)) continue;
                    string[] candidates =
                    {
                        Path.Combine(dir, "Resources", "alipay_qr.png"),
                        Path.Combine(dir, "alipay_qr.png"),
                        Path.Combine(dir, "assets", "alipay_qr.png"),
                        Path.Combine(dir, "SteelStructureSuite", "Resources", "alipay_qr.png"),
                        Path.Combine(dir, "P3dPyPad", "Resources", "alipay_qr.png"),
                    };
                    foreach (string cand in candidates)
                    {
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
            return "";
        }

        public static void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }
    }
}

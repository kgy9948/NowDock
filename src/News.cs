// 달라진 점 · 써 볼 것 · 앱마다 정식/베타 · 바로 전 버전 (Windows · 리눅스 함께 씀). 모두 이 PC 안에서만, 릴리스에 적힌 변경 내역으로.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NowKit;

namespace LauncherNow
{
    /// <summary>앱마다 정식만 받을지 베타도 받을지. 따로 고르지 않으면 전체 설정대로 (기본: 정식만)</summary>
    public static class Channel
    {
        static string Key(AppEntry a) => "channel." + a.Id;
        public static string Get(AppEntry a) { var v = Kit.Get(Key(a), ""); return v == "beta" || v == "normal" ? v : ""; }
        public static bool Beta(AppEntry a) { var v = Get(a); return v == "beta" || v == "" && Edition.Prerelease; }
        public static void Set(AppEntry a, string v) { Kit.Set(Key(a), v == "beta" || v == "normal" ? v : null); Catalog.ApplyRelease(a); }
        public static void SetBeta(AppEntry a, bool on) => Set(a, on == Edition.Prerelease ? "" : on ? "beta" : "normal");
    }

    /// <summary>릴리스 노트의 한 줄: 굵게 쓴 머리말이나 첫 문장</summary>
    public sealed class NotePoint { public string Ver, Ko, En; public bool Done; public string Text => I18n.En && !string.IsNullOrEmpty(En) ? En : Ko; }

    /// <summary>쓰고 있는 버전 뒤로 나온 릴리스 하나</summary>
    public sealed class NewsItem { public ReleaseInfo R; public string Text => Notes.LangPart(R.Notes); }

    /// <summary>내 버전 뒤로 달라진 점 모두. 빠진 것이 있을 수 있으면 그렇다고 말함</summary>
    public sealed class News
    {
        public AppEntry App; public List<NewsItem> Items = new List<NewsItem>();
        /// <summary>아는 릴리스가 내 버전까지 닿지 않음 → 그 사이의 것은 여기 없음. 그 가장 오래된 버전</summary>
        public string Missing;
        public static bool HasFile(AppEntry a, ReleaseInfo r) => a.AssetPattern == null || Catalog.AssetFor(a, r) != null;
        /// <summary>내 버전보다 새롭고, 받을 버전까지인 것 (베타를 거쳐 정식이 됐으면 그 베타들의 것도: 정식의 글에 다시 적히지 않는 일이 많음). 이 기기용 파일이 없는 릴리스는 뺌</summary>
        public static News Since(AppEntry a, Version from, Version to)
        {
            var n = new News { App = a }; var known = Catalog.Known(a); n.Items = known.Where(r => r.Ver != null && (from == null || r.Ver > from) && (to == null || r.Ver <= to) && HasFile(a, r)).Select(r => new NewsItem { R = r }).ToList();
            if (from != null && known.Count > 0 && !known.Any(r => r.Ver <= from)) n.Missing = known.Last().VerText; return n;
        }
        public static News For(AppEntry a) => a.InstalledVer == null ? new News { App = a, Items = Catalog.RecentReleases(a).Where(r => HasFile(a, r)).Take(1).Select(r => new NewsItem { R = r }).ToList() } : Since(a, a.InstalledVer, a.Latest?.Ver);
        public List<NotePoint> Points => Items.SelectMany(i => Notes.Points(i.R)).ToList();
        public string MissingText => Missing == null ? null : I18n.F("v{0} 보다 앞선 것은 받은 목록에 없어 여기 빠져 있습니다.", Missing);
        /// <summary>목록에 없는 앞선 릴리스까지 GitHub 에 물어 채움 (공개 앱만). 안 되면 그대로 두고 빠졌다고 말함</summary>
        public static async System.Threading.Tasks.Task<News> FullAsync(AppEntry a) { var n = For(a); if (n.Missing == null || a.Own || a.Repo == null) return n; try { await Catalog.ApiAsync(a.Repo, 60).ConfigureAwait(false); } catch (Exception ex) { Kit.Log("앞선 변경 내역 받기 실패 " + a.Name + ": " + ex.GetBaseException().Message); } return For(a); }
    }

    /// <summary>릴리스 노트 (사이트 releases.json 의 최근 릴리스들 · 한국어/영어 부분만)</summary>
    public static class Notes
    {
        static string Section(string body, bool en)
        {
            body = (body ?? "").Replace("\r\n", "\n").Trim(); var m = Regex.Match(body, @"(?m)^-{3,}\s*$"); if (!m.Success) return body;
            return (en ? body.Substring(m.Index + m.Length) : body.Substring(0, m.Index)).Trim();
        }
        static string Plain(string s) => Regex.Replace(Regex.Replace(s, @"(?m)^#{1,6}\s*", ""), @"\[([^\]\n]+)\]\((?:https?:)[^)\s]+\)", "$1").Replace("**", "").Replace("`", "").Trim();
        /// <summary>한국어 + '---' + 영어 로 쓴 노트에서 지금 언어 부분만. 마크다운은 조금 걷어냄 (### 제목, **굵게**)</summary>
        public static string LangPart(string body) => Plain(Section(body, I18n.En));

        static string Trim(string t) { t = Plain(t).TrimEnd('.', ' ', ':'); return t.Length > 150 ? t.Substring(0, 147).TrimEnd() + "…" : t; }
        static List<string> Lines(string sec)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(sec, @"(?m)^[-*•] +(.+)$"))
            {
                string s = m.Groups[1].Value.Trim(); var b = Regex.Match(s, @"^\*\*(.+?)\*\*(.*)$"); string t = s;
                // 굵게 쓴 것이 문장이면 그것만, 기능 이름뿐이면 ('비교.' · 'Compare') 뒤의 첫 문장까지
                if (b.Success) { string h = b.Groups[1].Value.Trim(), rest = b.Groups[2].Value; if (Regex.IsMatch(h, @"[가-힣](?<=다|요|까)[.!?]?$") || h.Length >= 30 && Regex.IsMatch(h, @"^[^가-힣]+[.!?]$")) { l.Add(Trim(h)); continue; } h = h.TrimEnd('.', ':', ' '); t = h + (rest.Length == 0 || rest.StartsWith(":") || rest.StartsWith(" (") ? rest : ": " + rest.Trim()); }
                var f = Regex.Match(t, @"^.*?[.!?](?=\s|$)"); l.Add(Trim(f.Success && f.Length >= 12 ? f.Value : t));
            }
            l.RemoveAll(x => x.Length == 0); return l;
        }
        /// <summary>줄마다 한 가지: 한국어와 영어의 줄 수가 같으면 짝을 지음. 줄 목록이 없는 노트는 첫 문장</summary>
        public static List<NotePoint> Points(ReleaseInfo r)
        {
            string ks = Section(r.Notes, false), es = Section(r.Notes, true); var k = Lines(ks); var e = ks == es ? k : Lines(es);
            if (k.Count == 0 && ks.Length > 0) k.Add(First(ks)); if (e.Count == 0 && es.Length > 0) e.Add(First(es));
            if (k.Count != e.Count) return (I18n.En && e.Count > 0 ? e : k).Select(x => new NotePoint { Ver = r.VerText, Ko = x, En = x }).ToList();
            return k.Select((x, i) => new NotePoint { Ver = r.VerText, Ko = x, En = e[i] }).ToList();
        }
        static string First(string s) { s = Plain(s).Split('\n')[0].Trim(); return s.Length > 150 ? s.Substring(0, 147).TrimEnd() + "…" : s; }

        /// <summary>설치한 버전보다 새 릴리스들의 노트 (설치 안 했으면 최신 하나). 없으면 최신 릴리스의 노트</summary>
        public static string For(AppEntry a)
        {
            var n = News.For(a); if (n.Items.Count == 0 && a.Latest != null && a.Latest.Error == null) n.Items.Add(new NewsItem { R = a.Latest }); return n.Items.Count == 0 ? null : Text(n);
        }
        public static string Text(News n)
        {
            var sb = new StringBuilder();
            foreach (var x in n.Items)
            {
                sb.Append("■ v").Append(x.R.VerText); if (x.R.Pre) sb.Append(" ").Append(I18n.T("베타")); if (x.R.Published > DateTime.MinValue) sb.Append("  ·  ").Append(x.R.Published.ToLocalTime().ToString("yyyy-MM-dd"));
                sb.Append("\r\n").Append(x.Text.Length == 0 ? I18n.T("(설명 없음)") : x.Text.Replace("\n", "\r\n")).Append("\r\n\r\n");
            }
            if (n.Missing != null) sb.Append(n.MissingText); return sb.ToString().TrimEnd();
        }
    }

    /// <summary>업데이트한 뒤 아직 써 보지 않은 것 (앱 하나)</summary>
    public sealed class TryItem
    {
        public string Id, From, To; public DateTime At; public bool Beta; public List<NotePoint> Points = new List<NotePoint>();
        public int Left => Points.Count(p => !p.Done); public AppEntry App => Catalog.Find(Catalog.Apps, Id);
    }

    /// <summary>
    /// 써 볼 것: 앱의 버전이 올라간 것을 알아채면 (이 런처로 했든 앱이 스스로 했든) 그 사이에 달라진 점을 적어 두고, 써 본 것을 하나씩 지움.
    /// news.json: seen = 마지막으로 본 버전, prev = 바로 전 버전 (되돌리기), tries = 목록. 창과 명령줄이 함께 쓰므로 고칠 때마다 다시 읽음
    /// </summary>
    public static class Tries
    {
        static string Where => Path.Combine(Kit.DataDir, "news.json"); static readonly object L = new object(); const int Max = 60;
        static Dictionary<string, object> Load() { try { if (File.Exists(Where) && new FileInfo(Where).Length < 4 << 20) return MiniJson.Obj(MiniJson.Parse(File.ReadAllText(Where, Encoding.UTF8))) ?? new Dictionary<string, object>(); } catch (Exception ex) { Kit.Log("써 볼 것 읽기 실패: " + ex.Message); } return new Dictionary<string, object>(); }
        static void Save(Dictionary<string, object> d) { try { Trust.Write(Where, MiniJson.Write(d)); } catch (Exception ex) { Kit.Log("써 볼 것 쓰기 실패: " + ex.Message); } }
        static Dictionary<string, object> Map(Dictionary<string, object> d, string k) { var m = d.TryGetValue(k, out var o) ? MiniJson.Obj(o) : null; if (m == null) d[k] = m = new Dictionary<string, object>(); return m; }
        static List<TryItem> Read(Dictionary<string, object> d) => (MiniJson.Arr(d.TryGetValue("tries", out var o) ? o : null) ?? new List<object>()).Select(x => new TryItem
        {
            Id = MiniJson.Str(x, "id") ?? "", From = MiniJson.Str(x, "from") ?? "", To = MiniJson.Str(x, "to") ?? "", Beta = MiniJson.Bool(x, false, "beta"), At = DateTime.TryParse(MiniJson.Str(x, "at") ?? "", null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.UtcNow,
            Points = (MiniJson.Arr(MiniJson.Get(x, "points")) ?? new List<object>()).Select(p => new NotePoint { Ver = MiniJson.Str(p, "v") ?? "", Ko = MiniJson.Str(p, "ko") ?? "", En = MiniJson.Str(p, "en") ?? "", Done = MiniJson.Bool(p, false, "done") }).ToList()
        }).Where(x => x.Id.Length > 0).ToList();
        static void Put(Dictionary<string, object> d, List<TryItem> l) => d["tries"] = l.Where(x => x.Left > 0).Select(x => (object)MiniJson.O("id", x.Id, "from", x.From, "to", x.To, "beta", x.Beta, "at", x.At.ToString("o"), "points", x.Points.Select(p => (object)MiniJson.O("v", p.Ver, "ko", p.Ko, "en", p.En, "done", p.Done)).ToList())).ToList();

        /// <summary>아직 써 보지 않은 것이 있는 앱들 (최근에 업데이트한 것 먼저)</summary>
        public static List<TryItem> All() { lock (L) return Read(Load()).Where(x => x.Left > 0 && x.App?.Installed == true).OrderByDescending(x => x.At).ToList(); }
        /// <summary>이 앱을 마지막으로 업데이트하기 전 버전 (모르면 null)</summary>
        public static string Previous(AppEntry a) { lock (L) return MiniJson.Str(Map(Load(), "prev"), a.Id); }

        /// <summary>설치된 버전들을 훑어 올라간 것을 적음. 릴리스 목록을 받은 뒤에 부름. 기록(시간 · 앱 · 작업 · 버전 · 결과 줄들)은 이 기능이 없던 때의 최근 업데이트를 찾는 데 한 번만 씀</summary>
        public static bool Look(IEnumerable<string> history = null)
        {
            lock (L)
            {
                var d = Load(); string before = MiniJson.Write(d); bool first = !d.ContainsKey("seen"); if (first && !Catalog.Apps.Any(a => a.Installed && Catalog.Known(a).Count > 0)) return false; var seen = Map(d, "seen"); var prev = Map(d, "prev"); var l = Read(d); var past = first ? Past(history) : null;
                foreach (var a in Catalog.Apps.Where(a => a.Installed && !a.IsMc && a.InstalledVer != null && a.Repo != null).ToList())
                {
                    string now = Short(a.InstalledVersion), was = MiniJson.Str(seen, a.Id); DateTime at = DateTime.UtcNow;
                    if (was == null) { seen[a.Id] = now; if (past == null || !past.TryGetValue(a.Id, out var h) || Updater.Parse(h.to) != a.InstalledVer) continue; was = h.from ?? Catalog.Known(a).FirstOrDefault(r => r.Ver < a.InstalledVer && News.HasFile(a, r))?.VerText; at = h.at; if (was == null) continue; }
                    var v0 = Updater.Parse(was); if (v0 == null || v0 == a.InstalledVer) { seen[a.Id] = now; continue; } var it = l.FirstOrDefault(x => x.Id == a.Id);
                    if (a.InstalledVer < v0) { seen[a.Id] = now; if (it != null) { it.Points.RemoveAll(p => Updater.Parse(p.Ver) > a.InstalledVer); it.To = now; } continue; }   // 되돌림: 없어진 버전의 것은 뺌
                    var news = News.Since(a, v0, a.InstalledVer); if (!news.Items.Any(x => x.R.Ver == a.InstalledVer)) { if (Catalog.Known(a).Count == 0) continue; }   // 목록을 못 받았으면 다음에 다시
                    seen[a.Id] = now; prev[a.Id] = was; var pts = news.Points.Take(Max).ToList(); if (pts.Count == 0) continue;
                    if (it == null) l.Add(it = new TryItem { Id = a.Id, From = was }); it.To = now; it.At = at; it.Beta = a.Beta; var old = new HashSet<string>(it.Points.Select(p => p.Ver + p.Ko)); it.Points = pts.Where(p => !old.Contains(p.Ver + p.Ko)).Concat(it.Points).Take(Max).ToList();
                }
                l.RemoveAll(x => { var a = x.App; return a != null && !a.Installed && a.Latest != null && (DateTime.UtcNow - x.At).TotalDays > 30; }); Put(d, l); if (MiniJson.Write(d) == before) return false; Save(d); return true;
            }
        }
        static string Short(string v) => Updater.Parse(v) is Version x ? x.ToString(3) : v;
        /// <summary>기록에서 지난 2주의 업데이트: 앱 → (전 버전, 마지막 버전, 때)</summary>
        static Dictionary<string, (string from, string to, DateTime at)> Past(IEnumerable<string> lines)
        {
            var d = new Dictionary<string, (string, string, DateTime)>(); var last = new Dictionary<string, string>();
            foreach (var s in lines ?? new string[0])
            {
                var c = s.Split('\t'); if (c.Length < 5 || !c[4].StartsWith("성공") || Updater.Parse(c[3]) == null || !DateTime.TryParse(c[0], out var at)) continue; var a = Catalog.Find(Catalog.Apps, c[1]); if (a == null) continue;
                if (c[2] == "업데이트" && (DateTime.Now - at).TotalDays <= 14) d[a.Id] = (d.TryGetValue(a.Id, out var had) ? had.Item1 : last.TryGetValue(a.Id, out var p) ? p : null, c[3], at.ToUniversalTime()); last[a.Id] = c[3];
            }
            return d;
        }

        /// <summary>한 가지를 써 봄/아직으로. index 가 음수면 그 앱의 모두</summary>
        public static void Done(string id, int index, bool on = true) { lock (L) { var d = Load(); var l = Read(d); var it = l.FirstOrDefault(x => x.Id == id); if (it == null) return; for (int i = 0; i < it.Points.Count; i++) if (index < 0 || i == index) it.Points[i].Done = on; Put(d, l); Save(d); } }

        /// <summary>바로 전 버전의 릴리스: 적어 둔 것, 없으면 지금보다 낮은 정식 가운데 가장 높은 것 (설치 파일이 있는 것만). 없으면 null</summary>
        public static ReleaseInfo Before(AppEntry a)
        {
            if (!a.Installed || a.InstalledVer == null || a.Repo == null) return null; var l = Catalog.Known(a).Where(r => r.Ver < a.InstalledVer && Catalog.AssetFor(a, r) != null).ToList(); var p = Updater.Parse(Previous(a));
            return l.FirstOrDefault(r => p != null && new Version(r.Ver.Major, r.Ver.Minor, r.Ver.Build) == p) ?? l.FirstOrDefault(r => !r.Pre) ?? l.FirstOrDefault();
        }
        /// <summary>되돌린 뒤: 방금 물러난 버전을 다시 권하지 않음 (더 새 버전이 나오면 알림)</summary>
        public static void WentBack(AppEntry a, ReleaseInfo to) { if (a.Latest?.Ver != null && a.Latest.Error == null && a.Latest.Ver > to.Ver) Kit.Set("skip." + a.Id, a.Latest.VerText); }
    }
}

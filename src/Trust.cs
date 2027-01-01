// 남의 프로그램을 깔아 주는 앱이라 지키는 것들 (Windows · 리눅스 함께 씀):
//  · 이 앱의 저장소 릴리스에 올라온 파일만, 릴리스에 적힌 SHA-256 과 같을 때만 설치 (값을 모르면 설치하지 않음)
//  · 받다가 멈춘 파일은 이어서 받음 · 여러 NowDock 이 함께 켜져 있어도 설치는 한 번에 하나 · 설치하다 꺼졌으면 다음에 알려 줌
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace LauncherNow
{
    public static class Trust
    {
        public const string Owner = "kgy9948";
        public static bool Repo(string repo) => Regex.IsMatch(repo ?? "", "^" + Owner + @"/[A-Za-z0-9][\w.-]{0,99}$", RegexOptions.IgnoreCase) && !repo.Contains("..");
        /// <summary>폴더 · 파일 · 등록 키 이름이 될 값: 경로를 벗어날 수 있는 글자가 없어야 함</summary>
        public static bool Name(string s) => Regex.IsMatch(s ?? "", @"^[\w][\w .+()-]{0,79}$") && !s.Contains("..") && !s.EndsWith(".") && !s.EndsWith(" ");
        /// <summary>목록에 적힌 설치 인자: 짧은 낱말과 /스위치만 (따옴표 · 경로 · 셸 글자 없음)</summary>
        public static bool Args(string s) => Regex.IsMatch(s ?? "", @"^[\w/=. -]{0,120}$");
        /// <summary>목록의 정규식. 잘못됐거나 너무 길면 거짓 (한 앱의 잘못 때문에 목록 전체가 멈추지 않게)</summary>
        public static bool Pattern(string s) { if (s == null) return true; if (s.Length > 300) return false; try { Regex.IsMatch("x", s, RegexOptions.None, TimeSpan.FromSeconds(1)); return true; } catch (ArgumentException) { return false; } }

        static string Bare(string s) => Regex.Replace(s ?? "", @"[\s-]", "");
        /// <summary>이 앱의 저장소 릴리스에 올린 파일인가. 저장소 이름이 바뀌었을 수 있어 앱의 지금 · 옛 이름까지만 봐줌. 아니면 설치하지 않을 까닭</summary>
        public static string File(AppEntry a, string url)
        {
#if LINUX
            if (Updater.SiteUrl.StartsWith("http://127.0.0.1:") && url?.StartsWith(Updater.SiteUrl + "/dl/") == true) return null;   // 시험 서버 (NOW_SITE, 127.0.0.1 만)
#endif
            var m = Regex.Match(url ?? "", @"^https://github\.com/([\w.-]+)/([\w.-]+)/releases/download/[^/?#\\]+/([^/?#\\]+)$");
            if (!m.Success || url.Contains("..") || !Repo(a.Repo) || !m.Groups[1].Value.Equals(Owner, StringComparison.OrdinalIgnoreCase)) return I18n.T("이 앱의 릴리스에 올라온 파일이 아니라서 받지 않았습니다.");
            string repo = m.Groups[2].Value; var mine = new[] { a.Repo.Substring(a.Repo.IndexOf('/') + 1), a.Id, a.Name, a.Key }.Concat(a.Was.Select(w => w.Name)).Concat(a.Was.Select(w => w.Key));
            return mine.Any(n => n != null && Bare(n).Equals(Bare(repo), StringComparison.OrdinalIgnoreCase)) ? null : I18n.F("이 앱의 저장소가 아니라 {0} 의 파일이라서 받지 않았습니다.", repo);
        }
        public static (long size, string sha) Info(ReleaseInfo r, string name)
        {
#if LINUX
            return r != null && r.Info.TryGetValue(name ?? "", out var i) ? i : (0, null);
#else
            return r != null && r.Info.TryGetValue(name ?? "", out var i) ? (i.Key, i.Value) : (0, null);
#endif
        }
        /// <summary>파일의 SHA-256: 릴리스 정보 → 사이트 목록(오래됐어도 같은 주소의 값) → GitHub 에 그 태그를 물음. 끝내 모르면 예외 (확인하지 못한 파일은 설치하지 않음)</summary>
        public static async Task<string> DigestAsync(AppEntry a, ReleaseInfo r, string name, string url)
        {
            var d = Info(r, name).sha ?? Catalog.DigestOf(a.Repo, url); if (d != null) return d;
#if LINUX
            d = await Updater.ShaAsync(r, name).ConfigureAwait(false);
#else
            if (!a.Own && Repo(a.Repo) && r != null)
                try { var j = MiniJson.Parse(await Updater.Within(Updater.Http.GetStringAsync("https://api.github.com/repos/" + a.Repo + "/releases/tags/" + Uri.EscapeDataString(r.Tag))).ConfigureAwait(false)); d = Catalog.DigestIn(MiniJson.Get(j, "assets"), url); }
                catch (Exception ex) { Kit.Log("확인 값을 읽지 못함 " + name + ": " + ex.GetBaseException().Message); }
#endif
            return d ?? throw new IOException(I18n.T("이 파일이 진짜인지 확인할 값(SHA-256)을 받지 못해 설치하지 않았습니다. 잠시 뒤 다시 해 보세요."));
        }
        public static string Hash(string path) { using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
        /// <summary>도중에 꺼져도 옛 파일이나 새 파일 가운데 하나는 온전하게</summary>
        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); string tmp = path + "." + Process.GetCurrentProcess().Id + ".tmp"; var b = new UTF8Encoding(false).GetBytes(text);
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(b, 0, b.Length); f.Flush(true); }
            for (int i = 0; ; i++) try { if (System.IO.File.Exists(path)) System.IO.File.Replace(tmp, path, null); else System.IO.File.Move(tmp, path); return; } catch (IOException) when (i < 5) { Thread.Sleep(40); }
        }
    }

    /// <summary>잠시 멈춤: 멈추면 받던 것을 끊되 받은 만큼은 두고, 이어서 하면 거기서부터</summary>
    public sealed class Gate : IDisposable
    {
        readonly object _l = new object(); CancellationTokenSource _stop = new CancellationTokenSource(); TaskCompletionSource<bool> _open;
        public bool Paused { get { lock (_l) return _open != null; } }
        public CancellationToken Token { get { lock (_l) return _stop.Token; } }
        public void Pause() { CancellationTokenSource c; lock (_l) { if (_open != null) return; _open = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); c = _stop; } c.Cancel(); }
        public void Resume() { TaskCompletionSource<bool> o; lock (_l) { o = _open; if (o == null) return; _open = null; _stop = new CancellationTokenSource(); } o.TrySetResult(true); }
        /// <summary>멈춰 있으면 이어서 할 때까지 (취소하면 예외)</summary>
        public async Task WaitAsync(CancellationToken ct)
        {
            while (true) { Task t; lock (_l) t = _open?.Task; if (t == null) return; var off = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); using (ct.Register(() => off.TrySetResult(true))) await Task.WhenAny(t, off.Task).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); }
        }
        public void Dispose() => Resume();
    }

    /// <summary>파일 받기: 끊기거나 멈춘 곳에서 이어서, 다 받으면 SHA-256 을 견주고 다르면 지움</summary>
    public static class Fetch
    {
        sealed class Wrong : IOException { public Wrong(string m) : base(m) { } }
        public static async Task GetAsync(string url, string path, long size, string sha, Action<double> progress, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(sha)) throw new ArgumentException("sha"); Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path)) { if (await Task.Run(() => Trust.Hash(path)).ConfigureAwait(false) == sha) { progress?.Invoke(1); return; } File.Delete(path); }
            string part = path + "." + sha.Substring(0, 12) + ".part";   // 이름에 확인 값이 들어 있어 다른 판의 조각과 섞이지 않음
            for (int tries = 0; ; tries++)
            {
                bool resumed = File.Exists(part) && new FileInfo(part).Length > 0;
                try { await OnceAsync(url, part, size, sha, progress, ct).ConfigureAwait(false); break; }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    if (ex is Wrong) { Drop(part); if (!resumed || tries > 1) throw; Kit.Log("이어 받은 파일이 맞지 않아 처음부터 다시: " + Path.GetFileName(path)); continue; }
                    int code = ex.HResult & 0xFFFF; if (code == 112 || code == 39 || code == 28 && !(ex is HttpRequestException)) { Drop(part); throw new IOException(I18n.T("디스크에 자리가 모자라 받지 못했습니다.")); }
                    if (tries > 1 || !(ex is IOException || ex is HttpRequestException)) throw;
                    Kit.Log("받다가 끊겨 이어서 받음: " + Path.GetFileName(path) + " — " + ex.GetBaseException().Message); await Task.Delay(1000, ct).ConfigureAwait(false);
                }
            }
            if (File.Exists(path)) File.Delete(path); File.Move(part, path); progress?.Invoke(1);
        }
        static void Drop(string f) { try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        static async Task OnceAsync(string url, string part, long size, string sha, Action<double> progress, CancellationToken ct)
        {
            // 멈춘 연결의 읽기는 취소 신호를 듣지 않기도 해서, 읽기와 '멈춤 · 취소' 가운데 먼저 오는 것을 봄
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                var off = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); stop.Token.Register(() => off.TrySetResult(true));
                async Task<TR> Or<TR>(Task<TR> t)
                {
                    stop.CancelAfter(Updater.StallSeconds * 1000); if (await Task.WhenAny(t, off.Task).ConfigureAwait(false) == t && !t.IsCanceled) return await t.ConfigureAwait(false); _ = t.ContinueWith(x => x.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    ct.ThrowIfCancellationRequested(); throw new IOException(I18n.F("{0}초 동안 아무것도 오지 않아 받기를 멈췄습니다. 인터넷 연결을 확인하고 다시 해 보세요.", Updater.StallSeconds));
                }
                HttpResponseMessage resp = null;
                try
                {
                    using (var dst = new FileStream(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 1 << 16, true))
                    {
                        long have = dst.Length; if (size > 0 && have > size) { dst.SetLength(0); have = 0; }
                        if (size <= 0 || have < size)
                        {
                            var q = new HttpRequestMessage(HttpMethod.Get, url); if (have > 0) q.Headers.Range = new RangeHeaderValue(have, null);
                            resp = await Or(Updater.Http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, stop.Token)).ConfigureAwait(false); int code = (int)resp.StatusCode;
                            if (code == 416) { dst.SetLength(0); throw new IOException("416"); }
                            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(code == 404 ? I18n.T("릴리스에 이 파일이 없습니다 (404)") : code == 403 || code == 429 ? I18n.F("GitHub 이 지금은 받기를 막고 있습니다. 잠시 뒤 다시 해 보세요 ({0})", code) : I18n.F("서버가 파일을 주지 않았습니다 ({0})", code));
                            if (code != 206 || resp.Content.Headers.ContentRange?.From != have) { if (code == 206) throw new IOException("206"); dst.SetLength(0); have = 0; }   // 이어 주지 않는 서버: 처음부터
                            long total = resp.Content.Headers.ContentLength is long n0 ? have + n0 : size, done = have; if (size > 0 && total > 0 && total != size) { dst.SetLength(0); throw new IOException(I18n.F("받은 크기가 맞지 않습니다 ({0} / {1})", total, size)); }
                            dst.Position = have; var src = await Or(resp.Content.ReadAsStreamAsync()).ConfigureAwait(false); var buf = new byte[1 << 16]; int n; var last = Stopwatch.StartNew();
                            while ((n = await Or(src.ReadAsync(buf, 0, buf.Length)).ConfigureAwait(false)) > 0)
                            {
                                await dst.WriteAsync(buf, 0, n).ConfigureAwait(false); done += n; if (size > 0 && done > size) { dst.SetLength(0); throw new IOException(I18n.F("받은 크기가 맞지 않습니다 ({0} / {1})", done, size)); }
                                if (total > 0 && last.ElapsedMilliseconds > 100) { last.Restart(); progress?.Invoke(Math.Min(1, done / (double)total)); }
                            }
                            if (total > 0 && done != total) throw new IOException(I18n.F("받은 크기가 맞지 않습니다 ({0} / {1})", done, total));
                        }
                        dst.Flush(true);
                    }
                }
                finally { if (resp != null) { var r = resp; _ = Task.Run(() => { try { r.Dispose(); } catch (Exception) { } }); } }   // 멈춘 연결을 닫는 일도 오래 걸릴 수 있어 따로
            }
            if (await Task.Run(() => Trust.Hash(part)).ConfigureAwait(false) != sha) throw new Wrong(I18n.T("받은 파일이 릴리스의 것과 달라 지웠습니다. 잠시 뒤 다시 해 보세요."));
        }
    }

    /// <summary>설치는 한 번에 하나: 창 · 명령줄 · 다른 판의 NowDock 이 함께 돌아도 서로의 파일을 덮어쓰지 않게 차례를 지킴 (프로그램이 꺼지면 저절로 풀림)</summary>
    public sealed class InstallLock : IDisposable
    {
        FileStream _f;
#if LINUX
        static string Where => Path.Combine(Kit.CacheHome, "NAMU.LABS", "install.lock");
#else
        static string Where => Path.Combine(Path.GetTempPath(), "NAMU.LABS", "install.lock");
#endif
        static FileStream Try() { Directory.CreateDirectory(Path.GetDirectoryName(Where)); try { return new FileStream(Where, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { return null; } }
        public static async Task<InstallLock> TakeAsync(Action<string> say, CancellationToken ct)
        {
            for (bool told = false; ; told = true) { var f = Try(); if (f != null) return new InstallLock { _f = f }; if (!told) say?.Invoke("다른 NowDock 이 설치하는 중이라 끝나기를 기다립니다…"); await Task.Delay(300, ct).ConfigureAwait(false); }
        }
        public static bool Busy { get { var f = Try(); f?.Dispose(); return f == null; } }
        public void Dispose() { _f?.Dispose(); _f = null; }
    }

    /// <summary>하던 일 적어 두기: PC 가 꺼지거나 프로그램이 죽어 끝내지 못한 설치 · 업데이트를 다음에 켰을 때 알려 줌</summary>
    public static class Journal
    {
        static string Where => Path.Combine(Kit.DataDir, "unfinished.json");
        public static void Begin(string op, IEnumerable<(string id, string to)> items) { try { Trust.Write(Where, MiniJson.Write(MiniJson.O("op", op, "at", DateTime.UtcNow.ToString("o"), "items", items.Select(x => (object)MiniJson.O("id", x.id, "to", x.to ?? "")).ToList()))); } catch (Exception ex) { Kit.Log("하던 일 적기 실패: " + ex.Message); } }
        public static void End() { try { File.Delete(Where); } catch (Exception) { } }
        /// <summary>끝나지 않은 것 (앱 · 가려던 버전). 이미 그 버전이면 뺌. 다른 NowDock 이 지금 하는 중이면 빈 목록</summary>
        public static List<AppEntry> Left()
        {
            var l = new List<AppEntry>(); if (!File.Exists(Where)) return l;
            try
            {
                if (InstallLock.Busy) return l; var j = MiniJson.Parse(File.ReadAllText(Where, Encoding.UTF8)); string op = MiniJson.Str(j, "op");
                foreach (var o in MiniJson.Arr(MiniJson.Get(j, "items")) ?? new List<object>()) { var a = Catalog.Find(Catalog.Apps, MiniJson.Str(o, "id") ?? ""); var to = Updater.Parse(MiniJson.Str(o, "to")); if (a != null && !(a.Installed && (to == null || a.InstalledVer >= to)) && !(op == "update" && !a.Installed && a.Latest == null)) l.Add(a); }
                if (l.Count == 0) End();
            }
            catch (Exception ex) { Kit.Log("하던 일 읽기 실패: " + ex.Message); End(); }
            return l;
        }
    }
}

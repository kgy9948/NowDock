// 여러 앱을 한꺼번에 설치 · 업데이트 · 재설치 · 되돌리기 · 제거: 앱마다 지금 어디까지 했는지와 결과를 따로 적는다 (창 · '새 소식' · 명령줄이 같이 씀).
// 하나를 받지 못해도 나머지는 그대로 하고, 취소하면 이미 끝난 것은 끝난 것으로, 하지 않은 것은 '취소'로 남긴다. 잠시 멈추면 받은 만큼은 두었다가 이어서 받는다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace LauncherNow
{
    public enum Step { Wait, Get, Ready, Install, Done }
    public sealed class BatchItem
    {
        public AppEntry App; public Job Job; public string Error, File, Ver, Sha; public bool Cancelled;
        /// <summary>지금 어디까지 (Get 은 At = 0~1)</summary>
        public Step Step; public double At;
        /// <summary>정해진 릴리스로 (되돌리기 등). null 이면 최신</summary>
        public ReleaseInfo Pick;
        /// <summary>설치는 됐고 Windows 를 다시 시작하면 끝남</summary>
        public bool Restart => Job != null && (Job.Code == 3010 || Job.Code == 1641);
        public bool Good => Job != null && (Job.Code == 0 || Restart);
        /// <summary>기록 · 오류 창에 적을 말</summary>
        public string Result => Good ? Restart ? "성공 · 다시 시작하면 끝남" : "성공" : Cancelled ? "취소했습니다" : "실패 · " + Error;
    }

    /// <summary>한꺼번에 하는 일을 밖에서 보고 멈추는 손잡이</summary>
    public sealed class BatchRun { public List<BatchItem> Items = new List<BatchItem>(); public readonly Gate Gate = new Gate(); public readonly CancellationTokenSource Stop = new CancellationTokenSource(); public string Say; public Dictionary<string, ReleaseInfo> Picks; public bool Installing => Items.Any(x => x.Step == Step.Install); }

    public static partial class Ops
    {
        /// <summary>op = install · import · update · reinstall · back · uninstall. scope: 새로 설치할 때 모든 사용자로 할지 (null = 설정대로). interactive: 설치 창을 띄워도 되는지. before: 파일을 다 받은 뒤, 설치하기 바로 전. run: 진행을 보고 멈출 손잡이</summary>
        public static async Task<List<BatchItem>> BatchAsync(List<AppEntry> apps, string op, Func<AppEntry, bool?> scope, bool interactive, bool parallel, Action<double, string> progress, CancellationToken ct, Func<Task> before = null, BatchRun run = null)
        {
            run = run ?? new BatchRun(); var items = apps.Select(a => { ReleaseInfo p = null; run.Picks?.TryGetValue(a.Id, out p); return new BatchItem { App = a, Pick = p, Ver = op == "uninstall" ? a.InstalledVersion : (p ?? a.Latest)?.VerText }; }).ToList(); run.Items = items;
            InstallLock one = null; bool noted = false;
            try
            {
                try { one = await InstallLock.TakeAsync(m => { run.Say = m; progress(0, m); }, ct); run.Say = null; } catch (OperationCanceledException) { foreach (var x in items) x.Cancelled = true; return items; }
                if (op != "uninstall") { noted = true; Journal.Begin(op, items.Select(x => (x.App.Id, x.Ver))); }
                if (op == "uninstall") foreach (var x in items) { x.Job = UninstallJob(x.App); if (x.Job == null) x.Error = "제거 방법을 찾지 못했습니다"; }
                else
                {
                    async Task Get(BatchItem x, Action<double, string> p)
                    {
                        while (true)
                        {
                            try { await run.Gate.WaitAsync(ct); } catch (OperationCanceledException) { return; }
                            using (var both = CancellationTokenSource.CreateLinkedTokenSource(ct, run.Gate.Token))
                                try { x.Step = Step.Get; await GetOne(x, op, (v, m) => { x.At = Math.Min(1, v / 0.8); p(v, m); }, both.Token); x.Step = Step.Ready; x.At = 1; return; }
                                catch (Exception ex)
                                {
                                    if (ct.IsCancellationRequested) return; if (both.IsCancellationRequested) { x.Step = Step.Wait; continue; }   // 잠시 멈춤: 이어서 하면 받은 데부터
                                    Kit.Log(x.App.Name + " 받기 실패: " + ex.GetBaseException().Message); x.Step = Step.Done; x.Error = I18n.F("받지 못했습니다: {0}", I18n.T(ex.GetBaseException().Message)); return;
                                }
                        }
                    }
                    if (parallel && items.Count > 1)
                    {
                        // 🧪 동시에 받기 (3개까지)
                        var part = new double[items.Count];
                        using (var gate = new SemaphoreSlim(3))
                            await Task.WhenAll(items.Select(async (x, k) =>
                            {
                                await gate.WaitAsync();
                                try { if (!ct.IsCancellationRequested) await Get(x, (p, m) => { part[k] = p; progress(part.Sum() / items.Count, m != null ? I18n.F("동시에 받는 중 ({0}개)…", items.Count) : null); }); }
                                finally { gate.Release(); }
                            }));
                    }
                    else for (int k = 0; k < items.Count && !ct.IsCancellationRequested; k++) { int kk = k; await Get(items[k], (p, m) => progress((kk + p) / items.Count * 0.8, m)); }
                    if (!ct.IsCancellationRequested) foreach (var x in items.Where(x => x.File != null))
                        try { var j = InstallJob(x.App, x.File, interactive && !x.App.Installed, scope?.Invoke(x.App), x.Sha); x.Error = Room(x.App, j); if (x.Error == null) x.Job = j; else x.Step = Step.Done; }
                        catch (Exception ex) { x.Error = I18n.T(ex.GetBaseException().Message); x.Step = Step.Done; }
                }
                var todo = items.Where(x => x.Job != null).ToList();
                if (todo.Count > 0 && !ct.IsCancellationRequested)
                {
                    try { await run.Gate.WaitAsync(ct); if (before != null) await before(); await RunJobsAsync(todo.Select(x => x.Job).ToList(), progress, ct, run.Gate, (j, start) => { var x = todo.First(y => y.Job == j); x.Step = start ? Step.Install : Step.Done; }); } catch (OperationCanceledException) { }
                }
            }
            finally { if (noted) Journal.End(); one?.Dispose(); }
            foreach (var x in items)
            {
                x.Step = Step.Done; if (x.Error != null) continue;
                if (x.Job == null || x.Job.Code == int.MinValue || Cancelled(x.Job)) { x.Cancelled = true; continue; }
                if (!x.Good) x.Error = I18n.T(Explain(x.Job.Code)) + (string.IsNullOrEmpty(x.Job.Output) || x.Job.Code == -1223 ? "" : " — " + I18n.T(x.Job.Output));
            }
            return items;
        }

        /// <summary>한 앱의 설치 파일 받기 (어느 릴리스인지 정하고, 확인 값까지)</summary>
        static async Task GetOne(BatchItem x, string op, Action<double, string> p, CancellationToken ct)
        {
            var a = x.App; var r = x.Pick;
            // 재설치는 지금 버전 그대로: 정식보다 앞선 베타를 쓰는데 '재설치'가 옛 정식으로 되돌리면 안 됨
            if (r == null && op == "reinstall" && a.InstalledVer != null && a.Latest?.Ver < a.InstalledVer) r = Catalog.Exact(a) ?? throw new IOException(I18n.F("지금 버전 v{0} 의 설치 파일을 찾지 못했습니다. 새 버전이 나오면 업데이트하세요.", a.InstalledVersion));
            r = r ?? a.Latest; var f = Catalog.AssetFor(a, r) ?? throw new InvalidOperationException(a.Name + " 은(는) 아직 받을 수 있는 릴리스가 없습니다.");
            var i = Trust.Info(r, f.Key); x.Ver = r.VerText; x.Sha = i.sha ?? await Trust.DigestAsync(a, r, f.Key, f.Value); x.File = await DownloadAsync(a, f.Value, f.Key, r.VerText, i.size, p, ct, x.Sha, r);
        }
    }
}

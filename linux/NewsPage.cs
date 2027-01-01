// '새 소식' 화면 (Windows 판의 src/NewsPage.cs 와 같은 일): 내 버전 뒤로 달라진 점 · 고른 것 한꺼번에 업데이트 (잠시 멈춤 · 다시) · 써 볼 것 · 전 버전으로
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;

namespace LauncherNow
{
    /// <summary>네모 체크 + 여러 줄이 되는 글 (목록에서 고르기 · 써 본 것 지우기)</summary>
    sealed class Tick : ToggleButton
    {
        readonly Border _box; readonly Avalonia.Controls.Shapes.Path _v; readonly TextBlock _text; public Action<bool> Toggled;
        public Tick(string text, bool on, string say = null)
        {
            _v = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M4,9L8,13L14,5"), Stroke = T.AccentText, StrokeThickness = 2 }; _box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.2), Child = _v, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) }; _text = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = T.FontSize, Foreground = T.Text };
            IsChecked = on; Cursor = new Cursor(StandardCursorType.Hand); Padding = new Thickness(2, 4); HorizontalAlignment = HorizontalAlignment.Stretch; AutomationProperties.SetName(this, say ?? text); DockPanel.SetDock(_box, Dock.Left); var d = new DockPanel { Children = { _box } }; if (!string.IsNullOrEmpty(text)) d.Children.Add(_text);
            Template = new FuncControlTemplate<Tick>((o, s) => { (d.Parent as Border)?.SetValue(Border.ChildProperty, null); return new Border { Background = T.Clear, [!Border.PaddingProperty] = o[!PaddingProperty], Child = d }; }); Paint();
        }
        void Paint() { bool on = IsChecked == true; _box.Background = on ? T.Accent : T.Input; _box.BorderBrush = on ? T.Accent : T.InputBorder; _v.IsVisible = on; _text.Foreground = on && Toggled != null ? T.SubText : T.Text; }
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property != IsCheckedProperty || _box == null) return; Paint(); Toggled?.Invoke(IsChecked == true); }
    }

    public sealed partial class MainWindow
    {
        static BatchRun _run; static List<BatchItem> _last = new(); static readonly HashSet<string> _off = new(), _wide = new(); DispatcherTimer _tick; TextBlock _runText; readonly List<(BatchItem x, TextBlock t, TProgress p)> _rows = new(); TButton _goBtn;
        static List<AppEntry> NewsApps => LinuxApps.All.Where(a => a.HasUpdate && LinuxApps.Of(a).Source == "now").OrderBy(a => a.Skipped).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        static bool IsPicked(AppEntry a) => !_off.Contains(a.Id) && (!a.Skipped || _off.Contains("+" + a.Id));
        static void PickIt(AppEntry a, bool on) { if (on) { _off.Remove(a.Id); if (a.Skipped) _off.Add("+" + a.Id); } else { _off.Add(a.Id); _off.Remove("+" + a.Id); } }

        void NewsPage(StackPanel f)
        {
            _rows.Clear(); _runText = null; _goBtn = null; var ups = _run != null ? _run.Items.Select(x => x.App).ToList() : NewsApps; var tries = Tries.All();
            Header(f, _run != null ? "업데이트하는 중이에요" : ups.Count > 0 ? I18n.F("새 버전이 나온 앱이 {0}개 있어요", ups.Count) : _busy ? "새 소식" : LinuxApps.All.Any(a => a.Installed && LinuxApps.NotChecked(a)) ? "새 버전을 확인하지 못했어요" : "새로 나온 버전이 없어요", _busy ? "새 버전을 확인하는 중입니다." : ups.Count > 0 ? "지금 쓰는 버전 뒤로 달라진 점입니다. 고른 앱만 한꺼번에 업데이트합니다." : tries.Count > 0 ? "업데이트한 뒤 아직 써 보지 않은 것이 아래에 있습니다." : "앱이 업데이트되면 무엇이 달라졌는지 여기에 모입니다.");
            if (Catalog.OldNote != null) f.Children.Add(L.Note(Catalog.OldNote, true)); var acts = new List<Control>();
            if (_run != null)
            {
                _runText = L.Text(" "); f.Children.Add(_runText); bool paused = _run.Gate.Paused; _goBtn = new TButton(paused ? "이어서 하기" : "잠시 멈춤", paused ? BtnKind.Primary : BtnKind.Normal, paused ? "play" : "pause", () => { if (_run == null) return; if (_run.Gate.Paused) _run.Gate.Resume(); else _run.Gate.Pause(); RefreshPage(); }); acts.Add(_goBtn); acts.Add(new TButton("그만두기", BtnKind.Normal, "stop", () => { _run?.Stop.Cancel(); Tick_(); }));
                if (_tick == null) { _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; _tick.Tick += (s, e) => Tick_(); } _tick.Start();
            }
            else
            {
                if (ups.Count > 0)
                {
                    _goBtn = new TButton("", BtnKind.Primary, "download", () => { var go = NewsApps.Where(IsPicked).ToList(); if (go.Count > 0) _ = RunSheet(go); }); acts.Add(_goBtn); var bad = _last.Where(x => x.Error != null && ups.Contains(x.App)).Select(x => x.App).ToList(); if (bad.Count > 0) acts.Add(new TButton(I18n.F("못 한 것만 다시 ({0})", bad.Count), BtnKind.Normal, "refresh", () => _ = RunSheet(bad)));
                    acts.Add(new TButton(ups.All(IsPicked) ? "모두 풀기" : "모두 고르기", BtnKind.Normal, null, () => { bool all = NewsApps.All(IsPicked); foreach (var a in NewsApps) PickIt(a, !all); RefreshPage(); }));
                }
                acts.Add(new TButton("새로 고침", BtnKind.Ghost, "refresh", () => { _last.Clear(); _ = Refresh_(true); }) { IsEnabled = !_busy });
            }
            f.Children.Add(L.Row(acts.ToArray())); if (_run == null && ups.Count > 0 && Ops.Tight(ups) is { } tight) f.Children.Add(L.Note(tight, true)); foreach (var a in ups) f.Children.Add(NewsCard(a)); GoText(); if (_run != null) Tick_();
            if (tries.Count == 0) return; f.Children.Add(L.Stack(L.Bold("써 볼 것", 16.5), L.Text("업데이트로 달라진 것 가운데 아직 써 보지 않은 것입니다. 써 본 것은 체크해 지우세요.", true))); foreach (var it in tries) f.Children.Add(TryCard(it));
        }
        static Control Points(IEnumerable<string> l) { var s = new StackPanel { Spacing = 4 }; foreach (var p in l) { var dot = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(3), Background = T.Accent, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(1, 7, 9, 0) }; DockPanel.SetDock(dot, Dock.Left); s.Children.Add(new DockPanel { Children = { dot, new TextBlock { Text = p, TextWrapping = TextWrapping.Wrap, FontSize = T.FontSize, Foreground = T.Text } } }); } return s; }
        Control NewsCard(AppEntry a)
        {
            var n = News.For(a); var all = n.Points; var item = _run?.Items.FirstOrDefault(x => x.App == a) ?? _last.FirstOrDefault(x => x.App.Id == a.Id && (x.Error != null || x.Cancelled)); var c = new TCard(null, null, true) { Padding = new Thickness(16, 14) }; int rest = all.Count - 3;
            string ver = "v" + a.InstalledVersion + a.BetaText + "  →  v" + a.Latest.VerText + (a.Latest.Pre ? " " + I18n.T("베타") : "") + (a.LatestAssetSize > 0 ? "  ·  " + Kit.Size(a.LatestAssetSize) : "") + (a.Latest.Published > DateTime.MinValue ? "  ·  " + a.Latest.Published.ToLocalTime().ToString("yyyy-MM-dd") : "") + (a.Skipped ? "  ·  " + I18n.T("건너뜀") : ""); if (LinuxApps.Replaced(a)) ver = "v" + a.InstalledVersion + " · " + I18n.T("같은 버전의 고친 파일이 나왔습니다");
            var st = new TextBlock { Text = item?.Error is { } er ? I18n.T(er) : item?.Cancelled == true ? I18n.T("취소했습니다") : ver, FontSize = 12.5, Foreground = item?.Error != null ? T.Danger : a.Skipped ? T.SubText : T.Warn, TextWrapping = TextWrapping.Wrap }; var icon = new AppIcon(a, 42) { Margin = new Thickness(0, 0, 13, 0) }; DockPanel.SetDock(icon, Dock.Left); var head = new DockPanel();
            if (_run == null) { var t = new Tick("", IsPicked(a), a.Name + " " + ver) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 4, 0) }; t.Toggled = on => { PickIt(a, on); GoText(); }; DockPanel.SetDock(t, Dock.Left); head.Children.Add(t); }
            var bs = L.Row(_run == null ? new TButton(a.Skipped ? "다시 알리기" : "건너뛰기", BtnKind.Ghost, null, () => { Skip(a, !a.Skipped); _off.Remove("+" + a.Id); RefreshPage(); }) : null, new TButton("모두 보기", BtnKind.Normal, null, () => _ = NotesDialog(a))); DockPanel.SetDock(bs, Dock.Right); bs.VerticalAlignment = VerticalAlignment.Top; bs.Margin = new Thickness(10, 0, 0, 0);
            head.Children.Add(icon); head.Children.Add(bs); head.Children.Add(new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { L.Bold(a.Name, 16), st } }); c.Full(head, Points(all.Take(3).Select(p => p.Text))); if (rest > 0) c.Full(L.Text(I18n.F("그 밖에 {0}가지", rest) + (n.Items.Count > 1 ? " · " + I18n.F("릴리스 {0}개", n.Items.Count) : ""), true)); else if (n.Missing != null) c.Full(L.Text(n.MissingText, true));
            if (_run != null && item != null) { var bar = new TProgress(0) { Value = item.At, HorizontalAlignment = HorizontalAlignment.Stretch }; c.Full(bar); _rows.Add((item, st, bar)); } return c;
        }
        void GoText() { if (_run != null || _goBtn == null) return; var go = NewsApps.Where(IsPicked).ToList(); if (NewsApps.Count == 0) return; long n = go.Sum(a => a.LatestAssetSize); _goBtn.Text = go.Count == 0 ? I18n.T("고른 앱이 없습니다") : I18n.F("고른 {0}개 업데이트", go.Count) + (n > 0 ? " (" + Kit.Size(n) + ")" : ""); _goBtn.IsEnabled = go.Count > 0; }
        void Tick_()
        {
            var run = _run; if (run == null || Page != "news" || _runText == null) { _tick?.Stop(); return; } bool stop = run.Stop.IsCancellationRequested, pause = run.Gate.Paused; _runText.Text = stop ? I18n.T("그만두는 중… 지금 하던 것만 마치고 멈춥니다.") : pause && run.Items.All(x => x.Step != Step.Install) ? I18n.T("멈춰 두었습니다. 받은 만큼은 그대로 있고, 이어서 하면 거기서부터 받습니다.") : I18n.F("{0}개 가운데 {1}개 끝남", run.Items.Count, run.Items.Count(x => x.Step == Step.Done)) + (run.Say != null ? "  ·  " + I18n.T(run.Say) : ""); _goBtn.IsEnabled = !stop;
            foreach (var (x, t, p) in _rows) { p.Value = x.Step is Step.Install or Step.Done ? 1 : x.At; t.Foreground = x.Good ? T.Good : x.Error != null ? T.Danger : x.Step == Step.Wait ? T.SubText : T.Accent; t.Text = x.Good ? I18n.T("끝남") : x.Error != null ? I18n.T(x.Error) : x.Cancelled ? I18n.T("취소했습니다") : x.Step switch { Step.Get => I18n.F("받는 중… {0}%", (int)(x.At * 100)), Step.Install => I18n.T("설치 중…"), _ => pause ? I18n.F("멈춤 · {0}% 받음", (int)(x.At * 100)) : I18n.T("차례를 기다림") }; }
        }
        async Task RunSheet(List<AppEntry> apps)
        {
            if (_run != null || apps.Count == 0) return; var open = apps.Where(a => LinuxApps.Running(a).Count > 0).Select(a => a.Name).ToList(); var run = _run = BatchRun.Of(apps); _last.Clear(); Catalog.Working++; Working++; if (Page != "news") ShowPage("news"); else RefreshPage();
            try { await Task.Run(() => Ops.RunAsync(run, "update", LauncherNow.Labs.On(LauncherNow.Labs.Parallel))); } catch (Exception ex) { Kit.Log("업데이트 실패: " + ex); foreach (var x in run.Items.Where(x => !x.Good)) x.Error ??= Kit.Why(ex); } finally { Catalog.Working--; Working--; _run = null; }
            _last = run.Items; await Task.Run(() => { Catalog.RefreshInstalled(); Tries.Look(); }); _key = null; OnCatalog(); if (Page == "news") RefreshPage(); var good = run.Items.Where(x => x.Good).Select(x => x.App.Name).ToList(); int bad = run.Items.Count(x => x.Error != null);
            string s = (good.Count > 0 ? I18n.F("{0} 을(를) 업데이트했습니다.", string.Join(", ", good)) : "") + (bad > 0 ? " " + I18n.F("{0}개는 하지 못했습니다. 까닭은 앱 줄에 적혀 있습니다.", bad) : ""); var again = good.Intersect(open).ToList(); if (again.Count > 0) s += " " + I18n.F("켜져 있던 {0} 은(는) 껐다가 다시 켜면 새 버전입니다.", string.Join(", ", again)); if (s.Trim().Length > 0) Banner(s.Trim(), ("닫기", () => Banner(null), false));
        }

        // ── 써 볼 것 ──
        Control TryCard(TryItem it)
        {
            var a = it.App; var c = new TCard(null, null, true) { Padding = new Thickness(16, 14) }; var icon = new AppIcon(a, 36) { Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(icon, Dock.Left); var left = L.Text("", true); void Say() => left.Text = (it.From.Length > 0 ? "v" + it.From + " → " : "") + "v" + it.To + (it.Beta ? " " + I18n.T("베타") : "") + "  ·  " + it.At.ToLocalTime().ToString("yyyy-MM-dd") + "  ·  " + I18n.F("남은 것 {0}가지", it.Left); Say();
            c.Full(new DockPanel { Children = { icon, L.Stack(L.Bold(a.Name), left) } }); var todo = it.Points.Select((p, i) => (p, i)).Where(x => !x.p.Done).ToList(); var show = _wide.Contains(it.Id) ? todo : todo.Take(5).ToList(); var box = new StackPanel { Spacing = 1 };
            foreach (var (p, i) in show) { var k = new Tick(p.Text, false); k.Toggled = on => { it.Points[i].Done = on; Tries.Done(it.Id, i, on); Say(); if (it.Left == 0) DispatcherTimer.RunOnce(() => { RefreshPage(); Toast(I18n.F("{0} 의 달라진 것을 모두 써 봤습니다.", a.Name)); }, TimeSpan.FromMilliseconds(500)); }; box.Children.Add(k); }
            c.Full(box, L.Row(new TButton("열어 보기", BtnKind.Normal, "play", () => Run(a)), todo.Count > show.Count ? new TButton(I18n.F("{0}가지 더 보기", todo.Count - show.Count), BtnKind.Ghost, null, () => { _wide.Add(it.Id); RefreshPage(); }) : null, new TButton("모두 써 봤어요", BtnKind.Ghost, null, () => { Tries.Done(it.Id, -1); RefreshPage(); }), new TButton("문제가 있어요…", BtnKind.Ghost, null, () => _ = Trouble(a, it)))); return c;
        }
        async Task Trouble(AppEntry a, TryItem it)
        {
            var r = LinuxApps.Of(a).Source == "now" ? Tries.Before(a) : null; var box = new TInput(0, "무엇이 이상한가요? (적지 않아도 됩니다)", "", 4); var b = new List<string>(); if (r != null) b.Add(I18n.F("v{0} 로 되돌리기…", r.VerText)); b.Add("메일로 알리기"); b.Add("닫기");
            int k = await Dialogs.Custom(this, I18n.F("{0} 에 문제가 있나요?", a.Name), I18n.F("지금 v{0} 을(를) 쓰고 있습니다. 전 버전으로 되돌려 쓰거나, 무엇이 이상한지 적어 메일로 알려 주세요. 메일은 보내기 전에 내용을 보고 고칠 수 있습니다.", a.InstalledVersion), b.ToArray(), d => d.Body.Children.Add(box), 560); if (k < 0 || k == b.Count - 1) return; if (r != null && k == 0) { await Back(a, r); return; }
            Kit.Open("mailto:" + Support.Email + "?subject=" + Uri.EscapeDataString(a.Name + " " + a.InstalledVersion) + "&body=" + Uri.EscapeDataString((box.Text ?? "") + "\n\n" + a.Name + " " + (it?.From.Length > 0 ? it.From + " → " : "") + a.InstalledVersion + "\nLinux " + Kit.Arch));
        }
        /// <summary>전 버전으로 되돌리기. 방금 물러난 버전은 다시 권하지 않음</summary>
        async Task Back(AppEntry a, ReleaseInfo r)
        {
            if (!await Dialogs.Confirm(this, I18n.F("{0} 을(를) v{1} 에서 v{2} 로 되돌릴까요?", a.Name, a.InstalledVersion, r.VerText) + "\n\n" + I18n.T("앱의 설정과 데이터는 그대로 둡니다. 옛 버전은 새 버전이 만든 설정을 읽지 못할 수 있습니다.") + (a.Latest?.Ver > r.Ver ? "\n\n" + I18n.F("v{0} 은(는) 다시 권하지 않습니다. 더 새 버전이 나오면 알려 드립니다.", a.Latest.VerText) : ""), "전 버전으로", danger: true)) return; string was = a.InstalledVersion;
            var run = new BatchRun { Items = new() { new BatchItem { App = a, Ver = r.VerText, Pick = r } } }; Catalog.Working++; try { await Dialogs.Progress(this, "전 버전으로", async (p, ct) => { using var reg = ct.Register(() => run.Stop.Cancel()); var t = Task.Run(() => Ops.RunAsync(run, "back", false)); while (!t.IsCompleted) { p(run.Items[0].At * .92, run.Say); await Task.WhenAny(t, Task.Delay(150)); } await t; }); } finally { Catalog.Working--; }
            var x = run.Items[0]; await Task.Run(Catalog.RefreshInstalled); if (x.Good) Tries.WentBack(a, r); await Task.Run(() => Tries.Look()); _key = null; OnCatalog(); if (Page == "news") RefreshPage(); if (x.Error != null) await Dialogs.Error(this, a.Name + ": " + I18n.T(x.Error)); else if (x.Good) { Toast(I18n.F("{0} v{1} 을(를) 설치했습니다.", a.Name, r.VerText)); EditionBack(a, r.VerText); }
        }
        partial void EditionBack(AppEntry a, string ver);
        async Task SetChannel(AppEntry a, bool beta)
        {
            if (Channel.Beta(a) == beta) return; if (beta && !await Dialogs.Confirm(this, I18n.F("{0} 의 베타 버전도 받을까요?", a.Name) + "\n\n" + I18n.T("베타는 먼저 써 보는 판이라 멈추거나 설정이 바뀔 수 있습니다. 이 앱에만 적용되고, 문제가 있으면 전 버전으로 되돌릴 수 있습니다."), "베타도 받기")) return; Channel.SetBeta(a, beta); _key = null; OnCatalog(); if (Page == "news") RefreshPage(); if (!beta && a.Beta) Toast(I18n.F("{0} 은(는) 다음 정식 버전이 나올 때까지 지금 베타를 그대로 씁니다.", a.Name));
        }
        /// <summary>지난번에 끝내지 못한 것이 있으면 띠로</summary>
        void TellUnfinished()
        {
            var l = Journal.Left().Where(a => a.Released && LinuxApps.Of(a).Kind == AppKind.Linux).ToList(); if (l.Count == 0) return;
            Banner(I18n.F("지난번에 끝나지 않은 설치가 있습니다: {0}", string.Join(", ", l.Select(a => a.Name))), ("이어서 하기", async () => { Banner(null); var fresh = l.Where(a => !a.Installed).ToList(); var up = l.Where(a => a.Installed && a.HasUpdate).ToList(); if (fresh.Count > 0) await Do(fresh, "install"); if (up.Count > 0) await RunSheet(up); }, true), ("그만두기", () => { Journal.End(); Banner(null); }, false));
        }
    }
}

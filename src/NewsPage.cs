// '새 소식' 화면: 쓰는 앱마다 내 버전 뒤로 달라진 점을 보고, 고른 것을 한꺼번에 업데이트 (잠시 멈춤 · 이어서 · 실패한 것 다시).
// 그 아래 '써 볼 것': 업데이트했지만 아직 써 보지 않은 것. 써 보고 지우거나, 문제가 있으면 전 버전으로 되돌림.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace LauncherNow
{
    /// <summary>업데이트할 앱 한 줄: 고르기 · 버전 · 달라진 점 몇 줄 · 진행</summary>
    sealed class NewsRow : Panel
    {
        public readonly AppEntry App; readonly Image _icon; readonly List<string> _pts; readonly string _more, _ver; readonly FlowLayoutPanel _btns; bool _on; public Action<bool> Toggled; public Action Open;
        /// <summary>하는 중이거나 방금 한 일 (없으면 null)</summary>
        public BatchItem Item; public bool Paused;
        public bool On { get => _on; set { if (_on == value) return; _on = value; Toggled?.Invoke(value); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); Invalidate(); } }
        public NewsRow(AppEntry a, News n, bool on, BatchItem item, params Control[] buttons)
        {
            App = a; _on = on; Item = item; _icon = Catalog.Icon(a); var all = n.Points; _pts = all.Take(3).Select(p => p.Text).ToList(); int rest = all.Count - _pts.Count; _more = rest > 0 ? I18n.F("그 밖에 {0}가지", rest) + (n.Items.Count > 1 ? " · " + I18n.F("릴리스 {0}개", n.Items.Count) : "") : n.MissingText;
            _ver = "v" + a.InstalledVersion + a.BetaText + "  →  v" + a.Latest.VerText + (a.Latest.Pre ? " " + I18n.T("베타") : "") + (a.LatestAssetSize > 0 ? "  ·  " + Kit.Size(a.LatestAssetSize) : "") + (a.Latest.Published > DateTime.MinValue ? "  ·  " + a.Latest.Published.ToLocalTime().ToString("yyyy-MM-dd") : "") + (a.Skipped ? "  ·  " + I18n.T("건너뜀") : "");
            SetStyle(ControlStyles.Selectable | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); TabStop = true; Tag = "full"; BackColor = T.Cur.Surface; Margin = new Padding(0, 0, 0, T.Dpi(10));
            AccessibleRole = AccessibleRole.CheckButton; AccessibleName = a.Name + " " + _ver; AccessibleDescription = string.Join(". ", _pts);
            _btns = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Color.Transparent }; foreach (var b in buttons) { b.Margin = new Padding(T.Dpi(6), 0, 0, 0); _btns.Controls.Add(b); } Controls.Add(_btns); _btns.SizeChanged += (s, e) => Fit(); Fit();
        }
        protected override void Dispose(bool d) { if (d) _icon?.Dispose(); base.Dispose(d); }
        int Tx => T.Dpi(18 + 18 + 14 + 44 + 14); Rectangle Box => new Rectangle(T.Dpi(18), T.Dpi(30), T.Dpi(18), T.Dpi(18));
        const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
        int Line(string s, int w, Font f) => TextRenderer.MeasureText(s, f, new Size(Math.Max(40, w), 0), Wrap).Height;
        bool _fitting;
        void Fit()
        {
            if (_btns == null || _fitting) return; _fitting = true; var t = T.Cur; _btns.Location = new Point(Math.Max(Tx, Width - _btns.Width - T.Dpi(16)), T.Dpi(16)); bool low = Width - Tx - _btns.Width < T.Dpi(260);   // 좁은 창: 단추를 아래 줄로
            int y = T.Dpi(16) + T.Fh(24) + T.Fh(22) + T.Dpi(8), w = Width - Tx - T.Dpi(34); foreach (var p in _pts) y += Line(p, w, t.Font) + T.Dpi(4); if (_more != null) y += Line(_more, w, t.Small) + T.Dpi(2); if (low) { _btns.Location = new Point(Tx - T.Dpi(6), y + T.Dpi(6)); y += _btns.Height + T.Dpi(6); }
            int h = y + T.Dpi(14); if (Height != h) Height = h; _fitting = false;
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Fit(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left && Idle) On = !On; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = Idle ? Cursors.Hand : Cursors.Default; }
        bool Idle => Item == null || Item.Step == Step.Done && !Item.Good;
        protected override bool IsInputKey(Keys k) => k == Keys.Enter || k == Keys.Space || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space && Idle) { e.Handled = true; On = !On; } else if (e.KeyCode == Keys.Enter) { e.Handled = true; Open?.Invoke(); } }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        /// <summary>오른쪽 위에 적을 말과 색</summary>
        (string, Color) State()
        {
            var t = T.Cur; var x = Item; if (x == null) return (null, t.SubText); if (x.Good) return (I18n.T(x.Restart ? "다시 시작하면 끝남" : "끝남"), t.Good); if (x.Error != null) return (x.Error, t.Danger); if (x.Cancelled) return (I18n.T("취소했습니다"), t.SubText);
            switch (x.Step) { case Step.Get: return (I18n.F("받는 중… {0}%", (int)(x.At * 100)), t.Accent); case Step.Ready: return (I18n.T("받음 · 설치를 기다림"), t.Accent); case Step.Install: return (I18n.T("설치 중…"), t.Accent); default: return (Paused ? I18n.F("멈춤 · {0}% 받음", (int)(x.At * 100)) : I18n.T("차례를 기다림"), t.SubText); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            using (var p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), t.CardRadius)) { using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p); using (var pen = new Pen(Focused ? t.Accent : t.Border, Focused ? 2 : 1)) g.DrawPath(pen, p); }
            if (Idle) PointCheck.Mark(g, Box, _on, t);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; int ix = T.Dpi(50); g.DrawImage(_icon, ix, T.Dpi(17), T.Dpi(44), T.Dpi(44)); var one = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            int y = T.Dpi(16), right = _btns.Top < T.Dpi(40) ? _btns.Left - T.Dpi(8) : Width - T.Dpi(16); var (st, col) = State(); TextRenderer.DrawText(g, App.Name, t.CardTitle, new Rectangle(Tx, y, Math.Max(10, right - Tx), T.Fh(24)), t.Text, one); y += T.Fh(24);
            TextRenderer.DrawText(g, st ?? _ver, t.Small, new Rectangle(Tx, y, Math.Max(10, right - Tx), T.Fh(20)), st != null ? col : App.Skipped ? t.SubText : t.Warn, one); y += T.Fh(22) + T.Dpi(8); int w = Width - Tx - T.Dpi(34);
            foreach (var p in _pts) { int h = Line(p, w, t.Font); using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, Tx + 1, y + t.Font.Height / 2f - T.Dpi(2), T.Dpi(5), T.Dpi(5)); TextRenderer.DrawText(g, p, t.Font, new Rectangle(Tx + T.Dpi(14), y, w, h), t.Text, Wrap); y += h + T.Dpi(4); }
            if (_more != null) TextRenderer.DrawText(g, _more, t.Small, new Rectangle(Tx + T.Dpi(14), y, w, Line(_more, w, t.Small)), t.SubText, Wrap);
            if (Item != null && Item.Step != Step.Done) { int bw = Width - 2 * T.Dpi(18); var r = new Rectangle(T.Dpi(18), Height - T.Dpi(7), bw, T.Dpi(3)); using (var b = new SolidBrush(t.Border)) g.FillRectangle(b, r); r.Width = (int)(bw * (Item.Step == Step.Wait && !Paused ? 0 : Item.Step == Step.Install ? 1 : Item.At)); if (r.Width > 0) using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, r); }
        }
    }

    /// <summary>여러 줄이 되는 체크 한 가지 ('써 볼 것'의 한 줄)</summary>
    sealed class PointCheck : Control
    {
        bool _on; readonly string _ver; public Action<bool> Toggled;
        public PointCheck(string text, string ver, bool on) { _on = on; _ver = ver; Text = text; SetStyle(ControlStyles.Selectable | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); TabStop = true; Cursor = Cursors.Hand; BackColor = T.Cur.Surface; Dock = DockStyle.Top; AccessibleRole = AccessibleRole.CheckButton; AccessibleName = text; Height = T.Fh(26); }
        /// <summary>체크 네모 그리기 (고른 줄 · 써 본 줄이 같이 씀)</summary>
        public static void Mark(Graphics g, Rectangle r, bool on, Theme t)
        {
            using (var p = Theme.RoundRect(r, T.Dpi(4))) { using (var b = new SolidBrush(on ? t.Accent : t.Input)) g.FillPath(b, p); using (var pen = new Pen(on ? t.Accent : t.InputBorder)) g.DrawPath(pen, p); }
            if (on) using (var p = new Pen(t.AccentText, T.Dpi(2))) g.DrawLines(p, new[] { new PointF(r.X + r.Width * .24f, r.Y + r.Height * .52f), new PointF(r.X + r.Width * .43f, r.Y + r.Height * .71f), new PointF(r.X + r.Width * .78f, r.Y + r.Height * .3f) });
        }
        const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak; int X => T.Dpi(28);
        int Need() => Math.Max(T.Fh(24), TextRenderer.MeasureText(Text, T.Cur.Font, new Size(Math.Max(40, Width - X - T.Dpi(70)), 0), Wrap).Height + T.Dpi(7));
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); int h = Need(); if (Height != h) Height = h; }
        void Flip() { _on = !_on; AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); Invalidate(); Toggled?.Invoke(_on); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) Flip(); }
        protected override bool IsInputKey(Keys k) => k == Keys.Space || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { e.Handled = true; Flip(); } }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); g.Clear(t.Surface); Mark(g, new Rectangle(T.Dpi(2), T.Dpi(3), T.Dpi(16), T.Dpi(16)), _on, t); TextRenderer.DrawText(g, Text, t.Font, new Rectangle(X, T.Dpi(2), Width - X - T.Dpi(70), Height), _on ? t.SubText : t.Text, Wrap);
            TextRenderer.DrawText(g, "v" + _ver, t.Small, new Rectangle(Width - T.Dpi(66), T.Dpi(3), T.Dpi(62), T.Fh(20)), t.SubText, TextFormatFlags.NoPadding | TextFormatFlags.Right); if (Focused) ControlPaint.DrawFocusRectangle(g, new Rectangle(X - T.Dpi(4), 0, Width - X, Height - 1));
        }
    }

    public sealed partial class MainForm
    {
        // ── 하는 중인 업데이트 (창을 다시 만들어도 이어짐) ──
        static BatchRun _run; static List<BatchItem> _last = new List<BatchItem>(); static readonly HashSet<string> _off = new HashSet<string>(), _wide = new HashSet<string>(); static string _tight; System.Windows.Forms.Timer _tick; Label _runText; readonly List<NewsRow> _rows = new List<NewsRow>(); TButton _goBtn;
        static MainForm Live => Application.OpenForms.OfType<MainForm>().LastOrDefault(f => !f.IsDisposed);
        static List<AppEntry> NewsApps => Catalog.Apps.Where(a => a.Listed && a.Installed && a.HasUpdate && a.CanUpdate && !a.IsMc).OrderBy(a => a.Skipped).ThenBy(a => a.Name, Ko).ToList();
        bool IsPicked(AppEntry a) => !_off.Contains(a.Id) && (!a.Skipped || _off.Contains("+" + a.Id));

        void BuildNews(FlowLayoutPanel f)
        {
            var t = T.Cur; _rows.Clear(); _runText = null; _goBtn = null; var ups = _run != null ? _run.Items.Select(x => x.App).ToList() : NewsApps; var tries = Tries.All(); bool asking = Catalog.Apps.Any(a => a.Installed && a.Repo != null && a.Latest == null);
            Header(f, _run != null ? "업데이트하는 중이에요" : ups.Count > 0 ? I18n.F("새 버전이 나온 앱이 {0}개 있어요", ups.Count) : asking ? "새 소식" : Catalog.CheckError != null ? "새 버전을 확인하지 못했어요" : "새로 나온 버전이 없어요",
                ups.Count > 0 ? "지금 쓰는 버전 뒤로 달라진 점입니다. 고른 앱만 한꺼번에 업데이트합니다." : tries.Count > 0 ? "업데이트한 뒤 아직 써 보지 않은 것이 아래에 있습니다." : Catalog.CheckError != null ? I18n.T(Catalog.CheckError) : "앱이 업데이트되면 무엇이 달라졌는지 여기에 모입니다.");
            if (Catalog.OldNote != null) f.Controls.Add(new Label { Text = Catalog.OldNote, AutoSize = true, ForeColor = t.Warn, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(10)) });
            var bar = new List<Control>(); TButton B(string s, BtnKind k, Action act, string icon = null) { var b = new KButton(s, k) { Margin = new Padding(0, 0, T.Dpi(8), 0) }; b.Click += (o, e) => act(); bar.Add(b); return b; }
            if (_run != null)
            {
                _runText = L.Text(" ", false, 860); f.Controls.Add(_runText); bool paused = _run.Gate.Paused; _goBtn = B(paused ? "이어서 하기" : "잠시 멈춤", paused ? BtnKind.Primary : BtnKind.Normal, () => { if (_run == null) return; if (_run.Gate.Paused) _run.Gate.Resume(); else _run.Gate.Pause(); RefreshKeepScroll(); });
                B("그만두기", BtnKind.Normal, () => { _run?.Stop.Cancel(); Tick(); }); if (_tick == null) { _tick = new System.Windows.Forms.Timer { Interval = 200 }; _tick.Tick += (s, e) => Tick(); Disposed += (s, e) => _tick.Dispose(); } _tick.Start();
            }
            else if (ups.Count > 0)
            {
                _goBtn = B("", BtnKind.Primary, async () => { var go = NewsApps.Where(IsPicked).ToList(); if (go.Count > 0) await RunSheet(go); });
                var bad = _last.Where(x => x.Error != null && ups.Contains(x.App)).Select(x => x.App).ToList(); if (bad.Count > 0) B(I18n.F("못 한 것만 다시 ({0})", bad.Count), BtnKind.Normal, async () => await RunSheet(bad));
                B(ups.All(IsPicked) ? "모두 풀기" : "모두 고르기", BtnKind.Normal, () => { bool all = NewsApps.All(IsPicked); foreach (var a in NewsApps) Pick(a, !all); RefreshKeepScroll(); });
            }
            if (_run == null) { TButton re = null; re = B("새로 고침", BtnKind.Ghost, async () => { re.Enabled = false; _last.Clear(); await CheckAgain(); if (!re.IsDisposed) re.Enabled = true; }); }
            var row = L.Row(bar.ToArray()); row.Margin = new Padding(0, 0, 0, T.Dpi(14)); f.Controls.Add(row);
            if (_run == null && ups.Count > 0) { var w = L.Color_("", t.Warn); w.Margin = new Padding(0, 0, 0, T.Dpi(10)); f.Controls.Add(w); _ = Space(ups, w); }
            foreach (var a in ups)
            {
                var one = a; var item = _run?.Items.FirstOrDefault(x => x.App.Id == a.Id) ?? _last.FirstOrDefault(x => x.App.Id == a.Id && (x.Error != null || x.Cancelled)); var n = News.For(a); var see = new KButton("모두 보기"); see.Click += (s, e) => NotesDialog(one); TButton skip = null;
                if (_run == null) { skip = new KButton(a.Skipped ? "다시 알리기" : "건너뛰기", BtnKind.Ghost); skip.Click += (s, e) => { Kit.Set("skip." + one.Id, one.Skipped ? null : one.Latest.VerText); _off.Remove("+" + one.Id); OnCatalog(); RefreshKeepScroll(); }; }
                var r = new NewsRow(a, n, IsPicked(a), item, skip == null ? new Control[] { see } : new Control[] { skip, see }) { Open = () => NotesDialog(one) }; r.Toggled = on => { Pick(one, on); GoText(); }; _rows.Add(r); f.Controls.Add(r);
            }
            GoText(); if (_run != null) Tick(); if (tries.Count == 0) return;
            f.Controls.Add(new Label { Text = "써 볼 것", AutoSize = true, Font = t.CardTitle, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(14), 0, T.Dpi(2)) }); f.Controls.Add(new Label { Text = "업데이트로 달라진 것 가운데 아직 써 보지 않은 것입니다. 써 본 것은 체크해 지우세요.", AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(10)) }); foreach (var it in tries) f.Controls.Add(TryCard(it));
        }
        static void Pick(AppEntry a, bool on) { if (on) { _off.Remove(a.Id); if (a.Skipped) _off.Add("+" + a.Id); } else { _off.Add(a.Id); _off.Remove("+" + a.Id); } }
        void GoText() { if (_run != null || _goBtn == null || _goBtn.IsDisposed) return; var go = NewsApps.Where(IsPicked).ToList(); long n = go.Sum(a => a.LatestAssetSize); _goBtn.Text = go.Count == 0 ? I18n.T("고른 앱이 없습니다") : I18n.F("고른 {0}개 업데이트", go.Count) + (n > 0 ? " (" + Kit.Size(n) + ")" : ""); _goBtn.Enabled = go.Count > 0; }
        async Task Space(List<AppEntry> ups, Label at) { var s = await Task.Run(() => Ops.Tight(ups)); if (!at.IsDisposed) { at.Text = s ?? ""; at.Visible = s != null; } }

        void Tick()
        {
            var run = _run; if (run == null || Page != "news" || _runText == null || _runText.IsDisposed) { _tick?.Stop(); return; } int done = run.Items.Count(x => x.Step == Step.Done); bool stop = run.Stop.IsCancellationRequested, pause = run.Gate.Paused;
            string s = stop ? I18n.T("그만두는 중… 지금 하던 것만 마치고 멈춥니다.") : pause && !run.Installing ? I18n.T("멈춰 두었습니다. 받은 만큼은 그대로 있고, 이어서 하면 거기서부터 받습니다.") : I18n.F("{0}개 가운데 {1}개 끝남", run.Items.Count, done) + (run.Say != null ? "  ·  " + I18n.T(run.Say) : ""); if (_runText.Text != s) _runText.Text = s;
            foreach (var r in _rows) if (!r.IsDisposed) { r.Item = run.Items.FirstOrDefault(x => x.App.Id == r.App.Id); r.Paused = pause; r.Invalidate(); } if (_goBtn != null && !_goBtn.IsDisposed) _goBtn.Enabled = !stop;
        }

        /// <summary>고른 앱들을 이 화면에서 업데이트: 창을 막지 않고, 줄마다 어디까지 했는지 보임</summary>
        async Task RunSheet(List<AppEntry> apps)
        {
            if (_run != null) return; apps = AskOpen(apps); if (apps.Count == 0 || _run != null) return; var run = _run = new BatchRun { Items = apps.Select(a => new BatchItem { App = a, Ver = a.Latest?.VerText }).ToList() }; _last.Clear(); var was = new Dictionary<string, RunState>(); List<BatchItem> res = null; Catalog.Working++; foreach (var a in apps) a.Busy = I18n.T("업데이트하는 중…"); OnCatalog(); if (Page == "news") RefreshKeepScroll();
            try { await Task.Run(() => Edition.BeforeChange(apps, "update", (p, m) => run.Say = m)); run.Say = null; res = await Ops.BatchAsync(apps, "update", null, false, Labs.On(Labs.Parallel), (p, m) => { if (m != null) run.Say = m; }, run.Stop.Token, async () => was = await Task.Run(() => AfterUpdate.Look(apps)), run); }
            catch (Exception ex) { Kit.Log("업데이트 실패: " + ex); res = apps.Select(a => new BatchItem { App = a, Ver = a.Latest?.VerText, Error = ex.GetBaseException().Message, Step = Step.Done }).ToList(); }
            finally { Catalog.Working--; foreach (var a in apps) a.Busy = null; _run = null; }
            _last = res; var me = Live ?? this; if (!me.IsDisposed) await me.Finish("update", res, was, false, true);
        }
        /// <summary>업데이트하는 중에 창을 닫으면: 그만두고 닫을지 물음</summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            var run = _run; if (run != null && !Rebuilding && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                e.Cancel = true; if (!run.Stop.IsCancellationRequested && Dialogs.Confirm(this, I18n.T("앱을 업데이트하는 중입니다. 그만두고 닫을까요?") + "\n\n" + I18n.T("설치하던 앱 하나는 마치고 닫습니다. 나머지는 다음에 이어서 할 수 있습니다."), "그만두고 닫기", "계속하기")) { run.Stop.Cancel(); _ = CloseAfter(); }
            }
            base.OnFormClosing(e);
        }
        async Task CloseAfter() { while (_run != null) await Task.Delay(150); if (!IsDisposed) Close(); }

        // ── 써 볼 것 ──
        Control TryCard(TryItem it)
        {
            var a = it.App; var c = new TCard(null); var t = T.Cur; var ic = new PictureBox { Image = Catalog.Icon(a), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(T.Dpi(36), T.Dpi(36)), Margin = new Padding(0, 0, T.Dpi(12), 0) };
            var name = new Label { Text = a.Name, UseMnemonic = false, AutoSize = true, Font = t.Bold, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(1)) }; var left = new Label { AutoSize = true, ForeColor = t.SubText, Font = t.Small, BackColor = Color.Transparent, Margin = Padding.Empty };
            void Say() => left.Text = (it.From.Length > 0 ? "v" + it.From + " → " : "") + "v" + it.To + (it.Beta ? " " + I18n.T("베타") : "") + "  ·  " + it.At.ToLocalTime().ToString("yyyy-MM-dd") + "  ·  " + I18n.F("남은 것 {0}가지", it.Left); Say();
            var tx = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty }; tx.Controls.Add(name); tx.Controls.Add(left); var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent }; head.Controls.Add(ic); head.Controls.Add(tx); Full(c, head);
            var todo = it.Points.Select((p, i) => (p, i)).Where(x => !x.p.Done).ToList(); bool wide = _wide.Contains(it.Id); var show = wide ? todo : todo.Take(5).ToList();
            foreach (var (p, i) in show) { int at = i; var k = new PointCheck(p.Text, p.Ver, false); k.Toggled = on => { it.Points[at].Done = on; Tries.Done(it.Id, at, on); Say(); if (it.Left == 0) _ = Later(500, () => { RefreshKeepScroll(); Banner(I18n.F("{0} 의 달라진 것을 모두 써 봤습니다.", a.Name), ("닫기", () => Banner(null), false)); }); }; Full(c, k); k.Dock = DockStyle.Top; }
            var bs = new List<Control>(); TButton B(string s, BtnKind kind, Action act) { var b = new KButton(s, kind) { Margin = new Padding(0, T.Dpi(6), T.Dpi(6), 0) }; b.Click += (o, e) => act(); bs.Add(b); return b; }
            if (a.CanRun) B("열어 보기", BtnKind.Normal, () => Run(a)); if (todo.Count > show.Count) B(I18n.F("{0}가지 더 보기", todo.Count - show.Count), BtnKind.Ghost, () => { _wide.Add(it.Id); RefreshKeepScroll(); }); B("모두 써 봤어요", BtnKind.Ghost, () => { Tries.Done(it.Id, -1); RefreshKeepScroll(); }); B("문제가 있어요…", BtnKind.Ghost, async () => await Trouble(a, it)); Full(c, L.Row(bs.ToArray())); return c;
        }

        /// <summary>새 버전에 문제가 있을 때: 전 버전으로 되돌리거나 개발자에게 알림</summary>
        async Task Trouble(AppEntry a, TryItem it)
        {
            var r = Tries.Before(a); TextBox box = null; var t = T.Cur; var b = new List<string>(); if (r != null) b.Add(I18n.F("v{0} 로 되돌리기…", r.VerText)); b.Add(I18n.T("메일로 알리기")); b.Add(I18n.T("닫기"));
            int k = Dialogs.Custom(this, I18n.F("{0} 에 문제가 있나요?", a.Name), I18n.F("지금 v{0} 을(를) 쓰고 있습니다. 전 버전으로 되돌려 쓰거나, 무엇이 이상한지 적어 메일로 알려 주세요. 메일은 보내기 전에 내용을 보고 고칠 수 있습니다.", a.InstalledVersion), b.ToArray(), d =>
            { box = new TextBox { Multiline = true, AcceptsReturn = true, BorderStyle = BorderStyle.FixedSingle, BackColor = t.Input, ForeColor = t.InputText, Font = t.Font, Size = new Size(T.Dpi(500), T.Dpi(90)), AccessibleName = I18n.T("무엇이 이상한가요?"), MaxLength = 1500 }; d.Body.Controls.Add(L.Text("무엇이 이상한가요? (적지 않아도 됩니다)", true, 480)); d.Body.Controls.Add(box); }, 560);
            if (k < 0 || k == b.Count - 1) return; if (r != null && k == 0) { await Back(a, r); return; }
            Kit.Open("mailto:" + Support.Email + "?subject=" + Uri.EscapeDataString(a.Name + " " + a.InstalledVersion) + "&body=" + Uri.EscapeDataString(box.Text + "\r\n\r\n" + a.Name + " " + (it != null && it.From.Length > 0 ? it.From + " → " : "") + a.InstalledVersion + "\r\nWindows " + Environment.OSVersion.Version));
        }

        /// <summary>정해진 전 버전으로 되돌리기. 방금 물러난 버전은 다시 권하지 않음</summary>
        async Task Back(AppEntry a, ReleaseInfo r)
        {
            if (!Dialogs.Confirm(this, I18n.F("{0} 을(를) v{1} 에서 v{2} 로 되돌릴까요?", a.Name, a.InstalledVersion, r.VerText) + "\n\n" + I18n.T("앱의 설정과 데이터는 그대로 둡니다. 옛 버전은 새 버전이 만든 설정을 읽지 못할 수 있습니다.") + (a.Latest?.Ver > r.Ver ? "\n\n" + I18n.F("v{0} 은(는) 다시 권하지 않습니다. 더 새 버전이 나오면 알려 드립니다.", a.Latest.VerText) : ""), "전 버전으로", "취소", true)) return;
            await Do(new List<AppEntry> { a }, "back", null, false, new Dictionary<string, ReleaseInfo> { [a.Id] = r }); if (!IsDisposed && a.InstalledVer == r.Ver) EditionBack(a, r.VerText);
        }
        partial void EditionBack(AppEntry a, string ver);
        /// <summary>다른 버전 고르기 (받을 수 있는 것 모두, 베타 포함)</summary>
        async Task OtherVersion(AppEntry a)
        {
            Dialogs.Progress(this, "버전 목록", async (p, ct) => { p(0.3, "버전 목록 받는 중…"); try { await Catalog.ApiAsync(a.Repo, 40); } catch (Exception ex) { Kit.Log("버전 목록: " + ex.GetBaseException().Message); } }, false);   // 못 받아도 아는 것만으로
            var l = Catalog.Known(a).Where(x => Catalog.AssetFor(a, x) != null).ToList(); if (l.Count == 0) { Dialogs.Info(this, "설치할 수 있는 버전이 없습니다."); return; } int i = Dialogs.Pick(this, I18n.F("{0} 의 어느 버전을 설치할까요? (지금 v{1})", a.Name, a.InstalledVersion ?? "?"), l.Take(14).Select(x => "v" + x.VerText + (x.Published > DateTime.MinValue ? "  ·  " + x.Published.ToLocalTime().ToString("yyyy-MM-dd") : "") + (x.Pre ? "  ·  " + I18n.T("베타") : "") + (x.Ver == a.InstalledVer ? "  ·  " + I18n.T("지금 버전") : "")).ToList(), Math.Max(0, l.FindIndex(x => x.Ver == a.InstalledVer)), I18n.T("버전 선택"));
            if (i < 0) return; var r = l[i]; if (r.Ver == a.InstalledVer) { await Do(new List<AppEntry> { a }, "back", null, false, new Dictionary<string, ReleaseInfo> { [a.Id] = r }); return; } if (r.Ver < a.InstalledVer) { await Back(a, r); return; }
            if (r.Pre && !Dialogs.Confirm(this, I18n.F("{0} v{1} 을(를) 설치할까요?", a.Name, r.VerText) + "\n\n" + I18n.T("베타는 시험 중인 판입니다."), "설치", "취소", true)) return; await Do(new List<AppEntry> { a }, "back", null, false, new Dictionary<string, ReleaseInfo> { [a.Id] = r });
        }
        /// <summary>관리 메뉴의 '받을 버전' · 되돌리기</summary>
        void NewsMenu(ContextMenuStrip m, AppEntry a)
        {
            if (a.Repo == null || a.IsMc) return; var ch = new ToolStripMenuItem(I18n.T("받을 버전")); ch.DropDown.Renderer = m.Renderer; ch.DropDown.Font = m.Font; bool beta = Channel.Beta(a);
            void C(string s, bool on) { var i = new ToolStripMenuItem(I18n.T(s)) { Checked = beta == on }; i.Click += (o, e) => SetChannel(a, on); ch.DropDownItems.Add(i); } C("정식 버전만", false); C("베타도 받기", true); m.Items.Add(ch);
            var r = Tries.Before(a); if (r != null) m.Items.Add(I18n.F("v{0} 로 되돌리기…", r.VerText), null, async (s, e) => await Back(a, r)); if (Kit.Meta.Name == "NowDock") m.Items.Add(I18n.T("다른 버전 설치…"), null, async (s, e) => await OtherVersion(a));
        }
        internal void SetChannel(AppEntry a, bool beta)
        {
            if (Channel.Beta(a) == beta) return; if (beta && !Dialogs.Confirm(this, I18n.F("{0} 의 베타 버전도 받을까요?", a.Name) + "\n\n" + I18n.T("베타는 먼저 써 보는 판이라 멈추거나 설정이 바뀔 수 있습니다. 이 앱에만 적용되고, 문제가 있으면 전 버전으로 되돌릴 수 있습니다."), "베타도 받기", "취소")) return;
            Channel.SetBeta(a, beta); OnCatalog(); if (!beta && a.Beta) Banner(I18n.F("{0} 은(는) 다음 정식 버전이 나올 때까지 지금 베타를 그대로 씁니다.", a.Name), ("닫기", () => Banner(null), false));
        }

        // ── 올라간 버전 알아채기 · 끊긴 일 ──
        static string _seenKey; static bool _looking;
        /// <summary>설치된 버전이나 아는 릴리스가 달라졌으면 뒤에서 '써 볼 것'을 고침</summary>
        async void LookNews()
        {
            string k = string.Join("|", Catalog.Apps.Where(a => a.Installed).Select(a => a.Id + a.InstalledVersion + a.Latest?.VerText)); if (_looking || k == _seenKey || Catalog.Apps.All(a => a.Latest == null)) return; _seenKey = k; _looking = true;
            try { bool any = await Task.Run(() => { string[] h = null; try { if (File.Exists(HistPath)) h = File.ReadAllLines(HistPath); } catch (IOException) { } return Tries.Look(h); }); if (any && !IsDisposed && (Page == "news" || Page == "mine") && !AppRow.JustPressed) RefreshKeepScroll(); } catch (Exception ex) { Kit.Log("달라진 점 적기 실패: " + ex); } finally { _looking = false; }
        }
        /// <summary>지난번에 끝내지 못한 업데이트 · 설치가 있으면 띠로 (켤 때 한 번)</summary>
        void TellUnfinished()
        {
            var l = Journal.Left().Where(a => a.Released && !a.IsMc).ToList(); if (l.Count == 0) return;
            Banner(I18n.F("지난번에 끝나지 않은 설치가 있습니다: {0}", string.Join(", ", l.Select(a => a.Name))), ("이어서 하기", async () => { Banner(null); var up = l.Where(a => a.Installed && a.HasUpdate).ToList(); var fresh = l.Where(a => !a.Installed).ToList(); var again = l.Except(up).Except(fresh).ToList(); if (fresh.Count > 0) await Do(fresh, "import"); if (again.Count > 0) await Do(again, "reinstall"); if (up.Count > 0) { ShowPage("news"); await RunSheet(up); } }, true), ("그만두기", () => { Journal.End(); Banner(null); }, false));
        }
    }
}

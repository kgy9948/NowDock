// 앱 켜기: 목록의 더블클릭 · Enter · '실행' 단추 · 실행판이 모두 여기로 옴
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace LauncherNow
{
    /// <summary>방금 켠 앱: 잠깐 '여는 중…'으로 보이고, 잇따른 누름(더블클릭의 두 번째 · 누르고 있는 Enter)으로 두 번 켜지 않음</summary>
    static class Opening
    {
        public const int Show = 2000;
        static readonly Dictionary<string, int> At = new Dictionary<string, int>(), Said = new Dictionary<string, int>();
        static int Ago(Dictionary<string, int> d, AppEntry a) => d.TryGetValue(a.Id, out int t) ? unchecked(Environment.TickCount - t) & int.MaxValue : int.MaxValue;
        public static bool On(AppEntry a) => Said.Count > 0 && Ago(Said, a) < Show;
        /// <summary>켜도 되는가. 방금 켰으면 아니오</summary>
        public static bool Begin(AppEntry a) { bool ok = Ago(At, a) > Math.Max(1000, SystemInformation.DoubleClickTime + 100); At[a.Id] = Environment.TickCount; if (ok) Said[a.Id] = At[a.Id]; return ok; }
        /// <summary>Windows 가 여는 동안(바이러스 검사로 몇 초 걸리기도 함) 쌓인 누름도 같은 것으로 보고, '여는 중…'은 그때부터 셈</summary>
        public static void Touch(AppEntry a) => At[a.Id] = Said[a.Id] = Environment.TickCount;
        public static void End(AppEntry a) => Said.Remove(a.Id);
    }

    public sealed partial class MainForm
    {
        /// <summary>목록에서 더블클릭 · Enter: 설치했으면 켜고, 아니면 그 줄의 단추가 하는 일 (설치는 먼저 물어봄)</summary>
        async void OpenApp(AppEntry a, Control at)
        {
            if (IsDisposed || a.Busy != null) return;
            if (a.InstallType == "mobile") { if (Opening.Begin(a)) { Opening.End(a); Kit.Open(a.Site ?? "https://kgy9948.github.io/" + a.Id + "/"); } return; }
            if (a.Installed) { if (a.CanRun) Run(a); else if (a.CanManage && at != null && !at.IsDisposed) ManageMenu(a).Show(at, at.PointToClient(Cursor.Position) is var p && at.ClientRectangle.Contains(p) ? p : new Point(T.Dpi(20), T.Dpi(20))); return; }
            if (!a.Released) { if (a.CheckError != null) await CheckAgain(); return; }
            if (a.IsMc || Dialogs.Confirm(this, I18n.F("{0} 은(는) 아직 설치하지 않았습니다. 설치할까요?", a.Name), "설치", "취소")) await Do(new List<AppEntry> { a }, "install");
        }

        void Run(AppEntry a)
        {
            if (a.Busy != null || !Opening.Begin(a)) return;
            ShowOpening(true); string err = a.IsMc ? McPack.Play(a) : Launcher.Run(a); Opening.Touch(a); if (IsDisposed) return;
            if (err != null) { Opening.End(a); ShowOpening(false); if (err.Length > 0) Dialogs.Error(this, I18n.F("{0} 을(를) 열지 못했습니다. {1}", a.Name, err)); return; }
            _ = Later(Opening.Show + 50, () => ShowOpening(false)); if (Labs.On(Labs.MinAfterRun)) _ = Later(SystemInformation.DoubleClickTime + 50, () => WindowState = FormWindowState.Minimized);   // 바로 내리면 더블클릭의 두 번째가 뒤의 창에 닿음
        }
        async Task Later(int ms, Action act) { await Task.Delay(ms); if (!IsDisposed) act(); }
        /// <summary>앱 줄만 다시 그림 (자리는 그대로)</summary>
        void ShowOpening(bool now) { void Go(Control c) { foreach (Control x in c.Controls) if (x is AppRow || x is AppTile) { x.Invalidate(); if (now) x.Update(); } else Go(x); } Go(Content); EditionOpening(); }
        partial void EditionOpening();
    }
}

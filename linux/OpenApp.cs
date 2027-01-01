// 앱 열기: 카드의 더블클릭(더블 탭) · Enter · '열기' 단추가 모두 여기로 옴
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NowKit;
using NowKit.UI;

namespace LauncherNow
{
    /// <summary>카드 하나의 더블클릭. 간격은 데스크톱 설정을 따르고(Avalonia 는 늘 0.5초), 카드 안의 단추는 세지 않음</summary>
    static class DoubleTap
    {
        static int _ms; static long _press = -100000;
        /// <summary>더블클릭 간격: GNOME 계열은 gsettings, KDE 는 kdeglobals, 모르면 0.5초</summary>
        public static int Ms => _ms > 0 ? _ms : _ms = Math.Clamp(Read(), 200, 2000);
        /// <summary>창을 만들 때 미리 읽어 둠 (gsettings 가 느릴 수 있음)</summary>
        public static void Warm() => Task.Run(() => Ms);
        static int Read()
        {
            string d = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").ToLowerInvariant(); string s = null;
            try
            {
                if (d.Contains("kde")) { string f = Path.Combine(Kit.ConfigHome, "kdeglobals"); if (File.Exists(f)) s = Regex.Match(File.ReadAllText(f), @"^DoubleClickInterval=(\d+)", RegexOptions.Multiline).Groups[1].Value; }
                else if (Kit.Which("gsettings") is { } g && (d.Contains("gnome") || d.Contains("unity") || d.Contains("cinnamon") || d.Contains("budgie")))
                {
                    var p = Kit.Psi(g, new[] { "get", d.Contains("cinnamon") ? "org.cinnamon.desktop.peripherals.mouse" : "org.gnome.desktop.peripherals.mouse", "double-click" }); p.RedirectStandardOutput = p.RedirectStandardError = true;
                    using var x = Process.Start(p); if (x.WaitForExit(1500)) { if (x.ExitCode == 0) s = x.StandardOutput.ReadToEnd().Trim().Split(' ').Last(); } else x.Kill();
                }
            }
            catch (Exception ex) { Kit.Log("더블클릭 간격을 읽지 못함: " + ex.Message); }
            return int.TryParse(s, out int n) && n > 0 ? n : 500;
        }
        /// <summary>방금 카드를 눌렀음: 더블클릭의 두 번째가 올 수 있으니 그동안은 목록을 다시 만들지 않음</summary>
        public static bool JustPressed => Environment.TickCount64 - _press < Ms + 50;

        public static void On(Control c, Action go)
        {
            long last = -100000; Point at = default; bool quiet = false; c.Focusable = true;
            bool Inside(object src) { for (var v = src as Visual; v != null; v = v.GetVisualParent()) { if (v == c) return true; if (v is Button or TextBox or ScrollBar) return false; } return false; }   // 단추 · 메뉴에서 온 것은 아님
            void Hit(object s, TappedEventArgs e)
            {
                if (!Inside(e.Source)) { last = -100000; return; } var p = e.GetPosition(null); long now = Environment.TickCount64; double far = e.Pointer.Type == PointerType.Mouse ? 6 : 30;
                if (now - last <= Ms && Math.Abs(p.X - at.X) <= far && Math.Abs(p.Y - at.Y) <= far) { last = -100000; _press = -100000; e.Handled = true; Dispatcher.UIThread.Post(go); } else { last = now; at = p; }
            }
            c.AddHandler(InputElement.TappedEvent, Hit); c.AddHandler(InputElement.DoubleTappedEvent, Hit);
            c.AddHandler(InputElement.PointerPressedEvent, (s, e) => { if (Inside(e.Source)) _press = Environment.TickCount64; }, RoutingStrategies.Tunnel);
            c.KeyDown += (s, e) => { if (e.Source == c && e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; go(); } };
            // 눌러서 초점이 온 것이면 화면을 밀지 않음 (반쯤 보이는 카드를 더블클릭할 때 두 번째가 다른 카드에 닿지 않게)
            c.GotFocus += (s, e) => quiet = e.Source == c && e.NavigationMethod == NavigationMethod.Pointer; c.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => { if (quiet && e.Source == c) e.Handled = true; quiet = false; });
        }
    }

    public static partial class Ops
    {
        /// <summary>열 수 없는 까닭 (없으면 null)</summary>
        static string Missing(AppEntry a) { string f = LinuxApps.Of(a).File; if (f == null || !File.Exists(f)) return I18n.T("프로그램 파일이 없습니다. '⋯ › 다시 설치'로 고칠 수 있습니다."); try { if ((File.GetUnixFileMode(f) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0) return I18n.T("프로그램 파일에 실행 권한이 없습니다. '⋯ › 다시 설치'로 고칠 수 있습니다."); } catch (IOException) { } return null; }
        static (string file, string[] args) Command(AppEntry a, string[] args) { var i = LinuxApps.Of(a); return i.Source == "now" && !DesktopEntry.FuseOk ? ("/usr/bin/env", new[] { "APPIMAGE_EXTRACT_AND_RUN=1", i.File }.Concat(args).ToArray()) : (i.File, args); }
        public static bool Open(AppEntry a, params string[] args) { if (Missing(a) is { } bad) { Kit.Log("실행 실패 " + a.Id + ": " + bad); return false; } var (f, l) = Command(a, args); return Kit.Spawn(f, l); }
        /// <summary>열고 잠깐 지켜봄: 켜지자마자 잘못 끝나면 그 까닭 한 줄, 잘 켜졌으면 null</summary>
        public static async Task<string> Start(AppEntry a, int watch = 4000)
        {
            if (Missing(a) is { } bad) return bad; var (f, l) = Command(a, Array.Empty<string>()); string said = null;
            try
            {
                string sid = Kit.Which("setsid"); var p = sid != null ? Kit.Psi(sid, new[] { f }.Concat(l)) : Kit.Psi(f, l); p.RedirectStandardInput = p.RedirectStandardOutput = p.RedirectStandardError = true; p.WorkingDirectory = Kit.Home;
                using var x = Process.Start(p); x.StandardInput.Close(); x.OutputDataReceived += (s, e) => { }; x.ErrorDataReceived += (s, e) => { if (said == null && !string.IsNullOrWhiteSpace(e.Data)) said = e.Data.Trim(); }; x.BeginOutputReadLine(); x.BeginErrorReadLine();
                var end = x.WaitForExitAsync(); if (await Task.WhenAny(end, Task.Delay(watch)) != end || x.ExitCode == 0) return null;
                Kit.Log("켜지자마자 끝남 " + a.Id + " (" + x.ExitCode + "): " + said); return I18n.F("켜지자마자 꺼졌습니다 (종료 코드 {0}).", x.ExitCode) + (said == null ? "" : " " + (said.Length > 200 ? said[..200] + "…" : said));
            }
            catch (Exception ex) { Kit.Log("실행 실패 " + f + ": " + ex.Message); return ex.Message; }
        }
    }

    public sealed partial class MainWindow
    {
        static readonly Dictionary<string, long> _ran = new();
        /// <summary>방금 열었으면 다시 열지 않음 (단추를 더블클릭하거나 Enter 를 누르고 있을 때)</summary>
        static bool Twice(AppEntry a) { long now = Environment.TickCount64; bool t = _ran.TryGetValue(a.Id, out long p) && now - p < Math.Max(1000, DoubleTap.Ms + 100); _ran[a.Id] = now; return t; }

        /// <summary>카드를 더블클릭 · Enter: 설치했으면 열고, 아니면 카드의 단추가 하는 일 (설치는 먼저 물어봄)</summary>
        async void OpenApp(AppEntry a)
        {
            if (a.Installed) { Run(a); return; } if (Twice(a)) return;
            if (LinuxApps.OnlyBeta(a) != null) { await BetaDialog(a); return; }
            if (a.Released && await Dialogs.Confirm(this, I18n.F("{0} 은(는) 아직 설치하지 않았습니다. 설치할까요?", a.Name), "설치")) await Do(new List<AppEntry> { a }, "install");
        }
        async void Run(AppEntry a)
        {
            if (Twice(a)) return; Toast(I18n.F("{0} 을(를) 여는 중…", a.Name));
            if (await Ops.Start(a) is { } bad) await Dialogs.Error(this, I18n.F("{0} 을(를) 열지 못했습니다. {1}", a.Name, bad));
        }
    }
}

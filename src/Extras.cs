// 1.1.0: 변경 내역 · 앱 목록 내보내기/가져오기 · 실험실 (동시에 받기 등)
// 실험실 기능은 설정 키 lab.<이름> 이 켜져 있을 때만 돈다 — 꺼져 있으면 앱 동작이 예전과 같다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace LauncherNow
{
    public static class Labs
    {
        public const string Parallel = "parallel";
        public const string Prewarm = "prewarm", Boost = "launchBoost", MinAfterRun = "minAfterRun";   // 1.2.0
        public const string Warning = "실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.";

        public sealed class Item { public string Id, Name, Desc, Risk; }
        public static readonly Item[] All =
        {
            new Item { Id = Parallel, Name = "🧪 여러 앱 동시에 받기", Desc = "'모두 업데이트' 등에서 설치 파일을 한 번에 3개까지 함께 받아 더 빨리 끝냅니다." },
            new Item { Id = Prewarm, Name = "🧪 앱 미리 읽어 두기", Desc = "NowDock 을 켤 때 설치된 Now 앱의 프로그램 파일(exe · dll)을 낮은 우선순위로 한 번 읽어 Windows 캐시에 올려 둡니다. 처음 실행이 빨라집니다 (최대 400 MB, 시스템 값은 바꾸지 않음)." },
            new Item { Id = Boost, Name = "🧪 실행 직후 우선순위 올리기", Desc = "'실행'으로 연 앱을 처음 15초 동안 '보통보다 높음' 우선순위로 돌려 다른 작업 중에도 빨리 뜨게 한 뒤 '보통'으로 되돌립니다 (그 앱에만, 시스템 값은 바꾸지 않음)." },
            new Item { Id = MinAfterRun, Name = "🧪 실행하면 NowDock 최소화", Desc = "앱을 '실행'하면 NowDock 창을 작업 표시줄로 내려 실행한 앱이 바로 앞에 보이게 합니다." },
        };

        public static bool On(string id) => Kit.GetBool("lab." + id, false);
        public static void Set(string id, bool on) => Kit.Set("lab." + id, on);
    }

    /// <summary>
    /// 차림 파일: 설치한 앱 목록 + 앱마다 고른 것(정식/베타 · 건너뛴 버전) + NowDock 설정(모양 · 언어 등). 새 PC · 리눅스 · 폰의 NowDock 이 같은 파일을 읽음.
    /// 계정 · 비밀번호 · 폴더 이름 · PC 이름은 넣지 않음. 1.11 까지의 목록 파일도 읽고, 옛 런처도 이 파일의 앱 목록을 읽음
    /// </summary>
    public static class AppList
    {
        public const string Type = "LauncherNow.apps";   // 파일 안의 표시는 그대로: 옛 이름의 런처와도 목록을 주고받음
        /// <summary>옮기는 설정과 받아들이는 값 (다른 값 · 다른 이름은 무시)</summary>
        static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            ["theme"] = "auto|light|dark", ["lang"] = "auto|ko|en", ["view"] = "list|tile|grid", ["sort"] = "installed|notinstalled|name|released|updates", ["apps.runwhich"] = "open|all",
            ["apps.autoupdate"] = "true|false", ["apps.run"] = "true|false", ["apps.beta"] = "true|false", ["boot.anim"] = "true|false", ["update.auto"] = "true|false", ["lab.parallel"] = "true|false",
        };
        static string Val(string k) { var v = Kit.GetRaw(k); return v is bool b ? b ? "true" : "false" : v as string; }
        static bool Ok(string k, string v) => v != null && Allowed.TryGetValue(k, out var l) && l.Split('|').Contains(v);

        public static string Export()
        {
            var apps = Catalog.Apps.Where(a => a.IsPc && a.Installed)
                .Select(a => { var o = MiniJson.O("id", a.Id, "name", a.Name, "version", a.InstalledVersion ?? "", "allUsers", a.AllUsers); if (Channel.Get(a) != "") o["channel"] = Channel.Get(a); var skip = Kit.Get("skip." + a.Id, ""); if (skip != "") o["skip"] = skip; return (object)o; }).ToList();
            var set = new Dictionary<string, object>(); foreach (var k in Allowed.Keys) { var v = Val(k); if (Ok(k, v)) set[k] = v; }
#if LINUX
            const string on = "linux";
#else
            const string on = "windows";
#endif
            return MiniJson.Write(MiniJson.O("type", Type, "v", 1.0, "platform", on, "exported", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), "apps", apps, "settings", set));
        }

        static object Root(string json)
        {
            object root; try { root = json.Length > 4 << 20 ? null : MiniJson.Parse(json); } catch (Exception) { root = null; }
            return MiniJson.Str(root, "type") == Type || MiniJson.Str(root, "type") == "NowDock.apps" ? root : throw new InvalidDataException(I18n.T("NowDock 앱 목록 파일이 아닙니다."));
        }
        /// <summary>파일 읽기 → (카탈로그의 앱, 모든 사용자로 설치할지). 모르는 앱 이름은 unknown 으로</summary>
        public static List<(AppEntry a, bool allUsers)> Read(string json, out List<string> unknown)
        {
            unknown = new List<string>(); var root = Root(json);
            var list = new List<(AppEntry, bool)>();
            foreach (var o in MiniJson.Arr(MiniJson.Get(root, "apps")) ?? new List<object>())
            {
                string id = MiniJson.Str(o, "id"); if (!Trust.Name(id)) continue;
                var a = Catalog.Find(Catalog.Apps.Where(x => x.IsPc), id);
                if (a == null) { unknown.Add(Trust.Name(MiniJson.Str(o, "name")) ? MiniJson.Str(o, "name") : id); continue; }
                if (list.Any(x => x.Item1 == a)) continue;
                list.Add((a, MiniJson.Bool(o, Ops.DefaultAllUsers, "allUsers")));
            }
            return list;
        }
        /// <summary>파일에 든 설정 가운데 지금과 다른 것 (설정 이름 → 값). 앱마다 고른 것은 channel.앱 · skip.앱</summary>
        public static Dictionary<string, string> Settings(string json)
        {
            var root = Root(json); var d = new Dictionary<string, string>();
            foreach (var kv in MiniJson.Obj(MiniJson.Get(root, "settings")) ?? new Dictionary<string, object>()) if (Ok(kv.Key, kv.Value as string) && Val(kv.Key) != (string)kv.Value) d[kv.Key] = (string)kv.Value;
            foreach (var o in MiniJson.Arr(MiniJson.Get(root, "apps")) ?? new List<object>())
            {
                var a = Catalog.Find(Catalog.Apps, MiniJson.Str(o, "id") ?? ""); if (a == null) continue; string c = MiniJson.Str(o, "channel"), s = MiniJson.Str(o, "skip");
                if ((c == "beta" || c == "normal") && Channel.Get(a) != c) d["channel." + a.Id] = c; if (s != null && System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d{1,4}(\.\d{1,5}){1,3}(-\d{1,4})?$") && Kit.Get("skip." + a.Id, "") != s) d["skip." + a.Id] = s;
            }
            return d;
        }
        /// <summary>고른 설정 넣기. 모양 · 언어가 바뀌었으면 true (창을 다시 그릴 것)</summary>
        public static bool Apply(Dictionary<string, string> d)
        {
            foreach (var kv in d) Kit.Set(kv.Key, kv.Value == "true" ? true : kv.Value == "false" ? false : (object)kv.Value); foreach (var a in Catalog.Apps) Catalog.ApplyRelease(a); return d.ContainsKey("theme") || d.ContainsKey("lang");
        }
    }
}

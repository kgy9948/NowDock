// 새 소식: 쓰는 버전 뒤로 달라진 점 · 고른 것 한꺼번에 업데이트 · 써 볼 것 · 앱마다 정식/베타 · 다른 기기로 옮기기 (PC 의 NowDock 과 같은 규칙, 같은 파일)
@file:OptIn(androidx.compose.foundation.layout.ExperimentalLayoutApi::class)
package com.namulabs.launchernow

import android.content.Context
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject

/** 릴리스 노트의 한 줄 (굵게 쓴 머리말이나 첫 문장) */
data class Point(val ver: String, val ko: String, val en: String, val done: Boolean = false) { val text get() = t(ko, en) }
/** 쓰는 버전 뒤로 나온 APK 하나: 그 APK 가 처음 들어간 릴리스의 글 */
data class NewsItem(val ver: List<Int>, val beta: Boolean, val date: String, val notes: String) { val text get() = ver.joinToString(".") }
/** missing = 아는 릴리스가 내 버전까지 닿지 않음: 그 가장 오래된 버전 */
data class News(val items: List<NewsItem>, val missing: String?) { val points get() = items.flatMap { NewsText.points(it) } }

/** 화면 없이 시험할 수 있는 부분 */
object NewsText {
    fun part(body: String, en: Boolean): String { val b = body.replace("\r\n", "\n").trim(); val m = Regex("(?m)^-{3,}\\s*$").find(b) ?: return b; return (if (en) b.substring(m.range.last + 1) else b.substring(0, m.range.first)).trim() }
    private fun plain(s: String) = s.replace(Regex("(?m)^#{1,6}\\s*"), "").replace(Regex("\\[([^\\]\\n]+)]\\(https?:[^)\\s]+\\)"), "$1").replace("**", "").replace("`", "").trim()
    private fun cut(s: String) = if (s.length > 150) s.take(147).trimEnd() + "…" else s
    private fun lines(sec: String) = Regex("(?m)^[-*•] +(.+)$").findAll(sec).map { m ->
        // 굵게 쓴 것이 문장이면 그것만, 기능 이름뿐이면 ('비교.' · 'Compare') 뒤의 첫 문장까지
        val s = m.groupValues[1].trim(); val b = Regex("^\\*\\*(.+?)\\*\\*(.*)$").find(s); val h = b?.groupValues?.get(1)?.trim() ?: ""; val rest = b?.groupValues?.get(2) ?: ""
        val whole = b != null && (Regex("[가-힣](?<=다|요|까)[.!?]?$").containsMatchIn(h) || h.length >= 30 && Regex("^[^가-힣]+[.!?]$").matches(h))
        val x = if (b == null) s else h.trimEnd('.', ':', ' ') + if (rest.isEmpty() || rest.startsWith(":") || rest.startsWith(" (")) rest else ": " + rest.trim()
        cut(plain(if (whole) h else Regex("^.*?[.!?](?=\\s|$)").find(x)?.value?.takeIf { it.length >= 12 } ?: x).trimEnd('.', ' ', ':'))
    }.filter { it.isNotEmpty() }.toList()
    fun points(i: NewsItem): List<Point> {
        val ks = part(i.notes, false); val es = part(i.notes, true); var k = lines(ks); var e = if (ks == es) k else lines(es)
        if (k.isEmpty() && ks.isNotEmpty()) k = listOf(cut(plain(ks).substringBefore('\n'))); if (e.isEmpty() && es.isNotEmpty()) e = listOf(cut(plain(es).substringBefore('\n')))
        return if (k.size == e.size) k.mapIndexed { n, x -> Point(i.text, x, e[n]) } else (if (t("ko", "en") == "en" && e.isNotEmpty()) e else k).map { Point(i.text, it, it) }
    }
    /** 릴리스들에서 이 앱의 APK 가 새로 나온 것만 (PC 만 새로 낸 릴리스는 같은 APK 가 다시 붙어 있으므로 세지 않음). to 까지의 베타는 넣음: 정식의 글에 다시 적히지 않는 일이 많음 */
    fun since(list: JSONArray, pattern: Regex?, have: List<Int>?, to: List<Int>?): News {
        val all = HashMap<List<Int>, Pair<List<Int>, NewsItem>>()
        for (k in 0 until list.length()) {
            val j = list.optJSONObject(k) ?: continue; if (j.optBoolean("draft")) continue; val a = j.optJSONArray("assets") ?: continue; val tag = parseVersion(j.optString("tag_name")) ?: continue
            for (i in 0 until a.length()) { val n = a.getJSONObject(i).optString("name"); if (pattern?.matches(n) != true) continue; val v = parseVersion(n) ?: tag; val had = all[v]; if (had == null || newer(had.first, tag)) all[v] = tag to NewsItem(v, j.optBoolean("prerelease"), j.optString("published_at").take(10), j.optString("body")) }
        }
        val l = all.values.map { it.second }.sortedWith { x, y -> if (newer(x.ver, y.ver)) -1 else if (newer(y.ver, x.ver)) 1 else 0 }
        return News(l.filter { (have == null || newer(it.ver, have)) && (to == null || !newer(it.ver, to)) }, if (have != null && l.isNotEmpty() && l.none { !newer(it.ver, have) }) l.last().text else null)
    }
}

/** 업데이트한 뒤 아직 써 보지 않은 것 */
data class TryItem(val id: String, val from: String, val to: String, val at: Long, val points: List<Point>) { val left get() = points.count { !it.done } }

/** 써 볼 것 (설정의 tries.v1): 앱의 버전이 올라간 것을 알아채면 그 사이에 달라진 점을 적어 둠. 이 폰 안에서만 */
object Tries {
    val all = mutableStateListOf<TryItem>(); private var seen = JSONObject(); private const val KEY = "tries.v1"
    fun load() {
        all.clear(); seen = JSONObject()
        runCatching {
            val o = JSONObject(Store.prefs.getString(KEY, null) ?: return); seen = o.optJSONObject("seen") ?: JSONObject(); val l = o.optJSONArray("tries") ?: JSONArray()
            for (i in 0 until l.length()) { val x = l.getJSONObject(i); val p = x.getJSONArray("points"); all.add(TryItem(x.getString("id"), x.optString("from"), x.optString("to"), x.optLong("at"), (0 until p.length()).map { p.getJSONObject(it) }.map { Point(it.optString("v"), it.optString("ko"), it.optString("en"), it.optBoolean("done")) })) }
        }
    }
    private fun save() { all.removeAll { it.left == 0 }; Store.prefs.edit().putString(KEY, JSONObject().put("seen", seen).put("tries", JSONArray().apply { for (x in all) put(JSONObject().put("id", x.id).put("from", x.from).put("to", x.to).put("at", x.at).put("points", JSONArray().apply { for (p in x.points) put(JSONObject().put("v", p.ver).put("ko", p.ko).put("en", p.en).put("done", p.done)) })) }).toString()).apply() }
    /** 설치된 버전을 훑음 (릴리스 목록을 받은 뒤). 처음 보는 앱은 적어만 둠 */
    fun look(apps: List<AppItem>, have: (String) -> String?, news: (AppItem, List<Int>, List<Int>) -> News?) {
        var any = false
        for (a in apps) {
            val now = parseVersion(a.pkg?.let { have(it) }); val key = a.pkg ?: continue; val was = parseVersion(seen.optString(key))
            if (now == null) { if (all.removeAll { it.id == a.id && it.to.isNotEmpty() }) any = true; if (seen.has(key)) { seen.remove(key); any = true }; continue }
            val text = now.joinToString("."); if (was == now) continue; if (was == null) { seen.put(key, text); any = true; continue }
            val it = all.firstOrNull { x -> x.id == a.id }
            if (newer(was, now)) { seen.put(key, text); any = true; if (it != null) { all.remove(it); val p = it.points.filter { q -> !newer(parseVersion(q.ver), now) }; if (p.isNotEmpty()) all.add(it.copy(to = text, points = p)) }; continue }
            val n = news(a, was, now) ?: continue   // 목록을 아직 못 받음: 다음에 다시
            seen.put(key, text); any = true; val pts = n.points.take(60); if (pts.isEmpty()) continue
            val old = it?.points?.map { p -> p.ver + p.ko }?.toSet() ?: emptySet(); if (it != null) all.remove(it)
            all.add(0, TryItem(a.id, it?.from ?: was.joinToString("."), text, System.currentTimeMillis(), (pts.filter { p -> p.ver + p.ko !in old } + (it?.points ?: emptyList())).take(60)))
        }
        if (any) save()
    }
    fun done(id: String, index: Int) { val i = all.indexOfFirst { it.id == id }; if (i < 0) return; all[i] = all[i].let { x -> x.copy(points = x.points.mapIndexed { n, p -> if (index < 0 || n == index) p.copy(done = true) else p }) }; save() }
}

/** 차림 파일: PC · 리눅스의 NowDock 과 같은 모양. 계정 · 앱 안의 설정은 넣지 않음 */
object SetFile {
    private val THEMES = mapOf("system" to "auto", "light" to "light", "dark" to "dark"); private val LANGS = mapOf("system" to "auto", "ko" to "ko", "en" to "en")
    fun write(): String = JSONObject().put("type", "LauncherNow.apps").put("v", 1).put("platform", "android").put("exported", java.time.Instant.now().toString().take(19) + "Z")
        .put("apps", JSONArray().apply { for (a in Store.apps) { val v = a.pkg?.let { Store.installed[it] } ?: continue; put(JSONObject().put("id", a.id).put("name", a.name).put("version", v).put("allUsers", false).apply { Store.channel(a.id)?.let { put("channel", it) }; Store.skipOf(a.id).let { if (it.isNotEmpty()) put("skip", it) } }) } })
        .put("settings", JSONObject().put("theme", THEMES[Store.theme] ?: "auto").put("lang", LANGS[Store.lang] ?: "auto").put("apps.beta", if (Store.lab("beta")) "true" else "false")).toString(1)
    /** apps = 이 폰에 설치할 수 있는 앱 · other = 폰 판이 없는 앱 이름 · set = 지금과 다른 설정 */
    class Found(val apps: List<String>, val have: List<String>, val other: List<String>, val set: Map<String, String>)
    /** 우리 파일이 아니면 null. 아는 이름과 아는 값만 받아들임 */
    fun read(json: String): Found? {
        val o = (if (json.length > 4_000_000) null else runCatching { JSONObject(json) }.getOrNull()) ?: return null; if (o.optString("type") !in listOf("LauncherNow.apps", "NowDock.apps")) return null
        val apps = ArrayList<String>(); val have = ArrayList<String>(); val other = ArrayList<String>(); val set = LinkedHashMap<String, String>(); val l = o.optJSONArray("apps") ?: JSONArray(); val phone = o.optString("platform") == "android"
        for (i in 0 until minOf(l.length(), 500)) {
            val x = l.optJSONObject(i) ?: continue; val a = Store.apps.firstOrNull { it.id.equals(x.optString("id"), true) }
            if (a == null || !a.mobile) { (a?.name ?: x.optString("name")).takeIf { Regex("[\\w .+()-]{1,60}").matches(it) }?.let { other += it }; continue }
            if (a.pkg?.let { Store.installed[it] } != null) have += a.name else if (a.id !in apps) apps += a.id
            val c = x.optString("channel"); if (c in listOf("beta", "normal") && Store.channel(a.id) != c) set["channel." + a.id] = c
            val s = x.optString("skip"); if (phone && Regex("\\d{1,4}(\\.\\d{1,5}){1,2}").matches(s) && Store.skipOf(a.id) != s) set["skip." + a.id] = s
        }
        o.optJSONObject("settings")?.let { s ->
            THEMES.entries.firstOrNull { it.value == s.optString("theme") }?.key?.takeIf { it != Store.theme }?.let { set["theme"] = it }
            LANGS.entries.firstOrNull { it.value == s.optString("lang") }?.key?.takeIf { it != Store.lang }?.let { set["lang"] = it }
            s.optString("apps.beta").takeIf { it == "true" || it == "false" }?.takeIf { (it == "true") != Store.lab("beta") }?.let { set["beta"] = it }
        }
        return Found(apps, have, other, set)
    }
    fun apply(set: Map<String, String>) { for ((k, v) in set) when { k == "theme" -> Store.saveTheme(v); k == "lang" -> Store.saveLang(v); k == "beta" -> Store.setLab("beta", v == "true"); k.startsWith("channel.") -> Store.setChannel(k.substring(8), v); k.startsWith("skip.") -> Store.setSkip(k.substring(5), v) }; Store.rethink() }
}

// ── 화면 ──
/** '새 소식' 칸: 업데이트할 앱들 */
@Composable
internal fun NewsHead() {
    val p = LocalPal.current; val ctx = LocalContext.current; val ups = Store.newsApps(); val go = ups.filter { Store.picked(it.id) }; val queue = Store.updateQueue.size; val busy = queue > 0 || Store.progress.isNotEmpty()
    Card(p) {
        Text(when { ups.isNotEmpty() -> t("새 버전이 나온 앱이 ${ups.size}개 있어요", "Apps with a new version: ${ups.size}"); Store.loading -> t("새 버전을 확인하는 중…", "Checking for new versions…"); Store.checkErrors.isNotEmpty() -> t("새 버전을 확인하지 못했어요", "Couldn't check for new versions"); else -> t("새로 나온 버전이 없어요", "No new versions") }, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text)
        Text(if (ups.isNotEmpty()) t("지금 쓰는 버전 뒤로 달라진 점입니다. 고른 앱만 차례로 업데이트합니다.", "What changed since the version you have. Only the ticked apps are updated, one after another.") else t("앱이 업데이트되면 무엇이 달라졌는지 여기에 모입니다.", "When apps are updated, what changed is collected here."), fontSize = 13.sp, color = p.sub)
        if (busy) {
            Text(if (Store.held) t("멈춰 두었습니다. 받은 만큼은 그대로 있고, 이어서 하면 거기서부터 받습니다.", "Paused. What is downloaded stays, and the download goes on from there.") else t("업데이트하는 중 · 남은 ${queue}개", "Updating · $queue left"), fontSize = 13.sp, color = p.text)
            Flow { if (Store.held) Button(onClick = { Store.resume(ctx) }, shape = Btn) { Text(t("이어서 하기", "Continue")) } else OutlinedButton(onClick = { Store.hold() }, shape = Btn) { Text(t("잠시 멈춤", "Pause")) }; TextButton(onClick = { Store.stopUpdateAll() }) { Text(t("그만두기", "Stop")) } }
        } else if (ups.isNotEmpty()) Flow {
            val size = go.sumOf { Store.releases[it.id]?.apkSize ?: 0L }
            Button(onClick = { val ids = go.map { it.id }; Store.work.launch { Store.startQueue(ctx, ids) } }, enabled = go.isNotEmpty(), shape = Btn) { Text(if (go.isEmpty()) t("고른 앱이 없습니다", "No app is ticked") else t("고른 ${go.size}개 업데이트", "Update ${go.size} ticked") + if (size > 0) " (" + android.text.format.Formatter.formatShortFileSize(ctx, size) + ")" else "") }
            val bad = Store.failedIds.filter { id -> ups.any { it.id == id } }; if (bad.isNotEmpty()) OutlinedButton(onClick = { Store.work.launch { Store.startQueue(ctx, bad) } }, shape = Btn) { Text(t("못 한 것만 다시 (${bad.size})", "Retry the failed ones (${bad.size})")) }
            TextButton(onClick = { val on = go.size < ups.size; ups.forEach { Store.pick(it.id, on) } }) { Text(if (go.size < ups.size) t("모두 고르기", "Tick all") else t("모두 풀기", "Untick all")) }
        }
        Store.oldNote?.let { Text(it, fontSize = 13.sp, color = p.warn) }
        Store.tight(ctx, go)?.let { Text(it, fontSize = 13.sp, color = p.warn) }
    }
}
/** 좁은 화면 · 큰 글자에서는 다음 줄로 넘어가는 단추 줄 */
@Composable private fun Flow(c: @Composable FlowRowScope.() -> Unit) = FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(2.dp), content = c)

@Composable private fun Dots(l: List<String>) { val p = LocalPal.current; for (x in l) Row(Modifier.padding(start = 4.dp)) { Text("•", color = p.accent, fontSize = 14.sp, modifier = Modifier.padding(end = 8.dp)); Text(x, color = p.text, fontSize = 14.sp) } }

@Composable
internal fun NewsCard(a: AppItem) {
    val p = LocalPal.current; val n = Store.newsOf(a); val r = Store.releases[a.id] ?: return; val pts = n.points; val on = Store.picked(a.id); var all by remember { mutableStateOf(false) }; val skip = Store.skipped(a.id, r); val prog = Store.progress[a.id]; val idle = Store.updateQueue.isEmpty() && Store.progress.isEmpty()
    Card(p) {
        Row(Modifier.fillMaxWidth().toggleable(on, enabled = idle, role = Role.Checkbox) { Store.pick(a.id, it) }, verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Checkbox(on, null); Icon(a)
            Column(Modifier.weight(1f)) { Text(a.name, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text); Text("v" + Store.installed[a.pkg] + "  →  v" + r.versionText + (if (r.beta) t(" 베타", " beta") else "") + (if (skip) t(" · 건너뜀", " · skipped") else ""), fontSize = 13.sp, color = if (skip) p.sub else p.warn) }
        }
        if (prog != null) LinearProgressIndicator(progress = { prog / 100f }, Modifier.fillMaxWidth())
        Dots(pts.take(3).map { it.text }); if (pts.size > 3) Text(t("그 밖에 ${pts.size - 3}가지", "${pts.size - 3} more") + if (n.items.size > 1) t(" · 릴리스 ${n.items.size}개", " · ${n.items.size} releases") else "", fontSize = 12.sp, color = p.sub)
        if (idle) Flow { OutlinedButton(onClick = { all = true }, shape = Btn) { Text(t("모두 보기", "See all")) }; TextButton(onClick = { Store.setSkip(a.id, if (skip) null else r.versionText); Store.pick(a.id, skip) }) { Text(if (skip) t("다시 알리기", "Remind me") else t("건너뛰기", "Skip")) } }
    }
    if (all) NotesDialog(a, n, r) { all = false }
}

/** 내 버전 뒤로 나온 것의 글 모두 */
@Composable
internal fun NotesDialog(a: AppItem, n: News, r: Release, close: () -> Unit) {
    val p = LocalPal.current
    AlertDialog(onDismissRequest = close, title = { Text(a.name + " v" + r.versionText) }, text = {
        Column(Modifier.heightIn(max = 460.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            if (n.items.isEmpty()) Text(notesPart(r.notes).ifEmpty { t("(설명 없음)", "(no notes)") }, fontSize = 14.sp)
            for (i in n.items) { Text("v" + i.text + (if (i.beta) t(" 베타", " beta") else "") + (if (i.date.isNotEmpty()) "  ·  " + i.date else ""), fontWeight = FontWeight.Bold, color = p.text); Text(notesPart(i.notes).ifEmpty { t("(설명 없음)", "(no notes)") }, fontSize = 14.sp) }
            if (n.missing != null) Text(t("v${n.missing} 보다 앞선 것은 받은 목록에 없어 여기 빠져 있습니다.", "Changes before v${n.missing} are not in the list we have, so they are missing here."), fontSize = 12.sp, color = p.sub)
            if (a.group != "mobile") Text(t("PC 판과 함께 쓰는 글이라 PC 이야기도 섞여 있습니다.", "These notes are shared with the PC version, so some of it is about the PC."), fontSize = 12.sp, color = p.sub)
        }
    }, confirmButton = { TextButton(onClick = close) { Text(t("닫기", "Close")) } })
}

@Composable
internal fun TryHead() { val p = LocalPal.current; Column(Modifier.padding(top = 8.dp, start = 4.dp)) { Text(t("써 볼 것", "To try"), fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text); Text(t("업데이트로 달라진 것 가운데 아직 써 보지 않은 것입니다. 써 본 것은 체크해 지우세요.", "What the updates changed and you haven't tried yet. Tick what you have tried to clear it."), fontSize = 13.sp, color = p.sub) } }

@Composable
internal fun TryCard(x: TryItem) {
    val p = LocalPal.current; val ctx = LocalContext.current; val a = Store.apps.firstOrNull { it.id == x.id } ?: return; var wide by remember { mutableStateOf(false) }; var bad by remember { mutableStateOf(false) }; val todo = x.points.withIndex().filter { !it.value.done }
    Card(p) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) { Icon(a); Column { Text(a.name, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text); Text("v${x.from} → v${x.to}" + t(" · 남은 것 ${x.left}가지", " · ${x.left} left"), fontSize = 13.sp, color = p.sub) } }
        for ((i, q) in if (wide) todo else todo.take(4)) Row(Modifier.fillMaxWidth().toggleable(false, role = Role.Checkbox) { Tries.done(x.id, i) }.padding(vertical = 5.dp)) { Checkbox(false, null, Modifier.padding(end = 10.dp)); Text(q.text, fontSize = 14.sp, color = p.text) }
        Flow { Button(onClick = { a.pkg?.let { Store.open(ctx, it) } }, shape = Btn) { Text(t("열기", "Open")) }; if (!wide && todo.size > 4) TextButton(onClick = { wide = true }) { Text(t("${todo.size - 4}가지 더 보기", "${todo.size - 4} more")) }; TextButton(onClick = { Tries.done(x.id, -1) }) { Text(t("모두 써 봤어요", "Tried them all")) }; TextButton(onClick = { bad = true }) { Text(t("문제가 있어요…", "Something's wrong…")) } }
    }
    if (bad) { var s by remember { mutableStateOf("") }
        AlertDialog(onDismissRequest = { bad = false }, title = { Text(t("${a.name} 에 문제가 있나요?", "Is something wrong with ${a.name}?")) }, text = { Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(t("무엇이 이상한지 적어 메일로 알려 주세요. 메일은 보내기 전에 내용을 보고 고칠 수 있습니다.", "Write what is wrong and send it by e-mail. You can read and change the e-mail before it is sent."), fontSize = 14.sp)
            OutlinedTextField(s, { s = it.take(1500) }, Modifier.fillMaxWidth(), minLines = 3, label = { Text(t("무엇이 이상한가요?", "What is wrong?")) })
            Text(t("Android 는 옛 버전을 그 위에 설치하지 못하게 막습니다. 되돌리려면 앱을 지우고 옛 버전을 설치해야 하는데, 그러면 그 앱의 데이터도 지워집니다.", "Android doesn't let an older version be installed over a newer one. Going back means removing the app first, and its data goes with it."), fontSize = 12.sp, color = p.sub)
        } }, confirmButton = { TextButton(onClick = { bad = false; Store.openUrl(ctx, "mailto:kgy9948@naver.com?subject=" + android.net.Uri.encode("${a.name} ${x.to} (Android)") + "&body=" + android.net.Uri.encode(s + "\n\n${a.name} ${x.from} → ${x.to}\nAndroid ${android.os.Build.VERSION.RELEASE}")) }) { Text(t("메일로 알리기", "Tell us by e-mail")) } }, dismissButton = { TextButton(onClick = { bad = false }) { Text(t("닫기", "Close")) } }) }
}

/** 앱 카드: 이 앱에서 받을 버전 */
@Composable
internal fun ChannelRow(a: AppItem) {
    val p = LocalPal.current; val on = Store.beta(a.id)
    Row(verticalAlignment = Alignment.CenterVertically) { Text(t("이 앱은 베타도 받기", "Get betas of this app"), Modifier.weight(1f), fontSize = 13.sp, color = p.sub); Toggle(on) { Store.setChannel(a.id, if (it == Store.lab("beta")) null else if (it) "beta" else "normal"); Store.rethink() } }
}

/** 설정: 다른 기기로 옮기기 */
@Composable
internal fun MoveSettings() {
    val p = LocalPal.current; val ctx = LocalContext.current; var found by remember { mutableStateOf<SetFile.Found?>(null) }
    val save = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { u -> if (u != null) Store.status = runCatching { ctx.contentResolver.openOutputStream(u, "wt")!!.use { it.write(SetFile.write().toByteArray()) } }.fold({ t("저장했습니다", "Saved") }, { t("저장하지 못했습니다: ", "Couldn't save: ") + it.message }) }
    val open = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { u -> if (u != null) { val s = runCatching { ctx.contentResolver.openInputStream(u)!!.use { i -> val b = java.io.ByteArrayOutputStream(); val buf = ByteArray(65536); while (b.size() < 4_200_000) { val n = i.read(buf); if (n < 0) break; b.write(buf, 0, n) }; b.toString("UTF-8") } }.getOrNull(); found = s?.let { SetFile.read(it) }; if (found == null) Store.status = t("NowDock 에서 저장한 파일이 아닙니다", "This isn't a file saved by NowDock") } }
    Text(t("다른 기기로 옮기기", "Move to another device"), fontWeight = FontWeight.Bold, color = p.text)
    Text(t("설치한 앱 목록, 앱마다 고른 것, 모양과 언어를 파일 하나에 담습니다. 새 폰이나 PC 의 NowDock 에서 열면 같은 차림으로 맞춥니다. 앱 안의 설정과 계정은 들어가지 않습니다.", "Puts your app list, your choices for each app, and the look and language into one file. Open it in NowDock on a new phone or a PC to get the same set. Settings and accounts inside the apps are not included."), fontSize = 13.sp, color = p.sub)
    Flow { OutlinedButton(onClick = { save.launch("NowDock-" + java.time.LocalDate.now().toString().replace("-", "") + ".json") }, shape = Btn) { Text(t("파일로 저장…", "Save to a file…")) }; OutlinedButton(onClick = { open.launch(arrayOf("application/json", "text/*", "application/octet-stream")) }, shape = Btn) { Text(t("파일 열어서 맞추기…", "Open a file and match it…")) } }
    found?.let { f -> SetDialog(f) { found = null } }
}
@Composable
private fun SetDialog(f: SetFile.Found, close: () -> Unit) {
    val p = LocalPal.current; val ctx = LocalContext.current; val ready = f.apps.filter { Store.releases[it]?.apkUrl != null }; val picks = remember { mutableStateListOf<String>().apply { addAll(ready) } }; var set by remember { mutableStateOf(f.set.isNotEmpty()) }; fun name(id: String) = Store.apps.firstOrNull { it.id == id }?.name ?: id
    AlertDialog(onDismissRequest = close, title = { Text(t("다른 기기의 차림으로 맞추기", "Match the set of another device")) }, text = { Column(Modifier.heightIn(max = 460.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(if (ready.isEmpty()) t("새로 설치할 앱이 없습니다.", "There is no new app to install.") else t("고른 앱을 차례로 설치합니다.", "The ticked apps are installed one after another."), fontSize = 14.sp)
        for (id in ready) Row(Modifier.fillMaxWidth().toggleable(id in picks, role = Role.Checkbox) { if (!picks.remove(id)) picks.add(id) }.padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) { Checkbox(id in picks, null, Modifier.padding(end = 10.dp)); Text(name(id) + "  v" + Store.releases[id]!!.versionText, color = p.text) }
        if (f.set.isNotEmpty()) Row(Modifier.fillMaxWidth().toggleable(set, role = Role.Checkbox) { set = it }.padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) { Checkbox(set, null, Modifier.padding(end = 10.dp)); Text(t("고른 것과 설정도 맞추기 (${f.set.size}가지)", "Apply choices and settings too (${f.set.size})"), color = p.text) }
        if (f.have.isNotEmpty()) Text(t("이미 설치됨: ", "Already installed: ") + f.have.joinToString(", "), fontSize = 12.sp, color = p.sub)
        (f.apps - ready.toSet()).let { if (it.isNotEmpty()) Text(t("지금 받을 수 없음: ", "Not available right now: ") + it.joinToString(", ") { x -> name(x) }, fontSize = 12.sp, color = p.sub) }
        if (f.other.isNotEmpty()) Text(t("폰 판이 없음: ", "No phone version: ") + f.other.joinToString(", "), fontSize = 12.sp, color = p.sub)
    } }, confirmButton = { TextButton(onClick = { val l = picks.toList(); close(); if (set) SetFile.apply(f.set); if (l.isNotEmpty()) Store.work.launch { Store.startQueue(ctx, l) } }, enabled = picks.isNotEmpty() || set) { Text(t("맞추기", "Apply")) } }, dismissButton = { TextButton(onClick = close) { Text(t("취소", "Cancel")) } })
}

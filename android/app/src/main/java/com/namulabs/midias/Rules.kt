// 이어 듣기 규칙 (PC src/App/Rules.cs 와 같음): 이 기기에서 이어폰으로 듣기 시작하거나 뺄 때 할 일. 무엇 때문에 옮겼는지 보여 주고 2분 동안 되돌릴 수 있음
package com.namulabs.midias

import android.os.SystemClock
import com.namulabs.midias.core.*
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar

/** on: plug · unplug.  out: "" = 아무 이어폰, 아니면 "종류|이름".  act: take(dev 에서, "" = 재생 중인 기기) · give(dev 로) · pause */
data class Rule(val on: String, val act: String, val out: String = "", val dev: String = "", val h1: Int = 0, val h2: Int = 24, val use: Boolean = true, val id: String = Cr.hex(Cr.rand(3))) {
    fun json() = obj("id" to id, "on" to on, "act" to act, "out" to out, "dev" to dev, "h1" to h1, "h2" to h2, "use" to use)
    fun at(h: Int) = h1 % 24 == h2 % 24 || if (h1 < h2) h in h1 until h2 else h >= h1 || h < h2
    fun fits(ev: String, o: OutDev, h: Int) = use && on == ev && at(h) && (out == "" || out == o.kind + "|" + o.name)
    fun say(name: (String) -> String?): String {
        val o = if (out == "") t("이어폰", "headphones") else out.substringAfter('|'); val d = name(dev) ?: t("지운 기기", "a removed device")
        val s = if (on == "plug") (if (dev == "") t("${ro(o)} 듣기 시작하면 재생 중인 기기의 음악 가져오기", "When listening starts on $o, take over from whichever device is playing") else t("${ro(o)} 듣기 시작하면 ${d}의 음악 가져오기", "When listening starts on $o, take over from $d")) else if (act == "give") t("${eul(o)} 빼면 ${ro(d)} 보내기", "When $o are unplugged, send the music to $d") else t("${eul(o)} 빼면 멈추기", "When $o are unplugged, pause")
        return s + if (h1 % 24 == h2 % 24) "" else t(" · ${h1}시~${h2}시", " · $h1:00–$h2:00")
    }
    companion object {
        fun from(j: JSONObject): Rule? { val r = Rule(if (j.str("on") == "unplug") "unplug" else "plug", j.txt("act", 8), j.txt("out", 160), j.txt("dev", 60), j.num("h1").toInt().coerceIn(0, 24), j.num("h2", 24.0).toInt().coerceIn(0, 24), j.bool("use", true), j.txt("id", 20)); return r.takeIf { it.act == "take" && it.on == "plug" || it.on == "unplug" && (it.act == "pause" || it.act == "give" && it.dev != "") } }
        private fun tail(w: String): Int { for (c in w.reversed()) { if (c in '가'..'힣') return (c.code - 0xAC00) % 28; if (c.isDigit()) return if (c in "178") 8 else if (c in "036") 1 else 0; if (c.isLetter()) return if (c in "lL") 8 else if (c in "mnMN") 1 else 0 }; return 0 }
        fun eul(w: String) = w + if (tail(w) == 0) "를" else "을"; fun ro(w: String) = w + if (tail(w).let { it == 0 || it == 8 }) "로" else "으로"
    }
}

object Rules {
    var all: List<Rule> get() = runCatching { JSONArray(Kv.str("rules", "[]")).objects(20).mapNotNull(Rule::from) }.getOrDefault(emptyList()); set(v) { Kv.set("rules", JSONArray(v.map { it.json() }).toString()) }
    fun head(o: OutDev?) = o != null && (o.kind == "bt" || o.kind == "head")
    fun pick(l: List<Rule>, ev: String, o: OutDev, h: Int) = l.filter { it.fits(ev, o, h) }.sortedWith(compareBy({ it.out == "" }, { it.dev == "" })).firstOrNull()
    class Move(val from: String, val to: String, val why: String, val at: Long = SystemClock.elapsedRealtime()); private var last: Move? = null; @Volatile private var busy = false
    val fresh get() = last?.takeIf { SystemClock.elapsedRealtime() - it.at < 120_000 }
    /** 이어폰을 빼면 음악 앱이 먼저 스스로 멈추므로, 조금 전까지 재생하던 곡을 기억해 둠 */
    @Volatile private var heard: Play? = null; @Volatile private var heardAt = 0L
    fun note(p: Play?) { if (p?.playing == true) { heard = p; heardAt = SystemClock.elapsedRealtime() } }
    /** 부를 때 true 면 이 기기가 직접 가져옴 (상대에게 따로 알리지 않아도 됨) */
    fun takes(now: OutDev?) = now != null && head(now) && pick(all, "plug", now, hour()) != null
    private fun hour() = Calendar.getInstance().get(Calendar.HOUR_OF_DAY)
    fun changed(was: OutDev?, now: OutDev?) {
        if (was == null || now == null || was.kind + was.name == now.kind + now.name || busy) return; val l = all; if (l.isEmpty()) return; val r = (if (head(now)) pick(l, "plug", now, hour()) else null) ?: (if (head(was)) pick(l, "unplug", was, hour()) else null) ?: return; busy = true
        Hub.scope.launch { try { go(r, was, now) } catch (e: Exception) { Log.err("이어 듣기 규칙", e) } finally { busy = false } }
    }
    private suspend fun go(r: Rule, was: OutDev, now: OutDev) {
        val ds = Hub.devs(); val me = Hub.node.me.id; val here = ds.first().s.main
        if (r.act == "take") {
            if (here?.playing == true || Hub.guest != null) return; val d = ds.firstOrNull { !it.me && it.online && (r.dev == "" || r.dev == it.id) && it.s.plays.any { p -> p.playing } } ?: return
            val x = Hub.transfer(d.id, d.s.main?.sid, me); if (x.ok) mark(d.id, me, t("${Rule.ro(now.name)} 듣기 시작해서 ${d.name}의 음악을 가져왔습니다", "Listening started on ${now.name}, so the music came over from ${d.name}")) else Hub.say(Hub.why(x.code!!)); return
        }
        val p = here?.takeIf { it.playing } ?: heard?.takeIf { SystemClock.elapsedRealtime() - heardAt < 6000 } ?: return; val to = if (r.act == "give") ds.find { it.id == r.dev && it.online } else null
        Hub.run(me, p.sid, "pause"); if (to == null) { Hub.say(if (r.act == "give") t("이어폰을 뺐지만 보낼 기기가 연결돼 있지 않아 멈췄습니다.", "Unplugged, but the other device isn't connected, so the music is paused.") else t("이어폰을 빼서 멈췄습니다.", "Unplugged, so the music is paused.")); return }
        val pos = Hub.devs().first().s.plays.find { it.sid == p.sid }?.now ?: p.pos; val x = Hub.openOn(to.id, p.t.copy().also(com.namulabs.midias.media.TrackMap::fill), pos, false, p.app); if (x.ok) mark(me, to.id, t("이어폰을 빼서 ${Rule.ro(to.name)} 보냈습니다", "Unplugged, so the music moved to ${to.name}")) else Hub.say(Hub.why(x.code!!))
    }
    private fun mark(from: String, to: String, why: String) { last = Move(from, to, why); Hub.say(why); Hub.touch() }
    fun undo() { val m = last ?: return; last = null; Hub.touch(); Hub.scope.launch { val r = Hub.transfer(m.to, null, m.from); Hub.say(if (r.ok) t("되돌렸습니다.", "Undone.") else Hub.why(r.code!!)) } }
}

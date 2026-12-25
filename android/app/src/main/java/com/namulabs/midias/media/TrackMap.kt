// 한 번 알게 된 '곡 → 주소' 짝을 기억 (이 기기에만)
package com.namulabs.midias.media

import com.namulabs.midias.Kv
import com.namulabs.midias.core.Links
import com.namulabs.midias.core.Track
import org.json.JSONObject
import java.io.File

object TrackMap {
    private val f by lazy { File(Kv.ctx.filesDir, "tracks.json") }; private val d by lazy { runCatching { JSONObject(f.readText()) }.getOrElse { runCatching { JSONObject(File(f.path + ".tmp").readText()) }.getOrDefault(JSONObject()) } }
    @Synchronized fun fill(t: Track) { if (t.yt != null || t.spotify != null || t.key.length < 3) return; val s = d.opt(t.key) as? String ?: return; t.yt = Links.ytId(s); t.spotify = Links.spotifyUri(s) }
    /** 주소까지 아는 곡을 보면 저절로 기억 */
    @Synchronized fun see(t: Track) { val id = t.yt ?: t.spotify ?: return; if (t.key.length >= 3 && !d.has(t.key)) learn(t, id) }
    @Synchronized fun learn(t: Track, id: String) { if (t.key.length < 3) return; if (d.length() > 5000) d.keys().asSequence().take(500).toList().forEach { d.remove(it) }; d.put(t.key, id); runCatching { val x = File(f.path + ".tmp"); x.outputStream().use { o -> o.write(d.toString().toByteArray()); o.fd.sync() }; x.renameTo(f) } }
    @Synchronized fun count() = d.length()
    @Synchronized fun clear() { d.keys().asSequence().toList().forEach { d.remove(it) }; f.delete() }
}

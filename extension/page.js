// 유튜브 · 유튜브 뮤직 화면에서 지금 곡 · 위치 · 좋아요 · 대기열만 읽음. 계정 · 쿠키 · 다른 탭은 보지 않음
(() => {
  const music = location.hostname === "music.youtube.com"; let port = null, last = "", at = 0, lastPos = 0, lastPlay = false, ad = false;
  const q = s => document.querySelector(s), txt = e => (e?.textContent || "").trim();
  const vid = () => { const u = new URL(location.href), v = u.searchParams.get("v"); if (v) return v; const s = u.pathname.match(/^\/shorts\/([\w-]{11})/); if (s) return s[1]; const a = q("ytmusic-player-bar a[href*='watch?v='],.ytp-title-link[href*='watch?v=']"); return a ? new URL(a.href).searchParams.get("v") : null; };
  function read() {
    const v = q("video"), id = vid(); if (!v || !id || !v.duration || (!music && !/^\/(watch|shorts)/.test(location.pathname)) || q(".ad-showing")) return null; const wait = !v.paused && !v.ended && (v.seeking || v.readyState < 3); const m = navigator.mediaSession?.metadata; let title, artist, album = "", like = null, queue = [], shuffle = null, repeat = null;
    if (music) {
      title = txt(q("ytmusic-player-bar .title")); const by = txt(q("ytmusic-player-bar .byline")).split("•").map(x => x.trim()); artist = by[0] || ""; album = by[1] || ""; const ls = q("ytmusic-player-bar ytmusic-like-button-renderer")?.getAttribute("like-status"); if (ls) like = ls === "LIKE";
      const rs = q("ytmusic-player-bar")?.getAttribute("repeat-mode"); if (rs) repeat = rs === "ONE" ? "one" : rs === "ALL" ? "all" : "off";
      queue = [...document.querySelectorAll("ytmusic-player-queue-item")].slice(0, 60).map((e, i) => ({ id: String(i), title: txt(e.querySelector(".song-title")), artist: txt(e.querySelector(".byline")), now: e.hasAttribute("selected") })).filter(x => x.title);
    } else { title = txt(q("h1.ytd-watch-metadata")) || document.title.replace(/ - YouTube$/, ""); artist = txt(q("ytd-watch-metadata #channel-name a")); const b = q("like-button-view-model button"); if (b) like = b.getAttribute("aria-pressed") === "true"; }
    if (m?.title) { title = m.title; artist = m.artist || artist; album = m.album || album; }
    const p = { tr: { title, artist, album, dur: isFinite(v.duration) ? v.duration : 0, yt: id }, pos: v.currentTime, play: !v.paused && !v.ended, rate: v.playbackRate, hold: wait, can: ["play", "pause", "seek"] }; if (like !== null) p.like = like; if (repeat) p.repeat = repeat; return { t: "tab", music, play: p, queue };
  }
  function tell(force) {
    if (!port) return; const s = read(); if (!s) { if (!!q(".ad-showing") && !ad) { ad = true; last = ""; try { port.postMessage({ t: "hold" }); } catch { port = null; } } return; } ad = false; const k = JSON.stringify([s.play.tr, s.play.play, s.play.hold, s.play.rate, s.play.like, s.play.repeat, s.queue]), now = performance.now(), exp = lastPos + (lastPlay && !s.play.hold ? (now - at) / 1000 * s.play.rate : 0);
    if (!force && k === last && Math.abs(exp - s.play.pos) < 0.15 && now - at < 15000) return; last = k; at = now; lastPos = s.play.pos; lastPlay = s.play.play; try { port.postMessage(s); } catch { port = null; }
  }
  function cmd(m) {
    const v = q("video"); if (m.c === "seek" && v) v.currentTime = Math.max(0, +m.v || 0);
    else if (m.c === "like") { const on = read()?.play.like; if (on !== undefined && on !== m.v) (music ? q("ytmusic-player-bar ytmusic-like-button-renderer #button-shape-like button, ytmusic-player-bar ytmusic-like-button-renderer .like button") : q("like-button-view-model button"))?.click(); }
    else if (m.c === "item" && music) document.querySelectorAll("ytmusic-player-queue-item")[+m.v]?.querySelector("ytmusic-play-button-renderer, .thumbnail-overlay")?.click(); setTimeout(() => tell(true), 400);
  }
  function connect() { try { port = chrome.runtime.connect(); } catch { return; } port.onMessage.addListener(m => m.t === "tell" ? tell(true) : m.t === "cmd" && cmd(m)); port.onDisconnect.addListener(() => { port = null; setTimeout(connect, 3000); }); tell(true); }
  connect(); setInterval(() => tell(false), 1000); for (const e of ["play", "pause", "seeking", "seeked", "waiting", "playing", "ratechange", "loadedmetadata"]) document.addEventListener(e, () => setTimeout(() => tell(false), 60), true);
})();

// Midias 확장 프로그램의 가운데: 이 PC 의 Midias(127.0.0.1)와 WebSocket 하나, 유튜브 탭마다 page.js 하나.
// token.json 은 Midias 의 '확장 프로그램 준비' 가 만들어 넣는 파일 (이 PC 의 Midias 만 알아보는 열쇠와 포트)
let cfg = null, ws = null, up = false, wait = 1000, timer = 0;
const ports = new Map();   // tabId → port
async function config() { if (!cfg) try { cfg = await (await fetch(chrome.runtime.getURL("token.json"))).json(); } catch { cfg = null; } return cfg; }
async function connect() {
  if (ws || !ports.size) return; const c = await config(); if (!c || ws) return;
  const s = ws = new WebSocket("ws://127.0.0.1:" + c.port + "/ext");
  s.onopen = () => s.send(JSON.stringify({ t: "hi", k: c.token }));
  s.onmessage = e => { const m = JSON.parse(e.data); if (m.t === "ok") { up = true; wait = 1000; for (const p of ports.values()) p.postMessage({ t: "tell" }); } else if (m.t === "open") open(m); else if (m.t === "cmd") ports.get(m.tab)?.postMessage(m); };
  s.onclose = () => { up = false; ws = null; if (!ports.size) return; clearTimeout(timer); timer = setTimeout(connect, wait); wait = Math.min(wait * 2, 60000); };
}
const send = m => { if (up && ws) ws.send(JSON.stringify(m)); };
setInterval(() => send({ t: "ping" }), 20000);   // 연결이 살아 있는 동안 서비스 워커도 살아 있게
chrome.runtime.onConnect.addListener(p => {
  const id = p.sender?.tab?.id; if (id === undefined) return; ports.set(id, p); connect();
  p.onMessage.addListener(m => { if (m.t === "tab" || m.t === "hold") send({ ...m, tab: id }); });
  p.onDisconnect.addListener(() => { if (ports.get(id) === p) { ports.delete(id); send({ t: "gone", tab: id }); } if (!ports.size && ws) { ws.close(); } });
});
// 이어 듣기: 이미 열린 유튜브 (뮤직) 탭이 있으면 그 탭에서, 없으면 새 탭으로
async function open(m) {
  const url = m.q ? "https://music.youtube.com/search?q=" + encodeURIComponent(m.q) : (m.video ? "https://www.youtube.com/watch?v=" : "https://music.youtube.com/watch?v=") + encodeURIComponent(m.id) + (m.pos >= 1 ? "&t=" + Math.floor(m.pos) + (m.video ? "s" : "") : "");
  const t = await chrome.tabs.query({ url: m.video ? "https://www.youtube.com/*" : "https://music.youtube.com/*" }); const best = t.filter(x => !x.incognito).sort((a, b) => (b.lastAccessed || 0) - (a.lastAccessed || 0))[0];
  if (best) await chrome.tabs.update(best.id, { url }); else await chrome.tabs.create({ url, active: true });
}
chrome.runtime.onMessage.addListener((m, _, reply) => { if (m === "state") { config().then(c => { reply({ have: !!c, up, tabs: ports.size }); }); return true; } });

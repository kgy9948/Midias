// 명령 줄이 시키는 일. 켜져 있는 Midias 안에서 실행되고(Ipc), 꺼져 있으면 명령 줄 프로세스가 잠깐 직접 실행
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Midias.Audio;
using Midias.Sync;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace Midias
{
    public static class Cmds
    {
        static J Err(string code) => MiniJson.O("ok", false, "error", code, "message", Why(code));
        static J Ok(params object[] kv) { var j = MiniJson.O("ok", true); for (int i = 0; i + 1 < kv.Length; i += 2) j[(string)kv[i]] = kv[i + 1]; return j; }
        /// <summary>오류 이름 → 사람이 읽을 말</summary>
        /// <summary>몇 초 · 몇 번 남았는지까지 알 때의 한 줄</summary>
        public static string Why(Exception ex)
        {
            if (ex is AggregateException a) ex = a.GetBaseException();
            if (ex is WireException w && w.Num > 0) { if (w.Code == "locked") return I18n.F("코드를 여러 번 틀려 잠시 막혔습니다. {0} 뒤에 다시 해 주세요. QR 로는 지금도 연결할 수 있습니다.", Ui.Wait(w.Num)); if (w.Code == "code") return I18n.F("코드가 다릅니다. 상대 기기 화면의 코드를 다시 확인해 주세요. (남은 횟수 {0})", w.Num); }
            return Why(Code(ex));
        }
        public static string Why(string c)
        {
            switch (c)
            {
                case "offline": return "그 기기가 연결돼 있지 않습니다."; case "no-device": return "그런 기기가 없습니다."; case "nothing": return "재생 중인 음악이 없습니다."; case "same": return "같은 기기입니다."; case "denied": return "그 기기가 허용하지 않았습니다."; case "timeout": return "제때 답이 오지 않았습니다.";
                case "need-id": return "이 곡의 주소를 알 수 없습니다. Midias 창에서 곡을 한 번 골라 주세요."; case "no": return "그 앱이 받아들이지 않는 조작입니다."; case "code": return "코드가 다릅니다. 상대 기기 화면에 지금 보이는 코드를 넣어 주세요."; case "closed": return "상대 기기에서 '기기 연결' 화면을 먼저 열어 주세요."; case "locked": return "코드를 여러 번 틀려 잠시 막혔습니다. 조금 뒤에 다시 해 주세요.";
                case "unknown": return "상대 기기가 이 PC 를 기억하지 못합니다. 다시 연결해 주세요."; case "version": return "두 기기의 Midias 버전이 맞지 않습니다. 업데이트해 주세요."; case "refused": case "proto": return "연결을 확인하지 못했습니다."; case "full": return "MusiConnect 에는 8대까지 참여할 수 있습니다."; case "busy": return "이미 다른 MusiConnect 에 참여하고 있습니다."; case "no-session": return "진행 중인 MusiConnect 가 없습니다.";
                case "dj": return "지금은 방장이 아닙니다."; case "dj-pick": return "제목만 적힌 신청 곡은 주인 기기에서 골라야 합니다."; case "dj-files": return "주인이 자기 음악 파일을 틀고 있어 링크를 열 수 없습니다."; case "dj-old": return "그 기기의 Midias 를 0.10.0 으로 올려야 방장을 맡길 수 있습니다."; case "old-mic": return "그 기기의 Midias 가 예전 버전이라 소리 크기를 잴 수 없습니다. 업데이트하거나 다른 마이크를 골라 주세요.";
                case "no-night": return "걸어 둔 '자기 전' 이 없습니다."; case "lab-room": return "설정 › 실험실에서 '방 소리 맞추기' 를 먼저 켜 주세요.";
                case "no-sound": return "소리 서버(PipeWire 또는 PulseAudio)를 찾지 못해 이 컴퓨터의 소리를 나눌 수 없습니다. 음악 파일은 나눌 수 있습니다."; case "lab": return "설정 › 실험실에서 '완벽한 싱크' 를 먼저 켜 주세요."; case "mic-off": return "그 기기의 설정 › 실험실에서 '완벽한 싱크' 를 켜고 마이크를 허용해 주세요."; case "mic-bg": return "그 폰에서 Midias 를 화면에 띄워 둔 채로 다시 해 주세요."; case "few": return "맞출 기기가 두 대 이상 있어야 합니다."; case "quiet": return "소리를 또렷하게 듣지 못했습니다. 볼륨을 올리고 조용한 곳에서 다시 해 주세요."; case "mic": return "마이크를 쓸 수 없습니다."; case "old-windows": return "이 Windows 에서는 앱별 소리 받기를 할 수 없습니다 (Windows 10 2004 이상 필요)."; case "app-closed": return "그 앱이 꺼져 있습니다."; case "usage": return "명령을 확인해 주세요. Midias help";
                case "failed": return "하지 못했습니다."; case "not-running": return "Midias 를 켜지 못했습니다."; case "bad-link": return "열 수 없는 주소입니다."; case "no-window": return "Midias 창이 열려 있어야 합니다."; case "old": return "그 기기의 Midias 를 먼저 업데이트해 주세요."; case "range": return "끝은 시작보다 1초 넘게 뒤여야 합니다."; case "no-files": return "재생할 음악 파일이 없습니다."; default: return c;
            }
        }
        public static string Code(Exception ex) => ex is WireException w ? w.Code : ex is TimeoutException || ex is System.Net.Sockets.SocketException ? "timeout" : ex is AggregateException a ? Code(a.GetBaseException()) : ex is InvalidOperationException || ex is NotSupportedException ? ex.Message : "failed";
        static J Wait(System.Threading.Tasks.Task<Outcome> t) { var r = t.GetAwaiter().GetResult(); return r.Ok ? Ok() : Err(r.Code); }

        public static J Run(List<string> a)
        {
            try { return Do(a); } catch (Exception ex) { var c = Code(ex); if (c == "failed") Kit.Log("명령 오류: " + ex); var r = Err(c); r["message"] = Why(ex); return r; }
        }
        static J Do(List<string> a)
        {
            string cmd = a.Count > 0 ? a[0].ToLowerInvariant() : ""; if (a.Count > 0) a.RemoveAt(0); string dk = Cli.Opt(a, "--device") ?? Cli.Opt(a, "-d"), app = Cli.Opt(a, "--app"); Dev d = null;
            Dev Get(string k) => Hub.Find(k) ?? throw new WireException("no-device");
            if (cmd != "connect") { d = Get(dk); if (!d.Online && cmd != "forget" && cmd != "status") return Err("offline"); }
            string sid = app == null || d == null ? null : (d.S.Plays.FirstOrDefault(p => p.App.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0 || p.AppName.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0) ?? throw new WireException("nothing")).Sid;
            var main = d?.S.Plays.FirstOrDefault(p => p.Sid == sid) ?? d?.S.Main; string a0 = a.Count > 0 ? a[0] : null;
            switch (cmd)
            {
                case "devices": case "status": return Ok("devices", (dk == null ? Hub.Devs() : new List<Dev> { d }).Select(x => (object)x.ToJson()).ToList(), "connect", JamJson());
                case "play": if (a0 != null) { return OpenAny(d, a0); } if (main == null) return Err("nothing"); return Wait(Hub.Do(d.Id, sid, "play"));
                case "open": return a0 == null ? Err("usage") : OpenAny(d, a0);
                case "pause": case "toggle": case "next": case "prev": case "previous": if (main == null) return Err("nothing"); return Wait(Hub.Do(d.Id, sid, cmd == "previous" ? "prev" : cmd));
                case "seek": { if (main == null) return Err("nothing"); if (a0 == null) return Err("usage"); double s = a0[0] == '+' || a0[0] == '-' ? main.Now + Num(a0) : Clock(a0); return Wait(Hub.Do(d.Id, main.Sid, "seek", Math.Max(0, s))); }
                case "volume": case "vol": { if (d.Me) { int rv = Hub.VolGet(); if (rv >= 0) d.S.Vol = rv; } if (a0 == null) return Ok("volume", d.S.Vol, "mute", d.S.Mute); bool rel = a0.StartsWith("+") || a0.StartsWith("-"); if (rel && d.S.Vol < 0) return Err("failed"); double v = rel ? d.S.Vol + Num(a0) : Num(a0); return Wait(Hub.Do(d.Id, null, "vol", Math.Max(0, Math.Min(100, v)))); }
                case "mute": case "unmute": return Wait(Hub.Do(d.Id, null, "mute", cmd == "mute"));
                case "shuffle": if (main == null) return Err("nothing"); return Wait(Hub.Do(d.Id, main.Sid, "shuffle", a0 != "off"));
                case "repeat": if (main == null) return Err("nothing"); return Wait(Hub.Do(d.Id, main.Sid, "repeat", a0 == "one" || a0 == "all" ? a0 : "off"));
                case "like": case "unlike": if (main == null) return Err("nothing"); return Wait(Hub.Do(d.Id, main.Sid, "like", cmd == "like"));
                case "sleep": return Wait(Hub.Do(d.Id, null, "sleep", a0 == null || a0 == "off" ? 0 : Num(a0)));
                case "night":
                {
                    if (a0 == null || a0 == "status") return Ok("night", Night.G?.ToJson(), "text", Night.G == null ? null : Night.Say(Night.G)); if (a0 == "off") { Night.Cancel().GetAwaiter().GetResult(); return Ok(); } if (a0 == "more") { if (Night.G == null || Night.G.Done) return Err("no-night"); Night.More(a.Count > 1 ? Num(a[1]) : 10); return Ok("night", Night.G.ToJson()); }
                    string to = Cli.Opt(a, "--to", "all"), fd = Cli.Opt(a, "--fade", "180"); a0 = a.Count > 0 ? a[0] : null; if (a0 == null) return Err("usage"); var who = to == "all" ? Hub.Devs().Select(x => x.Id).ToList() : to.Split(',').Select(x => Get(x.Trim()).Id).ToList(); if (Num(a0) <= 0) return Err("usage");
                    var g = Night.Start(Num(a0), (int)Num(fd), who).GetAwaiter().GetResult(); return Ok("night", g.ToJson(), "text", Night.Say(g));
                }
                case "today":
                {
                    Today.Fetch().GetAwaiter().GetResult(); int ago = (int)Num(Cli.Opt(a, "--ago", "0")); var rows = Today.Rows(ago); a0 = a.Count > 0 ? a[0] : null;
                    if (a0 == "continue") { int n = a.Count > 1 ? (int)Num(a[1]) : rows.Count; if (n < 1 || n > rows.Count) return Err("nothing"); return Wait(Today.Resume(rows[n - 1], d.Id, Cli.Flag(a, "--start"))); }
                    return Ok("today", rows.Select((r, i) => (object)MiniJson.O("n", i + 1, "at", r.At.ToString("s"), "device", r.DevName, "app", r.App, "title", r.Title, "artist", r.Artist, "heard", r.Heard, "resume", r.Resume, "link", r.Link, "live", r.Live)).ToList());
                }
                case "rules": if (a0 == "set") { List<object> rs = null; try { rs = MiniJson.Arr(MiniJson.Parse(a.Count > 1 ? a[1] : "")); } catch { } if (rs == null) return Err("usage"); Rules.All = rs.Select(Rule.From).Where(r => r != null).ToList(); } else if (a0 == "undo") return Wait(Rules.Undo()); return Ok("rules", Rules.All.Select(r => (object)r.ToJson()).ToList(), "text", Rules.All.Select(r => (object)r.Say(x => Hub.Node.Find(x)?.Name)).ToList(), "last", Rules.Fresh?.Why);
                case "hush": { int n = (a0 == "back" ? Hush.Back() : Hush.All()).GetAwaiter().GetResult(); return n == 0 ? Err("nothing") : Ok("count", n); }
                case "loop": if (main == null) return Err("nothing"); if (!d.Me && !d.S.Has("loop")) return Err("old"); if (a0 == null) return Ok("loop", main.LoopB > 0 ? new List<object> { main.LoopA, main.LoopB } : null); if (a0 == "off") return Wait(Hub.Do(d.Id, main.Sid, "loop", MiniJson.O("a", 0.0, "b", 0.0))); if (a.Count < 2) return Err("usage"); return Wait(Hub.Do(d.Id, main.Sid, "loop", MiniJson.O("a", Clock(a0), "b", Clock(a[1]))));
                case "song":
                {
                    if (main == null) return Err("nothing"); double At(string s) => s == null || s == "now" ? main.Now : s == "off" ? 0 : Clock(s); bool done = true; string a1 = a.Count > 1 ? a[1] : null;
                    if (a0 == "start") { double v = At(a1); done = Keep.Set(main.T, x => x.From = v); } else if (a0 == "end") { double v = At(a1); done = Keep.Set(main.T, x => x.To = v); } else if (a0 == "skip") done = Keep.Set(main.T, x => x.Skip = a1 != "off"); else if (a0 == "clear") done = Keep.Set(main.T, x => { x.From = x.To = 0; x.Skip = false; }); else if (a0 != null) return Err("usage");
                    return done ? Ok("title", main.T.Title, "song", Keep.Song(main.T)?.ToJson(), "text", Keep.Song(main.T)?.Say()) : Err("range");
                }
                case "songs": return Ok("songs", Keep.Songs.Select(x => (object)MiniJson.O("title", x.Title, "artist", x.Artist, "text", x.Say(), "song", x.ToJson())).ToList());
                case "mark": { if (main == null) return Err("nothing"); var b = Keep.Mark(main.T, main.Now, d.Name, string.Join(" ", a)); return b == null ? Err("nothing") : Ok("title", b.T.Title, "position", Math.Round(b.Pos, 1), "id", b.Id); }
                case "marks":
                {
                    var ms = Keep.Marks; if (a0 == "go" || a0 == "remove") { int n = a.Count > 1 ? (int)Num(a[1]) : 1; if (n < 1 || n > ms.Count) return Err("nothing"); if (a0 == "go") return Wait(Keep.Go(ms[n - 1], d.Id)); Keep.Edit(ms[n - 1].Id, null, true); return Ok(); }
                    return Ok("marks", ms.Select((x, i) => (object)MiniJson.O("n", i + 1, "at", x.Time.ToString("s"), "device", x.Where, "title", x.T.Title, "artist", x.T.Artist, "position", x.Pos, "note", x.Note, "link", Links.Share(x.T))).ToList());
                }
                case "limit":
                {
                    if (a0 == "off") return Wait(Hub.Do(d.Id, null, "cap", MiniJson.O("on", false))); if (a0 != null) { var j = MiniJson.O("on", true, "vol", Num(a0)); if (a.Count > 1) { var h = a[1].Split('-'); if (h.Length != 2) return Err("usage"); j["h1"] = Num(h[0]); j["h2"] = Num(h[1]) % 24; } var r = Hub.Do(d.Id, null, "cap", j).GetAwaiter().GetResult(); if (!r.Ok || !d.Me) return r.Ok ? Ok() : Err(r.Code); }
                    return Ok("on", Cap.On, "volume", Cap.Vol, "from", Cap.From, "to", Cap.To, "active", Cap.Active);
                }
                case "volumes": if (a0 == "clear") Loud.Clear(); return Ok("volumes", Loud.All().Select(v => (object)MiniJson.O("name", v.Name, "kind", v.Kind, "day", v.Day, "night", v.Night)).ToList());
                case "output": if (a0 == null || a0 == "list") return Ok("outputs", d.S.Outs.Select(o => (object)o.ToJson()).ToList()); { var o = d.S.Outs.FirstOrDefault(x => x.Id == a0) ?? d.S.Outs.FirstOrDefault(x => x.Name.IndexOf(a0, StringComparison.OrdinalIgnoreCase) >= 0); return o == null ? Err("no-device") : Wait(Hub.Do(d.Id, null, "out", o.Id)); }
                case "queue": return main == null ? Err("nothing") : Ok("queue", Hub.Queue(d.Id, main.Sid).GetAwaiter().GetResult().Select(q => (object)q.ToJson()).ToList());
                case "transfer":
                    {
                        string to = Cli.Opt(a, "--to"), from = Cli.Opt(a, "--from"); a0 = a.Count > 0 ? a[0] : null; if (to == null && a.Count >= 2) { from = a[0]; to = a[1]; } else if (to == null) to = a0; if (to == null) return Err("usage"); var td = Get(to);
                        var fd = from != null ? Get(from) : dk != null ? d : Hub.Devs().Where(x => x.Id != td.Id && x.Online).OrderByDescending(x => x.S.Plays.Any(p => p.Playing)).FirstOrDefault(x => x.S.Main != null) ?? throw new WireException("nothing");
                        var r = Hub.Transfer(fd.Id, sid, td.Id).GetAwaiter().GetResult(); return r.Ok ? Ok("from", fd.Name, "to", td.Name) : Err(r.Code);
                    }
                case "pair":
                    if (a0 == null || a0 == "show") { if (Hub.Node.PairCode == null) Hub.Node.OpenPairing(); return Ok("code", Hub.Node.PairCode, "link", Hub.Node.PairUri, "locked", Hub.Node.PairLock, "addresses", Hub.Node.MyAddrs().Cast<object>().ToList()); }
                    if (a0 == "new") { Hub.Node.NewCode(); return Ok("code", Hub.Node.PairCode, "link", Hub.Node.PairUri, "locked", Hub.Node.PairLock, "addresses", Hub.Node.MyAddrs().Cast<object>().ToList()); }
                    if (a0 == "stop") { Hub.Node.ClosePairing(); return Ok(); }
                    { string code = Cli.Opt(a, "--code"); var l = a0.StartsWith("midias://") ? Hub.Node.PairByUri(a0) : Hub.Node.PairByCode(Hub.Node.Nearby.FirstOrDefault(f => f.Id == a0 || f.Name == a0)?.Addr ?? a0, code); return Ok("device", l.Name, "id", l.Id); }
                case "nearby": Hub.Node.Announce(); Thread.Sleep(1200); return Ok("found", Hub.Node.Nearby.Select(f => (object)MiniJson.O("id", f.Id, "name", f.Name, "kind", f.Kind, "address", f.Addr)).ToList());
                case "forget": if (a0 != null) d = Get(a0); if (d.Me) return Err("usage"); Hub.Node.Forget(d.Id); return Ok();
                case "lyrics":
                {
                    if (main == null) return Err("nothing"); if (a0 == "show") return ShowLyrics(d.Id, main.Sid) ? Ok() : Err("no-window"); var ear = LyricView.Ear(d);
                    if (a0 == "offset") { bool o = Cli.Flag(a, "--output"); string v = a.Count > 1 ? a[1] : null; if (v == null) return Err("usage"); int cur = o ? LyricSync.Out(ear.Id, ear.Kind, ear.S.Out) : LyricSync.Song(main.T); int? n = v == "reset" ? (int?)null : v[0] == '+' || v[0] == '-' ? cur + (int)Num(v) : (int)Num(v); if (o) LyricSync.SetOut(ear.Id, ear.S.Out, n); else LyricSync.SetSong(main.T, n); }
                    else if (a0 != null) return Err("usage");
                    var ly = System.Threading.Tasks.Task.Run(() => Lyrics.Get(main.T)).GetAwaiter().GetResult(); main = Hub.Find(d.Id).S.Plays.FirstOrDefault(p => p.Sid == main.Sid) ?? main; double at = LyricView.Pos(d, main); int li = ly?.Synced == true ? ly.At(at) : -1;
                    return Ok("title", main.T.Title, "position", Math.Round(at, 3), "song_ms", LyricSync.Song(main.T), "output_ms", LyricView.OutMs(d), "output", ear.S.Out?.Name, "found", ly != null, "synced", ly?.Synced == true, "line", li >= 0 ? ly.Lines[li].Value : null, "next", li + 1 < (ly?.Synced == true ? ly.Lines.Count : 0) ? ly.Lines[li + 1].Value : null);
                }
                case "history": { var rows = History.All(); int n = (int)Num(Cli.Opt(a, "-n", "20")); if (a0 == "clear") { History.Clear(); return Ok(); } return Ok("history", rows.Skip(Math.Max(0, rows.Count - n)).Reverse().Select(r => (object)MiniJson.O("at", r.At.ToString("s"), "device", r.DevName, "app", r.App, "title", r.Title, "artist", r.Artist, "heard", r.Heard)).ToList()); }
                case "connect": if (dk != null) { a.Add("--device"); a.Add(dk); } if (app != null) { a.Add("--app"); a.Add(app); } return Connect(a);
                case "quit": Later.Run(200, () => { Quit?.Invoke(); }); return Ok();
                case "test-log": return Hub.Media is FakeMedia fm ? Ok("log", fm.Log.Cast<object>().ToList()) : Err("usage");
                default: return Err("usage");
            }
        }
#if LINUX
        public static Func<string, string, bool> ShowLyrics = (d, s) => false;
#else
        static bool ShowLyrics(string d, string s) => MainForm.ShowLyrics(d, s);
#endif
        public static Action Quit;
        static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw new WireException("usage");
        static double Clock(string s) { double n = 0; foreach (var p in s.Split(':')) n = n * 60 + Num(p); return n; }
        static J OpenAny(Dev d, string what)
        {
            if (File.Exists(what) || Directory.Exists(what)) { if (!d.Me) return Err("usage"); if (!FilePlayer.Expand(new[] { what }).Any()) return Err("no-files"); var j = Hub.Jam?.Files != null ? Hub.Jam : null; if (j == null) { j = Hub.StartJam("share", new JamSource { Kind = "files" }, null, new[] { what }); j.Files.Play(true); } else { var add = j.Files.AddAll(new[] { what }); if (add.Count > 0) j.Files.Jump(add[0].Id); } return Ok(); }
            var t = Links.Parse(what); return t == null ? Err("bad-link") : Wait(Hub.OpenOn(d.Id, t, 0, false, ""));
        }
        static J JamJson() => Hub.Jam != null ? MiniJson.O("role", "host", "mode", Hub.Jam.Mode, "source", Hub.Jam.Source.Label, "buffer", Hub.Jam.BufMs, "codec", Hub.Jam.Codec.Name, "error", Hub.Jam.Error, "members", Hub.Jam.Members.Select(m => { var x = m.ToJson(); x["out"] = m.Out; return (object)x; }).ToList(), "bytes", Hub.Jam.Bytes, "watch", Hub.Jam.WatchMic, "watch_error", Hub.Jam.WatchError, "clicks", Hub.Jam.Clicking)
            : Hub.Guest != null ? MiniJson.O("role", "guest", "host", Hub.Guest.Host.Name, "own", Hub.Guest.Own, "err", Hub.Guest.Speaker?.ErrMs ?? 0, "rtt", Hub.Guest.Stream?.Clock.RttMs ?? 0, "lost", Hub.Guest.Stream?.Lost ?? 0, "buffered", Hub.Guest.Stream?.BufferedMs ?? 0, "jumps", Hub.Guest.Speaker?.Jumps ?? 0, "volume", Hub.Guest.Vol, "offset", Hub.Guest.OffsetMs, "out", Hub.Guest.Speaker?.Out) : null;

        static J Connect(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "status"; if (a.Count > 0) a.RemoveAt(0); string a0 = a.Count > 0 ? a[0] : null; var jam = Hub.Jam;
            switch (sub)
            {
                case "status": return Ok("connect", JamJson());
                case "start":
                    {
                        string to = Cli.Opt(a, "--to", "all"), app = Cli.Opt(a, "--app"), buf = Cli.Opt(a, "--buffer"), codec = Cli.Opt(a, "--codec"); bool own = Cli.Flag(a, "--own"), tone = Cli.Flag(a, "--tone") && Mono.Test, sys = Cli.Flag(a, "--system"); if (buf != null) Kit.Set("mc.buffer", Num(buf)); if (codec != null) Kit.Set("mc.codec", codec == "pcm" ? "pcm" : "opus");
                        int fi = a.IndexOf("--files"); List<string> files = null; if (fi >= 0) { files = a.Skip(fi + 1).ToList(); if (!FilePlayer.Expand(files).Any()) return Err("no-files"); }
                        var src = files != null ? new JamSource { Kind = "files" } : tone ? new JamSource { Kind = "tone" } : app != null ? new JamSource { Kind = "app", Exe = Devices.Apps().FirstOrDefault(x => x.Exe.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0 || x.Title.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0)?.Exe ?? throw new WireException("app-closed") } : new JamSource();
                        if (src.Kind == "app") src.Title = Path.GetFileNameWithoutExtension(src.Exe); if (Mono.Test && (src.Kind == "system" || src.Kind == "app") && !own) return Err("usage");
                        var ids = to == "none" ? new List<string>() : to == "all" ? Hub.Node.Links.Where(l => !l.Guest).Select(l => l.Id).Take(JamHost.MaxMembers).ToList() : to.Split(',').Select(x => (Hub.Find(x) ?? throw new WireException("no-device")).Id).ToList();
                        var j = Hub.StartJam(own ? "own" : "share", src, ids, files); if (files != null) j.Files.Play(true); return Ok("connect", JamJson(), "link", j.JoinUri());
                    }
                case "add": if (jam == null) return Err("no-session"); { var d = Hub.Find(a0) ?? throw new WireException("no-device"); if (d.Link == null) return Err("offline"); var e = jam.Invite(d.Link, false); return e == null ? Ok() : Err(e); }
                case "remove": if (jam == null) return Err("no-session"); { var m = jam.Members.FirstOrDefault(x => x.Id == a0 || x.Name == a0); if (m == null || m.Me) return Err("no-device"); jam.Drop(m.Id); return Ok(); }
                case "stop": case "leave": if (jam == null && Hub.Guest == null) return Err("no-session"); Hub.StopJam(); Hub.LeaveGuest(); return Ok();
                case "join": Hub.JoinUri(a0); return Ok();
                case "link": return jam == null ? Err("no-session") : Ok("link", jam.JoinUri(), "web", jam.WebOk ? Hub.Node.MyAddrs().Select(x => (object)jam.WebUrl(x)).ToList() : null);
                case "web": if (jam == null) return Err("no-session"); jam.WebOk = a0 != "off"; Kit.Set("mc.web", jam.WebOk); return Ok();
                case "buffer": if (jam == null) return Err("no-session"); jam.SetBuffer((int)Num(a0)); Kit.Set("mc.buffer", jam.BufMs); return Ok("buffer", jam.BufMs);
                case "volume": if (jam == null) { if (Hub.Guest == null) return Err("no-session"); Hub.Guest.MyVolume((int)Num(a0)); return Ok(); } { string dn = Cli.Opt(a, "--device"); if (dn == null) jam.SetMaster((int)Num(a0)); else jam.SetMember((jam.Members.FirstOrDefault(m => m.Id == dn || m.Name == dn) ?? throw new WireException("no-device")).Id, vol: (int)Num(a0)); return Ok(); }
                case "offset": { bool rel = a0 != null && (a0[0] == '+' || a0[0] == '-'); if (jam == null) { if (Hub.Guest == null || !rel) return Err("no-session"); Hub.Guest.Adjust(Num(a0)); return Ok(); } string dn = Cli.Opt(a, "--device"); var om = jam.Members.FirstOrDefault(m => dn == null ? m.Me : m.Id == dn || m.Name == dn) ?? throw new WireException("no-device"); jam.SetMember(om.Id, offset: (rel ? om.OffsetMs : 0) + Num(a0)); return Ok("offset", om.OffsetMs); }
                case "clicks": if (jam == null) return Err("no-session"); jam.Clicks(a0 != "off"); return jam.Clicking == (a0 != "off") ? Ok() : Err("failed");
                case "watch": if (jam == null) return Err("no-session"); if (!JamHost.Lab) return Err("lab"); { if (a0 == "off") { jam.SetWatch(null); return Ok(); } string wn = Cli.Opt(a, "--mic"); jam.SetWatch((jam.Members.FirstOrDefault(m => wn == null ? m.Me : m.Id == wn || m.Name == wn) ?? throw new WireException("no-device")).Id); return Ok(); }
                case "calibrate": if (jam == null) return Err("no-session"); { string mn = Cli.Opt(a, "--mic"); var mic = jam.Members.FirstOrDefault(m => mn == null ? m.Me : m.Id == mn || m.Name == mn) ?? throw new WireException("no-device"); var r = jam.Calibrate(mic.Id).GetAwaiter().GetResult(); return Ok("result", r.Select(x => (object)MiniJson.O("device", x.Key.Name, "late", double.IsNaN(x.Value) ? (object)null : Math.Round(x.Value, 2), "offset", x.Key.OffsetMs, "left", x.Key.Left == null ? (object)null : Math.Round(x.Key.Left.Value, 2), "output", x.Key.Out)).ToList()); }
                case "suggest": if (Hub.Guest != null) Hub.Guest.Suggest(string.Join(" ", a)); else if (jam != null) jam.AddSuggestion(Hub.MyName, string.Join(" ", a), null); else return Err("no-session"); return Ok();
                case "dj": if (jam == null) { if (Hub.Guest == null) return Err("no-session"); if (a0 == null) return Ok("dj", Hub.Guest.IsDj(Hub.Node.Me.Id)); Hub.Guest.Ctl(a0, a.Count > 1 ? a0 == "seek" ? (object)Num(a[1]) : a[1] : null); return Ok(); }
                    { if (a0 == null) return Ok("dj", jam.Dj); if (a0 == "off") { jam.SetDj(null); return Ok(); } var m = jam.Members.FirstOrDefault(x => x.Id == a0 || x.Name == a0); return m == null ? Err("no-device") : jam.SetDj(m.Id) ? Ok("dj", m.Id) : Err("dj-old"); }
                case "even": if (jam == null) return Err("no-session"); if (!Kit.GetBool("lab.room", false)) return Err("lab-room"); if (a0 == "undo") { jam.Uneven(); return Ok(); } { string mn = Cli.Opt(a, "--mic"); var mic = jam.Members.FirstOrDefault(m => mn == null ? m.Me : m.Id == mn || m.Name == mn) ?? throw new WireException("no-device"); return Ok("levels", jam.Even(mic.Id).GetAwaiter().GetResult().Select(x => (object)MiniJson.O("device", x.Key.Name, "db", double.IsNaN(x.Value) ? (object)null : Math.Round(x.Value, 1), "vol", x.Key.Vol)).ToList()); }
                case "asks": return jam == null ? Err("no-session") : Ok("asks", jam.Suggestions.Select(s => (object)s.ToJson()).ToList());
                default: return Err("usage");
            }
        }
    }
}

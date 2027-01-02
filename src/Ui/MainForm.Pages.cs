// 기기 · 들은 기록 · 설정 화면
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Midias.Audio;
using NowKit;
using NowKit.UI;

namespace Midias
{
    public sealed partial class MainForm
    {
        // ── 기기 ──
        void BuildDevices(FlowLayoutPanel f)
        {
            var ds = Hub.Devs().Where(d => !d.Me).ToList(); Header(f, "기기", ds.Count == 0 ? "아직 연결한 기기가 없습니다." : I18n.F("연결한 기기 {0}대 가운데 {1}대가 켜져 있습니다.", ds.Count, ds.Count(d => d.Online)));
            f.Controls.Add(PairCard());

            var near = new TCard("근처에서 찾은 기기"); var found = Demo.On ? new List<Found>() : Hub.Node.Nearby; foreach (var x in found) { var b = new TButton("연결", BtnKind.Primary); b.Click += (s, e) => ByCode(x.Addr, x.Name); Row(near, x.Name + "  (" + I18n.T(Ui.KindName(x.Kind)) + ")", b); } if (found.Count == 0) Full(near, Sub("찾는 중입니다. 다른 기기에서 Midias 를 열어 주세요.")); var man = new TButton("주소로 연결…"); man.Click += (s, e) => { var a = Dialogs.Input(this, "상대 기기의 주소를 넣어 주세요. Tailscale 같은 VPN 주소나 이름도 됩니다."); if (!string.IsNullOrWhiteSpace(a)) ByCode(a.Trim(), a.Trim()); }; Full(near, man); f.Controls.Add(near);

            foreach (var d in ds)
            {
                var p = d.Peer; var c = new TCard(d.Name, I18n.T(Ui.KindName(d.Kind)) + "  ·  " + (d.Online ? I18n.T("연결됨") + (d.Link != null && d.Link.Rtt >= 0 ? "  ·  " + d.Link.Rtt.ToString("0") + " ms" : "") : I18n.T("연결 안 됨"))); var ctl = new TCheck("이 기기가 내 PC 의 음악을 조작할 수 있게") { Checked = p?.MayControl ?? true }; ctl.CheckedChanged += (s, e) => { p.MayControl = ctl.Checked; Hub.Node.Save(); }; var op = new TCheck("이 기기에서 이 PC 로 이어 듣기를 보낼 수 있게") { Checked = p?.MayOpen ?? true }; op.CheckedChanged += (s, e) => { p.MayOpen = op.Checked; Hub.Node.Save(); }; Full(c, ctl); Full(c, op);
                var re = new TButton("다시 연결해 보기"); re.Click += (s, e) => { Hub.Node.Retry(d.Id); Say("연결해 보는 중…"); }; var del = new TButton("연결 지우기", BtnKind.Ghost); del.Click += (s, e) => { if (Dialogs.Confirm(this, I18n.F("{0} 연결을 지울까요? 다시 쓰려면 새로 연결해야 합니다.", d.Name), "지우기", "취소", true)) { Hub.Node.Forget(d.Id); RefreshPage(); } }; Full(c, d.Online ? L.Row(del) : L.Row(re, del)); f.Controls.Add(c);
            }
            string shape = string.Join(",", ds.Select(d => d.Id + d.Online)) + "|" + string.Join(",", found.Select(x => x.Id)); _onState = () => { var s = string.Join(",", Hub.Devs().Where(d => !d.Me).Select(d => d.Id + d.Online)) + "|" + (Demo.On ? "" : string.Join(",", Hub.Node.Nearby.Select(x => x.Id))); if (s != shape) { shape = s; RefreshPage(); } };
        }
        /// <summary>QR 과 6자리 코드. 페이지를 다시 그려도, 이 카드만 고쳐 그려도 코드는 Node 가 가진 그대로 (바뀌는 때는 Node.Fresh 를 볼 것)</summary>
        TCard PairCard()
        {
            var node = Hub.Node; if (!Demo.On) node.OpenPairing(); int px = T.Dpi(190); string shown = null; List<string> adrs = null; int n = 0; Bitmap im = null;
            var add = new TCard("새 기기 연결", "한 번만 연결하면 다음부터는 저절로 이어집니다"); var pic = new PictureBox { AccessibleName = I18n.T("연결 QR 코드") }; pic.Disposed += (s, e) => im?.Dispose();
            var num = new Label { AutoSize = true, Font = T.Cur.Huge, ForeColor = T.Cur.Text, BackColor = Color.Transparent }; var adr = L.Text("", true, 360); var note = L.Text("", true, 360); var fresh = new TButton("새 코드"); fresh.Click += (s, e) => { if (!Demo.On) node.NewCode(); };
            void Set(Label l, string t, Color c) { if (l.Text != t) l.Text = t; if (l.ForeColor != c) l.ForeColor = c; }
            void Fill()
            {
                if (adrs == null || n++ % 20 == 0) adrs = Demo.On ? new List<string> { "192.168.0.10:47640" } : node.MyAddrs();   // 주소 목록은 가끔만 (10초)
                string uri = Demo.On ? "midias://pair?demo" : node.PairUri, code = Demo.On ? "482913" : node.PairCode; if (uri == null || code == null) return; int wait = Demo.On ? 0 : node.PairLock;
                if (uri != shown) { shown = uri; var old = im; im = Qr(uri, px); pic.Image = im; pic.Size = im.Size; old?.Dispose(); }
                Set(num, code.Insert(3, " "), wait > 0 ? T.Cur.SubText : T.Cur.Text); Set(adr, I18n.T("이 PC 주소") + "  " + string.Join("  ·  ", adrs.Take(3)), T.Cur.SubText);
                if (wait > 0) Set(note, I18n.F("틀린 코드가 다섯 번 들어와 막아 두었습니다. {0} 뒤부터 이 코드를 받습니다. QR 은 지금도 됩니다.", Ui.Wait(wait)), T.Cur.Warn); else Set(note, I18n.T("이 화면을 보는 동안 코드는 그대로입니다. 기기를 연결하면 새 코드로 바뀝니다."), T.Cur.SubText);
            }
            Fill(); _onPair = Fill; _onTick = () => { if (Demo.On) return; node.OpenPairing(); Fill(); };   // 보이는 동안 시간만 늘림
            var col = L.Stack(L.Text("폰의 Midias 에서 'QR 찍기' 로 비추거나, 이 코드를 넣어 주세요.", false, 360), num, adr, note, fresh); col.Margin = new Padding(T.Dpi(18), 0, 0, 0); Full(add, L.Row(pic, col)); return add;
        }
        void ByCode(string addr, string name) { var c = Dialogs.Input(this, I18n.F("{0} 화면에 보이는 6자리 코드를 넣어 주세요. 상대 기기에서 '기기' 화면을 열면 나옵니다.", name)); if (string.IsNullOrWhiteSpace(c)) return; Busy(() => Hub.Node.PairByCode(addr, c), "devices"); }

        // ── 들은 기록 ──
        static int _range = 1;
        void BuildHistory(FlowLayoutPanel f)
        {
            var all = History.All(); var from = _range == 0 ? DateTime.Today : _range == 1 ? DateTime.Today.AddDays(-6) : _range == 2 ? DateTime.Today.AddDays(-29) : DateTime.MinValue; var rows = all.Where(r => r.At >= from).ToList(); double sec = rows.Sum(r => r.Heard); Header(f, "들은 기록", rows.Count == 0 ? "이 기간에 남은 기록이 없습니다." : I18n.F("{0}곡을 {1} 동안 들었습니다.", rows.Count, Span(sec))); TodayCard(f); MarkCard(f);
            var seg = new TSegment("오늘", "7일", "30일", "전체") { SelectedIndex = _range }; seg.SelectedIndexChanged += (s, e) => { _range = seg.SelectedIndex; BeginInvoke(new Action(RefreshPage)); }; f.Controls.Add(L.Row(seg));
            if (rows.Count > 0)
            {
                void Tops(string title, Func<History.Row, string> by, int n) { var c = new TCard(title); var l = History.Best(rows, by, n); double max = l.Count > 0 ? l[0].Sec : 1; foreach (var x in l) { var bar = new TProgress(220) { Value = x.Sec / max }; bar.Margin = new Padding(0, T.Dpi(8), T.Dpi(8), 0); var nm = L.Text(x.Name, false, 330); nm.UseMnemonic = false; Row(c, x.Name.Length > 34 ? x.Name.Substring(0, 33) + "…" : x.Name, L.Row(bar, L.Text(I18n.F("{0}번", x.Count) + "  ·  " + Span(x.Sec), true))); nm.Dispose(); } f.Controls.Add(c); }
                Tops("많이 들은 가수", r => r.Artist, 5); Tops("많이 들은 곡", r => r.Title, 5); Tops("어디서 들었나", r => r.DevName + " · " + I18n.T(r.App), 5);
                var lc = new TCard("재생한 곡"); var list = new TList { Width = T.Dpi(760), Height = T.Dpi(320) }; list.Col("시각", 130).Col("제목", 250).Col("가수", 150).Col("기기", 110).Col("앱", 120); DarkScroll.Apply(list); list.SetRows(rows.OrderByDescending(r => r.At).Take(500).Select(r => new TRow(r, r.At.ToString("MM-dd HH:mm"), r.Title, r.Artist, r.DevName, I18n.T(r.App)).K(r.At, r.Title, r.Artist, r.DevName, r.App))); Full(lc, list); f.Controls.Add(lc);
            }
            var o = new TCard("기록 관리"); var on = new TCheck("들은 곡을 이 PC 에 남기기") { Checked = History.On }; on.CheckedChanged += (s, e) => Kit.Set("history", on.Checked); Full(o, on); Full(o, Sub("30초 넘게 들은 곡만 남습니다. 기록은 이 PC 에만 있고 어디로도 보내지 않습니다.")); var ex = new TButton("파일로 저장…"); ex.Click += (s, e) => { using (var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "Midias.csv" }) if (d.ShowDialog(this) == DialogResult.OK) try { string Q(string x) => "\"" + (x ?? "").Replace("\"", "\"\"") + "\""; File.WriteAllLines(d.FileName, new[] { "at,device,app,title,artist,album,seconds" }.Concat(all.Select(r => string.Join(",", r.At.ToString("s"), Q(r.DevName), Q(r.App), Q(r.Title), Q(r.Artist), Q(r.Album), r.Heard.ToString("0")))), new UTF8Encoding(true)); Say("저장했습니다."); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Dialogs.Error(this, "파일로 저장하지 못했습니다. 그 파일이 다른 프로그램에 열려 있거나 쓸 수 없는 폴더입니다."); } }; var del = new TButton("모두 지우기", BtnKind.Ghost); del.Click += (s, e) => { if (Dialogs.Confirm(this, "들은 기록을 모두 지울까요? 되돌릴 수 없습니다.", "지우기", "취소", true)) { History.Clear(); RefreshPage(); } }; Full(o, L.Row(ex, del)); f.Controls.Add(o);
        }
        static string Span(double s) => s < 3600 ? I18n.F("{0}분", Math.Max(1, (int)(s / 60))) : I18n.F("{0}시간 {1}분", (int)(s / 3600), (int)(s / 60 % 60));

        // ── 설정 ──
        TCheck Bind(string key, bool def, string text, Action<bool> after = null) { var c = new TCheck(text) { Checked = Kit.GetBool(key, def) }; c.CheckedChanged += (s, e) => { Kit.Set(key, c.Checked); after?.Invoke(c.Checked); }; return c; }
        void BuildMore(FlowLayoutPanel f)
        {
            var views = new TCard("가사와 컨트롤러");
            var picker = new TCombo(260, CaptionWindow.Modes.Select(n => (object)I18n.T(n)).ToArray());
            var launch = new TButton("열기");
            launch.Click += (sender, args) => CaptionWindow.Open(picker.SelectedIndex);
            Full(views, L.Row(picker, launch));
            Full(views, Sub("오른쪽 클릭으로 보기 설정 · 드래그로 이동 · 휠로 자막 크기 또는 가사 줄 조절"));
            f.Controls.Add(views);
            var me = new TCard("이 PC"); var nm = new TInput(260); nm.Text = Hub.MyName; var sv = new TButton("바꾸기"); sv.Click += (s, e) => { var n = nm.Text.Trim(); if (n == "") return; if (n.Length > 40) n = n.Substring(0, 40); Kit.Set("device.name", n); Hub.Node.Me.Name = n; Say("바꿨습니다. 다른 기기에는 다음 연결 때 보입니다."); }; Row(me, "보이는 이름", L.Row(nm, sv)); var au = new TCheck("Windows 를 켜면 함께 시작 (알림 영역)") { Checked = Autostart.On, Enabled = !Kit.Portable }; au.CheckedChanged += (s, e) => Autostart.Set(au.Checked); Full(me, au); Full(me, Bind("tray.stay", true, "창을 닫아도 알림 영역에 남아 연결 지키기")); Full(me, Bind("notice", true, "이어 듣기 · 연결 알림 보기")); Full(me, Bind("net.visible", true, "연결하지 않은 기기에도 이 PC 이름이 보이게")); Full(me, Bind("hotkeys", false, "어디서나 단축키로 조작 (Ctrl + Alt + Space · ← → 곡 · ↑ ↓ 볼륨)", b => { if (b) Hot(); else UnHot(); })); f.Controls.Add(me);
            var a = new TCard("자동으로"); Full(a, Bind("auto.call", true, "연결된 폰에 전화가 오면 이 PC 의 음악 멈추기")); Full(a, Bind("auto.resume", true, "통화가 끝나면 다시 재생")); Full(a, Bind("auto.single", false, "다른 기기에서 재생을 시작하면 이 PC 는 멈추기")); Full(a, Bind("auto.headphones", false, "폰에 이어폰을 연결하면 이 PC 에서 듣던 곡을 폰으로 넘기기")); Full(a, Bind("sleep.fade", true, "취침 타이머가 끝날 때 소리를 서서히 줄이기")); f.Controls.Add(a); RuleCard(f); VolumeCard(f); KeepCards(f);
            var y = new TCard("브라우저"); Full(y, L.Text(Hub.Ext.On ? "확장 프로그램이 연결돼 있습니다. 유튜브 탭의 곡 주소를 바로 압니다." : "확장 프로그램을 넣으면 유튜브 · 유튜브 뮤직 탭의 곡 주소와 대기열을 바로 알아서, 곡을 고르지 않아도 이어집니다.", false, 720)); var px = new TButton("확장 프로그램 준비", BtnKind.Normal, "\uEA86"); px.Click += (s, e) => ExtSetup(); Full(y, px); Full(y, Sub("Chrome · Edge · Brave · 웨일 · Vivaldi 에서 됩니다. 정보는 이 PC 밖으로 나가지 않습니다.")); Full(y, Sub("주소를 모르는 곡을 이어 들을 때는 유튜브 뮤직의 검색 화면을 엽니다. 거기서 곡을 한 번 누르면 기억해 두고, 다음부터는 바로 이어집니다.")); var fg = new TButton("기억한 곡 주소 지우기", BtnKind.Ghost); fg.Click += (s, e) => { TrackMap.Clear(); Say("지웠습니다."); }; Full(y, L.Row(fg, L.Text(I18n.F("{0}곡 기억 중", TrackMap.Count), true))); f.Controls.Add(y);
            var m = new TCard("MusiConnect"); Full(m, Bind("mc.auto", true, "연결한 기기가 부르면 묻지 않고 바로 함께 재생")); var outs = Demo.On ? new List<OutDev> { new OutDev { Id = "a", Name = "스피커" } } : Devices.Outputs(); var ids = new[] { "" }.Concat(outs.Select(o => o.Id)).ToList(); var dv = new TCombo(340, new object[] { I18n.T("Windows 기본 장치") }.Concat(outs.Select(o => (object)o.Name)).ToArray()) { SelectedIndex = Math.Max(0, ids.IndexOf(Kit.Get("mc.device"))) }; dv.SelectedIndexChanged += (s, e) => Kit.Set("mc.device", ids[dv.SelectedIndex]); Row(m, "소리 낼 장치", dv); var qs = new[] { "opus128", "opus192", "opus320", "pcm" }; var q = new TCombo(340, "보통 (Opus 128 kbps)", "좋음 (Opus 192 kbps)", "아주 좋음 (Opus 320 kbps)", "원음 (PCM 16비트, 기기마다 1.6 Mbps)") { SelectedIndex = Kit.Get("mc.codec", "opus") == "pcm" ? 3 : Kit.GetNum("mc.kbps", 192) >= 320 ? 2 : Kit.GetNum("mc.kbps", 192) >= 192 ? 1 : 0 }; q.SelectedIndexChanged += (s, e) => { Kit.Set("mc.codec", q.SelectedIndex == 3 ? "pcm" : "opus"); if (q.SelectedIndex < 3) Kit.Set("mc.kbps", new[] { 128, 192, 320 }[q.SelectedIndex]); }; Row(m, "음질", q); Full(m, Sub("바꾼 것은 다음 MusiConnect 부터 적용됩니다.")); f.Controls.Add(m);
            var ly = new TCard("가사"); Full(ly, Bind("lyrics.mood", false, "곡에 맞춰 가사 꾸미기")); Full(ly, Bind("lyrics.online", false, "없으면 인터넷(LRCLIB)에서 찾기")); Full(ly, Bind("lyrics.multi", false, "다중 검색 · Karalyr와 lyrics.ovh에도 곡명과 가수 전송")); Full(ly, Sub("같은 음원은 한국어 가사를 먼저 찾습니다. 내 .ko.lrc와 .lrc 파일을 우선합니다. 인터넷 검색 시 곡명, 가수, 앨범, 재생 길이를 LRCLIB에 보냅니다.")); var ld = new TButton("가사 폴더 열기", BtnKind.Normal); ld.Click += (s, e) => Kit.Open(Lyrics.Dir); Full(ly, ld); f.Controls.Add(ly);
            var lb = new TCard("실험실", "아직 다듬는 중이라 잘 안 될 수 있습니다"); Full(lb, Bind("lab.latency", false, "MusiConnect 버퍼를 0.1초까지 줄이기 (유선 네트워크용)", b => Kit.Set("mc.buffer", b ? 100 : 500))); Full(lb, Bind("lab.sync", false, "MusiConnect 완벽한 싱크")); Full(lb, Sub("마이크로 기기와 출력 장치마다 늦는 만큼을 재서 맞추고 기억합니다. 1 ms 씩 손으로 맞추거나, 듣는 동안 계속 맞출 수도 있습니다. 연결한 내 기기가 부탁할 때만 이 PC 의 마이크를 켜고, 녹음은 저장하지 않습니다."));
            Full(lb, Bind("lab.room", false, "방 소리 맞추기")); Full(lb, Sub("MusiConnect 에서 마이크를 둔 자리에 모든 기기가 비슷한 크기로 들리게 볼륨을 고릅니다. 짧은 '삑' 소리의 크기로 재기 때문에 저음이 센 스피커는 귀로 한 번 더 맞춰야 할 수 있습니다.")); Full(lb, Bind("lab.gap", false, "곡 사이 빈틈 없애기", b => { var j = Hub.Jam; if (j?.Files != null) j.Files.Tight = b; })); Full(lb, Sub("MusiConnect 로 내 음악 파일을 들을 때, 곡 앞뒤의 무음을 최대 10초까지 건너뛰어 바로 이어 줍니다. 일부러 넣은 침묵도 건너뜁니다. 다른 앱의 재생에는 쓰지 못합니다.")); f.Controls.Add(lb); var w = new TButton("처음 설정 다시", BtnKind.Ghost); w.Click += (s, e) => { FirstRun.Run(this, Setup.Steps); AfterSetup(); }; f.Controls.Add(L.Row(w));
        }
        void AfterSetup() { Hot(); if (Page == "settings" || Page == "now") RefreshPage(); if (Setup.GoPair) { Setup.GoPair = false; ShowPage("devices"); } }
        /// <summary>확장 프로그램 폴더를 이 PC 전용 열쇠와 함께 만들어 두고, 넣는 방법을 보여 줌</summary>
        void ExtSetup()
        {
            string src = Path.Combine(Kit.ExeDir, "extension"), dst = Path.Combine(Kit.DataDir, "extension"); try { Directory.CreateDirectory(dst); foreach (var x in Directory.GetFiles(src)) File.Copy(x, Path.Combine(dst, Path.GetFileName(x)), true); File.WriteAllText(Path.Combine(dst, "token.json"), MiniJson.Write(MiniJson.O("port", Hub.Node.Port, "token", ExtBridge.Token)), new UTF8Encoding(false)); } catch (Exception ex) { Kit.Log("확장 프로그램 준비 실패: " + ex.Message); Dialogs.Error(this, "확장 프로그램 폴더를 만들지 못했습니다."); return; }
            if (Dialogs.Confirm(this, I18n.T("1. 브라우저 주소 창에 chrome://extensions 를 넣어 엽니다. (Edge 는 edge://extensions)\n2. '개발자 모드' 를 켭니다.\n3. '압축해제된 확장 프로그램을 로드합니다' 를 누르고 아래 폴더를 고릅니다.\n4. 열려 있던 유튜브 탭을 새로 고칩니다.") + "\n\n" + dst, "폴더 열기", "닫기", false, "확장 프로그램 넣기")) Kit.Open(dst);
        }
    }
}

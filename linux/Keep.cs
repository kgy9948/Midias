// 곡 손질 · 구간 되풀이 · 갈피 · 모두 멈춤 · 밤 소리 한도 화면 (일은 ../src/App/Keep.cs 가 함). Windows 판 MainForm.Keep.cs 와 같은 말
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;

namespace Midias
{
    sealed partial class MainWindow
    {
        static string ShapeKeep() => "|" + Hush.Waiting + string.Join(",", Hub.Devs().SelectMany(d => d.S.Plays).Select(p => p.LoopA + "-" + p.LoopB));
        Control HushButton()
        {
            if (Hub.Devs().Any(d => d.Online && d.S.Plays.Any(p => p.Playing))) return new TButton("모두 멈춤", BtnKind.Normal, "pause", async () => { int n = await Hush.All(); Toast(n == 0 ? "멈추지 못했습니다." : I18n.F("{0}곳에서 나오던 음악을 멈췄습니다. 같은 자리에서 다시 재생할 수 있습니다.", n)); });
            return Hush.Waiting == 0 ? null : new TButton("멈춘 음악 다시 재생", BtnKind.Normal, "play", async () => { int n = await Hush.Back(); Toast(n == 0 ? "그사이 곡이 바뀌었거나 기기가 꺼져 다시 재생할 것이 없습니다." : I18n.F("{0}곳에서 다시 재생합니다.", n)); });
        }
        Play Fresh(Dev d, Play p) => Cur(d.Id)?.S.Plays.FirstOrDefault(x => x.Sid == p.Sid) ?? p;
        static double? Sec(string s) { s = (s ?? "").Trim(); if (s == "") return 0; double n = 0; var ps = s.Split(':'); if (ps.Length > 3) return null; foreach (var x in ps) { if (!double.TryParse(x, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) || v < 0) return null; n = n * 60 + v; } return n; }
        (TInput, Control) TimeBox(double v, Func<double> now) { var i = new TInput(110, "1:05", v > 0 ? Ui.Time(v) : ""); return (i, L.Row(i, new TButton("지금 자리", BtnKind.Normal, null, () => i.Text = Ui.Time(now())))); }

        async Task SongBox(Dev d, Play p)
        {
            var n = Keep.Song(p.T); bool fit = n == null || n.Fits(p.T); var (a, ra) = TimeBox(fit ? n?.From ?? 0 : 0, () => Fresh(d, p).Now); var (z, rz) = TimeBox(fit ? n?.To ?? 0 : 0, () => Fresh(d, p).Now); var sk = new TCheck("이 곡은 나오면 건너뛰기") { Checked = n?.Skip == true }; var head = Bold(p.T.Title + (p.T.Artist == "" ? "" : " — " + p.T.Artist));
            while (true)
            {
                int r = await Dialogs.Custom(this, "곡 손질", fit ? "비워 두면 원래대로입니다. 어떤 앱에서 나오든 적용되고, 연결한 기기에도 함께 적용됩니다. 앞부분을 듣고 싶으면 재생 위치를 앞으로 옮기면 그대로 들립니다." : "길이가 다른 음원에 해 둔 손질이 있습니다. 여기서 저장하면 이 음원의 것으로 바뀝니다.", n == null ? new[] { "저장", "취소" } : new[] { "저장", "손질 지우기", "취소" }, b => { foreach (var c in new Control[] { head, ra, rz, sk }) (c.Parent as Panel)?.Children.Remove(c); b.Body.Children.Add(head); b.Body.Children.Add(new TRowPanel("여기부터 시작", ra)); b.Body.Children.Add(new TRowPanel("여기에서 다음 곡", rz)); b.Body.Children.Add(sk); }, 560);
                if (n != null && r == 1) { Keep.Set(p.T, x => { x.From = x.To = 0; x.Skip = false; }); Toast("손질을 지웠습니다."); return; } if (r != 0) return; var f0 = Sec(a.Text); var t0 = Sec(z.Text);
                if (f0 == null || t0 == null) { await Dialogs.Info(this, "시각은 1:05 처럼 적어 주세요."); (a, ra) = TimeBox(0, () => Fresh(d, p).Now); (z, rz) = TimeBox(0, () => Fresh(d, p).Now); continue; } if (t0 > 0 && t0 < f0 + 1) { await Dialogs.Info(this, "끝은 시작보다 1초 넘게 뒤여야 합니다."); (a, ra) = TimeBox(f0.Value, () => Fresh(d, p).Now); (z, rz) = TimeBox(0, () => Fresh(d, p).Now); continue; }
                bool skip = sk.Checked; Toast(Keep.Set(p.T, x => { x.From = f0.Value; x.To = t0.Value; x.Skip = skip; }) ? "저장했습니다." : "제목을 모르는 곡은 손질할 수 없습니다."); return;
            }
        }
        async Task LoopBox(Dev d, Play p)
        {
            bool on = p.LoopB > 0; double at = p.Now; var (a, ra) = TimeBox(on ? p.LoopA : Math.Max(0, at - 15), () => Fresh(d, p).Now); var (z, rz) = TimeBox(on ? p.LoopB : at, () => Fresh(d, p).Now); if (a.Text == "") a.Text = "0:00"; int r = await Dialogs.Custom(this, "구간 되풀이", I18n.F("{0} 에서 고른 구간만 계속 재생합니다. 곡이 바뀌거나 구간 밖으로 멀리 옮기면 저절로 꺼집니다.", d.Name), on ? new[] { "되풀이", "되풀이 끄기", "취소" } : new[] { "되풀이", "취소" }, b => { b.Body.Children.Add(new TRowPanel("처음", ra)); b.Body.Children.Add(new TRowPanel("끝", rz)); b.Body.Children.Add(L.Text("스트리밍 앱은 자리를 옮길 때마다 다시 불러오느라 되풀이되는 사이가 조금 뜰 수 있습니다.", true)); }, 540);
            if (on && r == 1) { Do(d, p.Sid, "loop", MiniJson.O("a", 0.0, "b", 0.0)); return; } if (r != 0) return; var x = Sec(a.Text); var y = Sec(z.Text); if (x == null || y == null) { await Dialogs.Info(this, "시각은 1:05 처럼 적어 주세요."); return; } if (y < x + 1) { await Dialogs.Info(this, "끝은 시작보다 1초 넘게 뒤여야 합니다."); return; } Do(d, p.Sid, "loop", MiniJson.O("a", x.Value, "b", y.Value));
        }
        async Task MarkIt(Dev d, Play p0) { var p = Fresh(d, p0); double at = p.Now; var s = await Dialogs.Input(this, I18n.F("{0} 의 {1} 에 갈피를 꽂습니다. 메모는 비워 두어도 됩니다.", p.T.Title, Ui.Time(at)), "", "갈피 꽂기…"); if (s == null) return; Toast(Keep.Mark(p.T, at, d.Name, s) == null ? "제목도 주소도 모르는 곡에는 꽂을 수 없습니다." : "갈피를 꽂았습니다. '들은 기록' 에서 이어 들을 수 있습니다."); }
        IEnumerable<(string, string, Action)> KeepMenu(Dev d, Play p)
        {
            yield return ("갈피 꽂기…", "star", () => _ = MarkIt(d, p)); if (p.T.Title != "") yield return ("곡 손질…", "edit", () => _ = SongBox(d, p)); if ((d.Me || d.S.Has("loop")) && p.Can.Contains("seek")) yield return ("구간 되풀이…", "refresh", () => _ = LoopBox(d, p));
        }
        void MarkCard(StackPanel f)
        {
            var ms = Keep.Marks; var c = new TCard("갈피", ms.Count == 0 ? "재생 카드의 더 보기(⋯)에서 듣던 자리에 갈피를 꽂아 두면 여기에 모입니다" : "꽂아 둔 자리부터 어느 기기에서든 이어 듣습니다"); f.Children.Add(c); if (ms.Count == 0) return;
            var l = new TList { Height = Math.Min(280, 70 + ms.Count * 34) }; l.Col("곡", 250).Col("자리", 70, 1).Col("메모", 190).Col("꽂은 기기", 110).Col("날짜", 80); l.SetRows(ms.Select(m => new TRow(m, K(m.T.Title + (m.T.Artist == "" ? "" : " — " + m.T.Artist)), Ui.Time(m.Pos), K(m.Note), K(m.Where), m.Time.ToString("MM-dd")).K(m.T.Title, m.Pos, m.Note, m.Where, m.Made)));
            async Task Go(string id) { if (l.SelectedRow?.Tag is not Bookmark m) { Toast("이어 들을 곡을 먼저 고르세요."); return; } var d = Cur(id); if (d == null) return; Toast(I18n.F("{0}에서 여는 중…", d.Name)); var o = await Task.Run(() => Keep.Go(m, id, s => Dispatcher.UIThread.Post(() => Toast(I18n.F("{0}에 연 검색 화면에서 이 곡을 누르면 같은 위치로 맞춥니다.", d.Name))))); Toast(o.Ok ? I18n.F("{0}에서 이어서 재생합니다.", d.Name) : Cmds.Why(o.Code)); } l.RowActivated += _x => _ = Go(Hub.Node.Me.Id);
            var other = new TButton("다른 기기에서…", BtnKind.Normal, "share"); other.Click += (s, e) => { var ds = Hub.Devs().Where(d => !d.Me && d.Online).ToList(); if (ds.Count == 0) Toast("연결된 기기가 없습니다."); else Menus.Show(other, ds.Select(d => (K(d.Name), "phone", (Action)(() => _ = Go(d.Id)))).ToArray()); };
            c.Full(l, L.Row(new TButton("여기서 이어 듣기", BtnKind.Primary, "play", () => _ = Go(Hub.Node.Me.Id)), other, new TButton("메모 고치기…", BtnKind.Ghost, "edit", async () => { if (l.SelectedRow?.Tag is not Bookmark m) return; var x = await Dialogs.Input(this, "이 갈피의 메모", m.Note); if (x == null) return; Keep.Edit(m.Id, x.Trim()); RefreshPage(); }), new TButton("빼기", BtnKind.Ghost, "trash", () => { if (l.SelectedRow?.Tag is Bookmark m) { Keep.Edit(m.Id, null, true); RefreshPage(); } })));
        }
        void KeepCards(StackPanel f)
        {
            var hs = Enumerable.Range(0, 24).Select(h => (object)I18n.F("{0}시", h)).ToArray(); var h1 = new TCombo(100, hs) { SelectedIndex = Cap.From }; var h2 = new TCombo(100, hs) { SelectedIndex = Cap.To }; h1.SelectedIndexChanged += (s, e) => { if (h1.SelectedIndex >= 0) Kit.Set("cap.h1", (double)h1.SelectedIndex); }; h2.SelectedIndexChanged += (s, e) => { if (h2.SelectedIndex >= 0) Kit.Set("cap.h2", (double)h2.SelectedIndex); }; var vs = Enumerable.Range(1, 19).Select(x => x * 5).ToList(); var v = new TCombo(100, vs.Select(x => (object)(x + " %")).ToArray()) { SelectedIndex = Math.Max(0, vs.FindIndex(x => x >= Cap.Vol)) }; v.SelectedIndexChanged += (s, e) => { if (v.SelectedIndex >= 0) Kit.Set("cap.vol", (double)vs[v.SelectedIndex]); };
            f.Children.Add(new TCard("밤 소리 한도").Full(Bind("cap.on", false, "정한 시간에는 이 PC 의 볼륨이 한도를 넘지 않게", _b => Hub.Kick())).Row("시간", L.Row(h1, L.Text("~"), h2)).Row("가장 큰 볼륨", v).Full(L.Text("시간이 되면 서서히 낮추고, 다른 기기나 단축키로 올려도 한도까지만 올라갑니다. 한도보다 작은 볼륨은 그대로 둡니다.", true)));
            var k = new TCard("손질한 곡"); var l = Keep.Songs; if (l.Count == 0) k.Full(L.Text("노래 앞의 긴 인사말이나 끝의 침묵, 듣고 싶지 않은 곡을 한 번 정해 두면 다음부터 알아서 건너뜁니다. 재생 카드의 더 보기(⋯)에서 '곡 손질' 을 고르세요.", true));
            foreach (var n in l.Take(50)) k.Full(L.Split(new StackPanel { Children = { Raw(n.Title + (n.Artist == "" ? "" : " — " + n.Artist)), Raw(n.Say(), true) } }, new TButton("", BtnKind.Ghost, "trash", () => { Keep.Set(new Track { Title = n.Title, Artist = n.Artist, Dur = n.Dur }, x => { x.From = x.To = 0; x.Skip = false; }); RefreshPage(); }, "손질 지우기"))); if (l.Count > 50) k.Full(L.Text(I18n.F("그 밖에 {0}곡", l.Count - 50), true)); f.Children.Add(k);
        }
    }
}

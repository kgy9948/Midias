// 그림 찍기용 꾸민 자료 (실제 기기 · 곡이 아님)
using System;
using System.Collections.Generic;
using System.Linq;
using Midias.Audio;
using NowKit;

namespace Midias
{
    public static class Demo
    {
        public static bool On; public static List<AppAudio> Apps = new() { new AppAudio { Exe = "firefox.exe", Title = "Firefox", Active = true }, new AppAudio { Exe = "vlc.exe", Title = "VLC" } };
        static byte[] Cover(SkiaSharp.SKColor a, SkiaSharp.SKColor b, int kind)
        {
            using var s = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(300, 300)); var c = s.Canvas; using var p = new SkiaSharp.SKPaint { IsAntialias = true, Shader = SkiaSharp.SKShader.CreateLinearGradient(new SkiaSharp.SKPoint(0, 0), new SkiaSharp.SKPoint(180, 300), new[] { a, b }, null, SkiaSharp.SKShaderTileMode.Clamp) }; c.DrawRect(0, 0, 300, 300, p); using var w = new SkiaSharp.SKPaint { IsAntialias = true, Color = new SkiaSharp.SKColor(255, 255, 255, 220) }; using var d = new SkiaSharp.SKPaint { IsAntialias = true, Color = new SkiaSharp.SKColor(0, 0, 0, 70) };
            if (kind == 0) { c.DrawCircle(221, 77, 31, w); for (int k = 0; k < 2; k++) for (int y = 0; y < 130; y++) c.DrawRect(110 + k * 110 - y * .8f, 160 + k * 25 + y, y * 1.5f, 1.5f, d); } else if (kind == 1) for (int i = 0; i < 9; i++) { int h = 40 + i * 53 % 130; c.DrawRect(34 + i * 27, 150 - h / 2, 15, h, i % 2 == 0 ? w : d); } else { w.Style = SkiaSharp.SKPaintStyle.Stroke; w.StrokeWidth = 6; for (int i = 4; i > 0; i--) c.DrawCircle(150, 150, i * 30, w); }
            using var im = s.Snapshot(); using var e = im.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90); return e.ToArray();
        }
        static Play P(string sid, string app, string name, string t, string a, string al, double dur, double pos, bool on, string art, params string[] can) { var p = new Play { Sid = sid, App = app, AppName = name, T = new Track { Title = t, Artist = a, Album = al, Dur = dur, Art = art }, Pos = pos, Playing = false }; p.Playing = on; foreach (var c in can) p.Can.Add(c); return p; }
        public static void Start()
        {
            if (On) return; On = true; Kit.Set("device.name", I18n.En ? "Study PC" : "서재 PC"); Hub.Start(true); var art = Hub.Art; string a0 = art.Put(Cover(new SkiaSharp.SKColor(245, 158, 110), new SkiaSharp.SKColor(96, 66, 140), 0)), a1 = art.Put(Cover(new SkiaSharp.SKColor(46, 180, 150), new SkiaSharp.SKColor(24, 60, 120), 1)), a2 = art.Put(Cover(new SkiaSharp.SKColor(240, 120, 150), new SkiaSharp.SKColor(120, 60, 200), 2)); var all = new[] { "play", "pause", "next", "prev", "seek", "shuffle", "repeat", "like" };
            var fm = (FakeMedia)Hub.Media; var p0 = P("a", "chrome", "YouTube Music (Chrome)", "새벽 산책", "나무그늘", "느린 계절", 214, 73, true, a0, all); p0.Like = 1; p0.Shuffle = true; p0.Repeat = "all"; p0.HasQueue = true; p0.T.Yt = "aaaaaaaaaaa"; fm.List.Add(p0); Hub.DemoState(62, new[] { new OutDev { Id = "a", Name = "책상 스피커", On = true }, new OutDev { Id = "b", Name = "무선 헤드폰", Kind = "bt" } });
            var ph = new Peer { Id = "demo-phone", Name = "내 폰", Kind = "phone", Key = new byte[32] }; var tb = new Peer { Id = "demo-tab", Name = "거실 태블릿", Kind = "tablet", Key = new byte[32] }; var sp = P("s", "com.spotify.music", "Spotify", "유리 바다", "파도수집가", "여름의 끝", 187, 41, false, a1, "play", "pause", "next", "prev", "seek"); var s1 = new DevState { Vol = 45, Outs = new List<OutDev> { new OutDev { Id = "x", Name = "이어폰", Kind = "bt", On = true } } }; s1.Plays.Add(sp); Hub.Node.DemoPeer(ph, s1); Hub.Node.DemoPeer(tb, null);
            var r = new Random(4); var songs = new[] { ("새벽 산책", "나무그늘"), ("유리 바다", "파도수집가"), ("고양이 자리", "창가의 오후"), ("느린 우체통", "나무그늘"), ("반짝임", "소리공방"), ("비 갠 골목", "창가의 오후"), ("달빛 정류장", "파도수집가") }; History.Demo(Enumerable.Range(0, 64).Select(i => { var s = songs[Math.Min(6, (int)(r.NextDouble() * r.NextDouble() * 7))]; return new History.Row { At = DateTime.Now.AddMinutes(-i * 97 - 20), Dev = "x", DevName = i % 3 == 0 ? "내 폰" : "서재 PC", App = i % 4 == 0 ? "Spotify" : "YouTube Music", Title = s.Item1, Artist = s.Item2, Album = "", Dur = 200, Heard = 90 + r.Next(110) }; }).Reverse());
            var day = DateTime.Today; var line = new List<History.Row>(); void Day(string dev, double from, params int[] ix) { double at = from; foreach (int i in ix.Concat(Enumerable.Reverse(ix)).Concat(ix)) { var s = songs[i]; double h = 170 + r.Next(130); line.Add(new History.Row { At = day.AddHours(at), Dev = dev, DevName = dev == "x" ? Hub.MyName : dev == "demo-phone" ? "내 폰" : "거실 태블릿", App = dev == "demo-phone" ? "Spotify" : "YouTube Music", Title = s.Item1, Artist = s.Item2, Album = "", Dur = h + 30, Heard = h, Pos = Math.Round(h) }); at += h / 3600 + .005; } }
            double now = Math.Max(4, DateTime.Now.TimeOfDay.TotalHours), h0 = now > 10 ? 7.1 : .2, k0 = now - h0; double H(double f) => h0 + f * k0; Day("demo-phone", H(0), 1, 5, 2); Day("x", H(.14), 0, 3, 4, 6, 2); Day("demo-tab", H(.38), 6, 4); Day("x", H(.5), 5, 1, 0); Day("demo-phone", H(.7), 3, 2, 6); Day("x", H(.86), 4, 0); Today.SetDemo(line.Where(x => x.At.AddSeconds(x.Heard) < DateTime.Now).ToList());
            if (Environment.GetEnvironmentVariable("MIDIAS_DEMO") == "night") { Night.Demo(new Night.Group { Id = "demo", Until = DateTime.UtcNow.AddMinutes(24), Fade = 180, L = { new Night.Who { Id = Hub.Node.Me.Id, Name = Hub.MyName, State = "ok" }, new Night.Who { Id = "demo-phone", Name = "내 폰", State = "ok" }, new Night.Who { Id = "demo-tab", Name = "거실 태블릿", State = "off" } } }); foreach (var f in DevState.Mine) s1.Feats.Add(f); Rules.All = new List<Rule> { new Rule { Id = "a1", Out = "bt|무선 헤드폰" }, new Rule { Id = "a2", On = "unplug", Out = "bt|무선 헤드폰", Act = "give", Dev = "demo-tab", H1 = 18, H2 = 24 } }; Loud.Put(new OutDev { Name = "책상 스피커" }, false, 48); Loud.Put(new OutDev { Name = "책상 스피커" }, true, 22); Loud.Put(new OutDev { Name = "무선 헤드폰", Kind = "bt" }, false, 35); }
        }
    }
}

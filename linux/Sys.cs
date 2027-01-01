// 리눅스와 만나는 자잘한 것: 명령줄과 앱이 부딪치지 않게 · 주소를 여는 앱 · Windows 판에만 있는 것의 빈자리
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace Midias
{
    /// <summary>기기 연결점은 하나만: 앱 · serve · 명령 하나가 저마다 열면 포트가 밀리고 기기 목록을 서로 덮어씀. 파일을 잠가 두고(flock) 갑자기 꺼지면 저절로 풀림</summary>
    public static class Instance
    {
        static FileStream _f; static string F => Path.Combine(Kit.DataDir, "node.lock"); public static bool Held => _f != null;
        static bool Take() { if (_f != null) return true; try { _f = new FileStream(F, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); return true; } catch (IOException) { return false; } }
        public static bool ForCli() => Take();
        /// <summary>명령 하나가 잠깐 켜져 있는 것이면 끝나기를 기다림</summary>
        public static bool First(string what, int waitMs = 12000) { for (int i = 0; i <= waitMs / 100; i++) { if (Take()) return true; Thread.Sleep(100); } return false; }
        public static void Free() { _f?.Dispose(); _f = null; }
    }
    static class Handlers
    {
        /// <summary>그 앱이 깔려 있는지 (Flatpak · Snap 도)</summary>
        public static bool Has(string app) { if (Kit.Which(app) != null) return true; var d = (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } x ? x : "/usr/local/share:/usr/share").Split(':').Concat(new[] { Kit.DataHome, "/var/lib/flatpak/exports/share", Path.Combine(Kit.DataHome, "flatpak/exports/share"), "/var/lib/snapd/desktop" }); return d.Any(p => { try { return Directory.Exists(p + "/applications") && Directory.EnumerateFiles(p + "/applications", "*" + app + "*.desktop", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).Any(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } }); }
    }
    public static class Ui
    {
        public static string Wait(int s) => s < 60 ? I18n.F("{0}초", s) : s % 60 == 0 ? I18n.F("{0}분", s / 60) : I18n.F("{0}분 {1}초", s / 60, s % 60);
        public static string Time(double s) { if (double.IsNaN(s) || s < 0) s = 0; int t = (int)s; return t >= 3600 ? t / 3600 + ":" + (t / 60 % 60).ToString("00") + ":" + (t % 60).ToString("00") : t / 60 + ":" + (t % 60).ToString("00"); }
        public static string Jo(string w, string with, string without) => I18n.En ? w : w + (Tail(w) == 0 ? without : with);
        public static string Ro(string w) { int t = Tail(w); return I18n.En ? w : w + (t == 0 || t == 8 ? "로" : "으로"); }
        static int Tail(string w) { for (int i = (w ?? "").Length - 1; i >= 0; i--) { char c = w[i]; if (c >= 0xAC00 && c <= 0xD7A3) return (c - 0xAC00) % 28; if (c >= '0' && c <= '9') return "013678".IndexOf(c) < 0 ? 0 : c == '1' || c == '7' || c == '8' ? 8 : 1; if (char.IsLetter(c)) return "lmnLMN".IndexOf(c) >= 0 ? (c == 'l' || c == 'L' ? 8 : 1) : 0; } return 0; }
        public static string KindName(string kind) => kind == "phone" ? "폰" : kind == "tablet" ? "태블릿" : kind == "web" ? "브라우저" : "PC";
    }
    public static class LyricView
    {
        /// <summary>소리를 실제로 내는 쪽: 다른 기기의 MusiConnect 에 참여 중이면 이 PC</summary>
        public static Dev Ear(Dev d) => Hub.Guest != null && !Hub.Guest.Own && d.Id == Hub.Guest.Host.Id ? Hub.Find("this") : d;
        public static int OutMs(Dev d) { var e = Ear(d); double f = e.Me ? (Hub.Guest != null && !Hub.Guest.Own ? Hub.Guest.OffsetMs : Hub.Jam?.Speaker != null ? Hub.Jam.Me.OffsetMs : 0) : 0; return f != 0 ? 0 : LyricSync.Out(e.Id, e.Kind, e.S.Out); }
        public static string Say(int ms) => ms == 0 ? I18n.T("그대로") : I18n.F(ms > 0 ? "{0}초 늦게" : "{0}초 빠르게", (Math.Abs(ms) / 1000.0).ToString("0.0#"));
        public static double Pos(Dev d, Play p) => Math.Max(0, p.Now - (OutMs(d) + LyricSync.Song(p.T)) / 1000.0 * p.Rate);
    }
}
namespace NowKit
{
    // 포트 알림(NowKit/PORTS.md)은 Windows 앱끼리의 약속: 리눅스 판에는 아직 읽는 앱이 없음
    public sealed class PortInfo { public int Port; public string Proto = "tcp", Purpose, PurposeEn, WebPath, WebTitle; } public sealed class PortApp { public string Id, Name, Version; public List<PortInfo> Ports = new(); }
    public static class PortFile { public static void UseFolder(string f) { } public static void Write(PortApp a) { } public static void Remove(string id) { } }
}

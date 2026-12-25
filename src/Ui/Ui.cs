using System;
using NowKit;

namespace Midias
{
    /// <summary>화면에서 같이 쓰는 작은 것들</summary>
    public static partial class Ui
    {
        /// <summary>받침에 맞는 조사를 붙임 (영어 화면에서는 이름만): Jo("이어폰","을","를") → 이어폰을 · Ro("서울") → 서울로</summary>
        public static string Jo(string w, string with, string without) => I18n.En ? w : w + (Tail(w) == 0 ? without : with);
        public static string Ro(string w) { int t = Tail(w); return I18n.En ? w : w + (t == 0 || t == 8 ? "로" : "으로"); }
        static int Tail(string w) { for (int i = (w ?? "").Length - 1; i >= 0; i--) { char c = w[i]; if (c >= 0xAC00 && c <= 0xD7A3) return (c - 0xAC00) % 28; if (c >= '0' && c <= '9') return "013678".IndexOf(c) < 0 ? 0 : c == '1' || c == '7' || c == '8' ? 8 : 1; if (char.IsLetter(c)) return "lmnLMN".IndexOf(c) >= 0 ? (c == 'l' || c == 'L' ? 8 : 1) : 0; } return 0; }
        public static string Wait(int s) => s < 60 ? I18n.F("{0}초", s) : s % 60 == 0 ? I18n.F("{0}분", s / 60) : I18n.F("{0}분 {1}초", s / 60, s % 60);
        public static string Time(double s) { if (double.IsNaN(s) || s < 0) s = 0; int t = (int)s; return t >= 3600 ? t / 3600 + ":" + (t / 60 % 60).ToString("00") + ":" + (t % 60).ToString("00") : t / 60 + ":" + (t % 60).ToString("00"); }
    }
}

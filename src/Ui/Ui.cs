using System;
using NowKit;

namespace Midias
{
    /// <summary>화면에서 같이 쓰는 작은 것들</summary>
    public static partial class Ui
    {
        public static string Wait(int s) => s < 60 ? I18n.F("{0}초", s) : s % 60 == 0 ? I18n.F("{0}분", s / 60) : I18n.F("{0}분 {1}초", s / 60, s % 60);
        public static string Time(double s) { if (double.IsNaN(s) || s < 0) s = 0; int t = (int)s; return t >= 3600 ? t / 3600 + ":" + (t / 60 % 60).ToString("00") + ":" + (t % 60).ToString("00") : t / 60 + ":" + (t % 60).ToString("00"); }
    }
}

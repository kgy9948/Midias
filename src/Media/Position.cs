// 앱이 가끔만 알려 주는 재생 위치를 이 PC 의 시계로 이어 감.
// Windows 미디어 세션은 (위치, 그 위치를 적은 시각)을 앱이 고칠 때만 바꾸고 재생 · 멈춤은 따로 알리므로, 적힌 값에 지난 시간을 그냥 더하면
//   멈춰 있던 시간까지 더하거나(다시 재생한 뒤 가사가 앞서감) · 멈추는 순간 옛 위치로 돌아가거나 · 새 곡에 앞 곡의 위치를 붙이게 됨.
// 그래서 새로 적힌 값만 믿고, 그 사이에는 재생한 시간만큼만 스스로 더함.
using System;

namespace Midias
{
    public sealed class PosTrack
    {
        string _key; double _raw, _dur, _pos, _rate = 1, _told = 1; long _stamp, _at, _jumpAt = long.MinValue / 2; bool _any, _playing;
        bool _wait; double _wasPos, _waitDur; long _waitEnd;      // 곡 이름만 먼저 바뀌어 새 위치를 기다리는 중 (안 오면 되돌림)
        int _whole;                                                // 초 단위로만 알려 주는 앱: 몇 번 이어졌는지
        double _vPos, _v; long _vStamp;                            // 앱이 말해 주지 않는 재생 속도
        public double Rate => _rate; public bool Coarse => _whole >= 3;
        public double At(long now) => Math.Max(0, _pos + (_playing ? Math.Max(0, now - _at) / 1e9 * _rate : 0));
        void Set(double pos, long at) { _pos = pos; _at = at; }

        /// <summary>key 곡 · pos 적힌 위치(초) · stamp 적힌 시각(0 = 적힌 적 없음) · age 그 뒤 지난 초 · rate 앱이 말한 속도 · now 지금 · ev 재생/멈춤/곡이 바뀐 때 (0 = 바뀐 것 없음)</summary>
        public double Feed(string key, double pos, long stamp, double age, double dur, bool playing, double rate, long now, long ev = 0)
        {
            if (!(rate > 0) || rate > 8) rate = 1; if (stamp == 0 || double.IsNaN(age) || age < 0 || age > 86400) age = 0; if (ev <= 0 || ev > now) ev = now;
            bool fresh = !_any || stamp != _stamp || Math.Abs(pos - _raw) > 1e-6, turned = _any && playing != _playing; long wrote = now - (long)(age * 1e9);
            if (rate != _told || !_any) { if (_any && !fresh) Set(At(ev), ev); _told = _rate = rate; _vStamp = 0; _v = 0; }
            if (!_any) { _any = true; _key = key; _playing = playing; Take(); Set(pos + (playing ? age * _rate : 0), now); return At(now); }

            double was = At(ev); bool other = key != _key, longer = Math.Abs(dur - _dur) > 1; if (longer) _jumpAt = now;
            double told = pos + (playing ? (turned ? Math.Min(age, ev < now ? (now - ev) / 1e9 : age) : age) * _rate : _playing && wrote < ev ? (ev - wrote) / 1e9 * _rate : 0);
            _playing = playing;
            if (other)
            {
                _key = key; _vStamp = 0; bool mine = fresh ? longer || told < 3 || Math.Abs(told - (was + (playing ? (now - ev) / 1e9 * _rate : 0))) > 1 : now - _jumpAt < 3_000_000_000L;
                if (mine) { _wait = false; if (fresh) Set(told, now); else Set(was, ev); }
                else { _wait = true; _wasPos = was; _waitDur = dur; _waitEnd = ev + 4_000_000_000L; Set(0, ev); }   // 앞 곡의 위치일 뿐이므로 처음부터 셈
                Take(); return At(now);
            }
            if (fresh)
            {
                double mineNow = was + (playing ? (now - ev) / 1e9 * _rate : 0), d = told - mineNow; Speed(); if (pos > 0) _whole = Math.Abs(pos - Math.Round(pos)) < 0.002 ? _whole + 1 : 0;
                // 초 단위로 버림한 위치는 늘 조금 뒤처짐 → 가장 앞선 것을 따름
                if (_wait || !Coarse || d > 0 || d < -1.05) Set(told, now); else Set(mineNow, now);
                if (Math.Abs(d) > 1) _jumpAt = now; _wait = false; Take(); return At(now);
            }
            if (turned) Set(was, ev);
            if (_wait && now > _waitEnd) { _wait = false; if (_waitDur > 0 && Math.Abs(dur - _waitDur) <= 1 && _wasPos < dur - 3) Set(_wasPos + At(now), now); }   // 곡은 그대로이고 이름만 고쳐 적은 것
            Take(); return At(now);

            void Take() { _raw = pos; _stamp = stamp; _dur = dur; }
            void Speed()
            {
                // 1 이라고(또는 아무 말도) 했는데 적힌 위치가 계속 다른 빠르기로 가면 그 빠르기로 셈. 두 번 이어서 같을 때만
                if (!playing || turned || Coarse || stamp == 0) { _vStamp = 0; _v = 0; return; } if (_told != 1) return;
                if (_vStamp != 0) { double s = (stamp - _vStamp) / 1e7; if (s < 1.5) return; double v = (pos - _vPos) / s; if (v > 0.2 && v < 4 && Math.Abs(v - _v) < 0.02) _rate = Math.Abs(v - 1) < 0.03 ? 1 : Math.Round(v * 20) / 20; _v = v; }
                _vStamp = stamp; _vPos = pos;
            }
        }
        /// <summary>Midias 가 직접 옮긴 자리</summary>
        public void Seek(double pos, long now) { _wait = false; _vStamp = 0; Set(Math.Max(0, pos), now); }
    }
}

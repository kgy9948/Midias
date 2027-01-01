// 이 PC 의 음악 파일 읽기: 푸는 일은 Windows 에 들어 있는 Media Foundation (mp3 · m4a/aac · flac · wav · wma, 코덱이 있으면 opus · ogg)
// 어떤 파일이든 48 kHz 스테레오 float 로 돌려줌
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NowKit;

namespace Midias.Audio
{
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void GetItem(ref Guid k, IntPtr v); void GetItemType(ref Guid k, out int t); void CompareItem(ref Guid k, IntPtr v, out bool r); void Compare(IntPtr a, int t, out bool r);
        [PreserveSig] int GetUINT32(ref Guid k, out int v); [PreserveSig] int GetUINT64(ref Guid k, out long v); void GetDouble(ref Guid k, out double v); [PreserveSig] int GetGUID(ref Guid k, out Guid v);
        void GetStringLength(ref Guid k, out int n); void GetString(ref Guid k, IntPtr s, int n, IntPtr l); void GetAllocatedString(ref Guid k, IntPtr s, out int n);
        void GetBlobSize(ref Guid k, out int n); void GetBlob(ref Guid k, IntPtr b, int n, IntPtr l); void GetAllocatedBlob(ref Guid k, IntPtr b, out int n); void GetUnknown(ref Guid k, ref Guid i, out IntPtr o);
        void SetItem(ref Guid k, IntPtr v); void DeleteItem(ref Guid k); void DeleteAllItems();
        void SetUINT32(ref Guid k, int v); void SetUINT64(ref Guid k, long v); void SetDouble(ref Guid k, double v); void SetGUID(ref Guid k, ref Guid v);
        void SetString(ref Guid k, [MarshalAs(UnmanagedType.LPWStr)] string v); void SetBlob(ref Guid k, IntPtr b, int n); void SetUnknown(ref Guid k, IntPtr o);
        void LockStore(); void UnlockStore(); void GetCount(out int n); void GetItemByIndex(int i, out Guid k, IntPtr v); void CopyAllItems(IMFAttributes d);
    }
    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        [PreserveSig] int GetStreamSelection(int i, out bool on); [PreserveSig] int SetStreamSelection(int i, [MarshalAs(UnmanagedType.Bool)] bool on);
        [PreserveSig] int GetNativeMediaType(int i, int n, out IMFAttributes t); [PreserveSig] int GetCurrentMediaType(int i, out IMFAttributes t); [PreserveSig] int SetCurrentMediaType(int i, IntPtr r, [MarshalAs(UnmanagedType.Interface)] IMFAttributes t);
        [PreserveSig] int SetCurrentPosition(ref Guid fmt, ref PropVariant pos);
        [PreserveSig] int ReadSample(int i, int fl, out int ai, out int sf, out long ts, out IMFSample s);
        [PreserveSig] int Flush(int i); [PreserveSig] int GetServiceForStream(int i, ref Guid s, ref Guid r, out IntPtr o); [PreserveSig] int GetPresentationAttribute(int i, ref Guid k, out PropVariant v);
    }
    // IMFSample 은 IMFAttributes(30개)를 물려받음 → 앞자리를 비워 두고 필요한 것만
    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void a01(); void a02(); void a03(); void a04(); void a05(); void a06(); void a07(); void a08(); void a09(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15();
        void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
        void GetSampleFlags(out int f); void SetSampleFlags(int f); void GetSampleTime(out long t); void SetSampleTime(long t); void GetSampleDuration(out long t); void SetSampleDuration(long t);
        void GetBufferCount(out int n); void GetBufferByIndex(int i, out IMFMediaBuffer b); [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer b);
    }
    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer { [PreserveSig] int Lock(out IntPtr p, out int max, out int len); [PreserveSig] int Unlock(); }

    public sealed class AudioFile : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(int ver, int flags);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IMFAttributes t);
        [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr attr, out IMFSourceReader r);
        [DllImport("mfplat.dll")] static extern int MFCreateMFByteStreamOnStream(System.Runtime.InteropServices.ComTypes.IStream s, out IntPtr bs); [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromByteStream(IntPtr bs, IntPtr attr, out IMFSourceReader r);
        static Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), AudioT = new Guid("73647561-0000-0010-8000-00AA00389B71"), FloatT = new Guid("00000003-0000-0010-8000-00AA00389B71"),
            RateK = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), ChK = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), DurK = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
        const int First = unchecked((int)0xFFFFFFFD), All = unchecked((int)0xFFFFFFFE), Src = unchecked((int)0xFFFFFFFF);
        static bool _up;
        public static readonly string[] Exts = { ".mp3", ".m4a", ".aac", ".flac", ".wav", ".wma", ".opus", ".ogg", ".mka", ".mp4" };
        IMFSourceReader _r; public int Rate, Ch; public double Dur; public bool Eof; Resample48 _rs; readonly List<float> _q = new List<float>(); int _qi; float[] _tmp = new float[0];

        public AudioFile(string path)
        {
            if (!_up) { Com.Check(MFStartup(0x20070, 1)); _up = true; } _path = path; _ext = Path.GetExtension(path).ToLowerInvariant();
            try { Com.Check(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out _r)); Ready(); if (_r.GetPresentationAttribute(Src, ref DurK, out var d) >= 0) Dur = (long)d.p / 1e7; if (_ext == ".mp3" && FrameMap.Untold(path)) { Map(); if (_map != null) Dur = _map.Dur; } }
            catch { Dispose(); throw; }                                                                                          // 열다 만 파일을 붙잡고 있지 않게
        }
        void Ready()
        {
            _r.SetStreamSelection(All, false); Com.Check(_r.SetStreamSelection(First, true));
            Com.Check(MFCreateMediaType(out var t)); try { t.SetGUID(ref Major, ref AudioT); t.SetGUID(ref Sub, ref FloatT); Com.Check(_r.SetCurrentMediaType(First, IntPtr.Zero, t)); } finally { Com.Free(t); } Format();
        }
        // 정확한 자리 찾기 (Seekable.cs). 처음 자리를 옮길 때 한 번만 살펴봄
        readonly string _path, _ext; bool _looked; FrameMap _map; double[] _starts; double _base, _true = -1; Spliced _in;      // _starts: 넣은 자리표의 초 (그 자리를 부를 때만 정확함) · _true: 다음에 올 첫 소리의 진짜 자리
        void Map() { _looked = true; try { _map = FrameMap.Mp3(_path); } catch (Exception ex) { Kit.Log("자리표 만들기 실패: " + ex.Message); } }
        void Reopen(byte[] head, long from)
        {
            var s = new Spliced(_path, head, from); IntPtr bs = IntPtr.Zero; IMFSourceReader r = null;
            try { Com.Check(MFCreateMFByteStreamOnStream(s, out bs)); Com.Check(MFCreateSourceReaderFromByteStream(bs, IntPtr.Zero, out r)); } catch { s.Dispose(); throw; } finally { if (bs != IntPtr.Zero) Marshal.Release(bs); }
            Com.Free(_r); _in?.Dispose(); _r = r; _in = s; Ready();
        }
        void Format()
        {
            Com.Check(_r.GetCurrentMediaType(First, out var t)); try { Com.Check(t.GetUINT32(ref RateK, out Rate)); Com.Check(t.GetUINT32(ref ChK, out Ch)); } finally { Com.Free(t); } if (Rate < 1000 || Rate > 1_536_000 || Ch < 1 || Ch > 64) throw new InvalidDataException("rate");      // 말이 안 되는 머리글이 메모리를 다 쓰거나 끝없이 돌지 않게
            _rs = Rate == 48000 ? null : new Resample48(Rate);
        }
        public void Seek(double sec)
        {
            sec = Math.Max(0, sec); bool set = false;
            try
            {
                if (!_looked && _ext == ".flac") { _looked = true; if (FrameMap.Flac(_path, out var h, out long from, out _starts)) { Reopen(h, from); Com.Check(_r.ReadSample(First, 0, out _, out _, out _, out var s0)); Com.Free(s0); } }      // 한 번 읽은 뒤에야 자리표를 씀
                else if (!_looked && _ext == ".mp3") Map();
                if (_map != null) { long k = Math.Max(0, Math.Min(_map.Off.Length - 1, (long)(sec * _map.Rate / _map.Samples) - 12)); _base = 0; Reopen(new byte[0], _map.Off[k]); _base = k * (double)_map.Samples / _map.Rate; set = true; }      // 앞 프레임에 걸친 소리가 있어 조금 앞에서부터
            }
            catch (Exception ex) { Kit.Log("정확한 자리 찾기를 쓰지 못함: " + ex.Message); if (_r == null) throw; }
            if (!set) { double to = sec; _base = 0; _true = -1; if (_starts != null) { int k = Array.BinarySearch(_starts, sec); _true = to = _starts[Math.Max(0, k < 0 ? ~k - 1 : k)]; } var g = Guid.Empty; var v = new PropVariant { vt = 20, p = (IntPtr)(long)Math.Ceiling(to * 1e7) }; _r.SetCurrentPosition(ref g, ref v); }
            _q.Clear(); _qi = 0; _rs?.Reset(); Eof = false; _skipTo = sec;
        }
        double _skipTo = -1;
        bool Fill()
        {
            if (Eof) return false;
            Com.Check(_r.ReadSample(First, 0, out _, out int fl, out long ts, out var s));
            if ((fl & 0x20) != 0) Format(); if ((fl & 3) != 0) Eof = true;                                               // 형식 바뀜 · 끝(또는 오류)
            if (s == null) return !Eof; if (_true >= 0) { _base = _true - ts / 1e7; _true = -1; }      // Windows 가 적어 준 시각은 자리표의 간격만큼 틀림
            IMFMediaBuffer b = null;
            try
            {
                Com.Check(s.ConvertToContiguousBuffer(out b)); Com.Check(b.Lock(out IntPtr p, out _, out int len));
                int n = len / 4; if (_tmp.Length < n) _tmp = new float[n]; Marshal.Copy(p, _tmp, 0, n); b.Unlock();
                int fr = n / Ch, i0 = 0; if (_skipTo >= 0) { i0 = (int)Math.Max(0, Math.Min(fr, (_skipTo - _base - ts / 1e7) * Rate)); if (i0 < fr) _skipTo = -1; }   // 앞 열쇠 지점부터 온 만큼 버려 정확한 자리에서 시작
                for (int i = i0; i < fr; i++)
                {
                    float l, r; int o = i * Ch; if (Ch == 1) l = r = _tmp[o]; else { l = _tmp[o]; r = _tmp[o + 1]; if (Ch >= 6) { float c = _tmp[o + 2] * .707f, sl = _tmp[o + 4] * .5f, sr = _tmp[o + 5] * .5f; l = (l + c + sl) * .6f; r = (r + c + sr) * .6f; } }
                    if (_rs == null) { _q.Add(l); _q.Add(r); } else _rs.Push(l, r, _q);
                }
            }
            finally { Com.Free(b, s); }
            return true;
        }
        /// <summary>48 kHz 스테레오로 최대 n 샘플. 끝나면 적게 돌려줌</summary>
        public int Read(float[] dst, int off, int n)
        {
            while ((_q.Count - _qi) / 2 < n && Fill()) { }
            int k = Math.Min(n, (_q.Count - _qi) / 2); _q.CopyTo(_qi, dst, off * 2, k * 2); _qi += k * 2;
            if (_qi > 96000) { _q.RemoveRange(0, _qi); _qi = 0; }
            return k;
        }
        public void Dispose() { Com.Free(_r); _r = null; _in?.Dispose(); _in = null; }
    }

    /// <summary>아무 샘플률 → 48 kHz (창 씌운 sinc)</summary>
    public sealed class Resample48
    {
        const int Ph = 256; readonly int _taps; readonly float[] _k; readonly double _step; readonly float[] _l, _r; readonly int _mask; long _n; double _pos;
        public Resample48(int rate)
        {
            _step = rate / 48000.0; double sc = Math.Max(1, _step), cut = 0.95 / sc; int half = (int)Math.Ceiling(16 * sc); _taps = half * 2;
            _k = new float[(Ph + 1) * _taps];
            for (int p = 0; p <= Ph; p++)
            {
                double sum = 0; for (int t = 0; t < _taps; t++) { double x = t - (half - 1) - p / (double)Ph, w = x / half, v = Math.Abs(w) >= 1 ? 0 : (0.42 + 0.5 * Math.Cos(Math.PI * w) + 0.08 * Math.Cos(2 * Math.PI * w)) * (Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x)); _k[p * _taps + t] = (float)v; sum += v; }
                for (int t = 0; t < _taps; t++) _k[p * _taps + t] = (float)(_k[p * _taps + t] / sum);
            }
            int c = 1; while (c < _taps * 2) c *= 2; _mask = c - 1; _l = new float[c]; _r = new float[c];
        }
        public void Reset() { _n = 0; _pos = 0; Array.Clear(_l, 0, _l.Length); Array.Clear(_r, 0, _r.Length); }
        public void Push(float l, float r, List<float> o)
        {
            _l[_n & _mask] = l; _r[_n & _mask] = r; _n++; int half = _taps / 2;
            while (true)
            {
                long b = (long)Math.Floor(_pos); if (b + half >= _n) return;
                double f = (_pos - b) * Ph; int p = (int)f; float fr = (float)(f - p); int a = p * _taps; float x = 0, y = 0;
                for (int t = 0; t < _taps; t++) { long i = b + t - (half - 1); if (i < 0) continue; float k = _k[a + t] + (_k[a + _taps + t] - _k[a + t]) * fr; x += _l[i & _mask] * k; y += _r[i & _mask] * k; }
                o.Add(x); o.Add(y); _pos += _step;
            }
        }
    }

    /// <summary>파일의 제목 · 가수 · 앨범 · 그림 (Windows 가 읽어 주는 태그)</summary>
    public static class Tags
    {
        static string Cut(string s) => s.Length > 300 ? s.Substring(0, 300) : s;
        public static Track Read(string path, out byte[] art, bool cover = true)
        {
            art = null; var t = new Track { Title = Path.GetFileNameWithoutExtension(path) };
            try
            {
                var f = Await(Windows.Storage.StorageFile.GetFileFromPathAsync(Path.GetFullPath(path))); var m = Await(f.Properties.GetMusicPropertiesAsync());
                if (!string.IsNullOrWhiteSpace(m.Title)) t.Title = Cut(m.Title); t.Artist = Cut(!string.IsNullOrWhiteSpace(m.Artist) ? m.Artist : m.AlbumArtist ?? ""); t.Album = Cut(m.Album ?? ""); t.Dur = m.Duration.TotalSeconds; if (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) Old(path, t);
                if (cover) using (var th = Await(f.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.MusicView, 300)))
                    if (th != null && th.Type == Windows.Storage.FileProperties.ThumbnailType.Image) using (var s = WindowsRuntimeStreamExtensions(th)) { var ms = new MemoryStream(); s.CopyTo(ms); art = ms.ToArray(); }
            }
            catch (Exception ex) { Kit.Log("태그 읽기 실패: " + ex.GetType().Name); }
            return t;
        }
        /// <summary>글자표를 적지 않은 옛 mp3 태그: Windows 는 이 PC 의 글자표로만 읽어 일본어 · 서유럽 글자가 깨짐 → 바이트를 보고 다시 고름</summary>
        static void Old(string path, Track t)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var h = new byte[10]; if (f.Read(h, 0, 10) < 10 || h[0] != 'I' || h[1] != 'D' || h[2] != '3' || h[3] < 2 || h[3] > 4) return; int v = h[3], n = Math.Min(1 << 20, (h[6] & 127) << 21 | (h[7] & 127) << 14 | (h[8] & 127) << 7 | h[9] & 127); var b = new byte[n]; n = f.Read(b, 0, n); int p = 0, w = v == 2 ? 6 : 10;
                while (p + w < n && b[p] != 0)
                {
                    string id = System.Text.Encoding.ASCII.GetString(b, p, v == 2 ? 3 : 4); int z = v == 2 ? b[p + 3] << 16 | b[p + 4] << 8 | b[p + 5] : v == 3 ? b[p + 4] << 24 | b[p + 5] << 16 | b[p + 6] << 8 | b[p + 7] : (b[p + 4] & 127) << 21 | (b[p + 5] & 127) << 14 | (b[p + 6] & 127) << 7 | b[p + 7] & 127; p += w; if (z <= 0 || z > n - p) return;
                    if (z > 1 && z < 2000 && b[p] == 0) { int e = Array.IndexOf(b, (byte)0, p + 1, z - 1); var x = new byte[(e < 0 ? p + z : e) - p - 1]; Buffer.BlockCopy(b, p + 1, x, 0, x.Length); if (x.Any(c => c >= 0x80)) { string s = OldText.Decode(x).Trim(); if (s != "") { if (id == "TIT2" || id == "TT2") t.Title = s; else if (id == "TPE1" || id == "TP1") t.Artist = s; else if (id == "TALB" || id == "TAL") t.Album = s; } } }
                    p += z;
                }
            }
        }
        static Stream WindowsRuntimeStreamExtensions(Windows.Storage.Streams.IRandomAccessStream s) => System.IO.WindowsRuntimeStreamExtensions.AsStreamForRead(s.GetInputStreamAt(0));
        /// <summary>답하지 않는 앱 · 드라이브 하나 때문에 끝없이 멈춰 있지 않게</summary>
        internal static T Await<T>(Windows.Foundation.IAsyncOperation<T> op, int ms = 15000) => Await(System.WindowsRuntimeSystemExtensions.AsTask(op), ms);
        internal static T Await<T>(System.Threading.Tasks.Task<T> t, int ms) { if (System.Threading.Tasks.Task.WaitAny(new System.Threading.Tasks.Task[] { t }, ms) < 0) throw new TimeoutException(); return t.GetAwaiter().GetResult(); }
    }
}

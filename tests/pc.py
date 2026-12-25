"""두 대의 Midias(PC)를 127.0.0.1 에서 따로 켜서 시험하는 도우미. 스피커로 소리를 내지 않고(가상 장치 → 파일), 사용자의 진짜 재생은 읽지 않음(가짜 재생).
   MIDIAS_APP = 빌드 폴더, MIDIAS_WORK = 시험 폴더"""
import json, os, random, re, shutil, socket, subprocess, time, sys
import numpy as np
APP = os.environ.get('MIDIAS_APP'); WORK = os.environ.get('MIDIAS_WORK')
NOWIN = 0x08000000
# 시험에 적힌 47xxx 는 이름표일 뿐이고, 실제로는 이번에 비어 있는 자리로 옮겨 씀 → 설치해서 쓰는 Midias(47640 · 47641 …)나 함께 도는 다른 시험과 부딪치지 않음
def _free(n):
    for k in (socket.SOCK_STREAM, socket.SOCK_DGRAM):
        with socket.socket(socket.AF_INET, k) as x:
            x.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
            try: x.bind(('127.0.0.1', n))
            except OSError: return False
    return True
def _base():
    for _ in range(200):
        b = random.randrange(21000, 44000, 500)
        if all(_free(b + i) for i in range(0, 500, 1)): return b
    raise SystemExit('no free ports')
BASE = _base()
def at(n): return BASE + n - 47500 if 47500 <= n < 48000 else n
def _arg(a): return re.sub(r'(?<=127\.0\.0\.1:)47[5-9]\d\d\b', lambda m: str(at(int(m[0]))), str(a))
def media(title, artist, dur=200, pos=30, play=True, yt=None, app='chrome', sid='s1'):
    t = {'title': title, 'artist': artist, 'album': '앨범', 'dur': dur}
    if yt: t['yt'] = yt
    return {'sid': sid, 'app': app, 'name': app, 'tr': t, 'pos': pos, 'play': play}
class Pc:
    def __init__(s, name, port, med=(), clock='0:0', dac='0:20', net='', hi=(), fresh=True, extra=None):
        port = at(port); hi = [at(x) for x in hi]; s.name, s.port, s.dir = name, port, os.path.join(WORK, name)
        if fresh: shutil.rmtree(s.dir, ignore_errors=True); shutil.copytree(APP, s.dir); open(os.path.join(s.dir, 'portable.txt'), 'w').close()
        s.sink = os.path.join(s.dir, 'sink'); s.exe = os.path.join(s.dir, 'Midias.exe')
        s.env = dict(os.environ, MIDIAS_TEST='1', MIDIAS_TEST_PORT=str(port), MIDIAS_TEST_DISC=str(port + 1), MIDIAS_TEST_HI=','.join(map(str, hi)), MIDIAS_TEST_NAME=name, MIDIAS_TEST_MEDIA=json.dumps(list(med)), MIDIAS_TEST_SINK=s.sink, MIDIAS_TEST_DAC=dac, MIDIAS_TEST_CLOCK=clock, MIDIAS_TEST_NET=net, **(extra or {}))
        s.p = None
    def start(s):
        s.p = subprocess.Popen([s.exe, 'serve'], env=s.env, cwd=s.dir, creationflags=NOWIN, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(60):
            if s('status').get('ok'): return s
            time.sleep(.2)
        raise SystemExit(s.name + ' did not start: ' + s.log())
    def __call__(s, *a, t=200):
        r = subprocess.run([s.exe, *map(_arg, a), '--json'], env=s.env, cwd=s.dir, creationflags=NOWIN, capture_output=True, timeout=t)
        try: return json.loads(r.stdout.decode('utf8'))
        except Exception: return {'ok': False, 'error': 'cli', 'out': (r.stdout + r.stderr).decode('utf8', 'replace')}
    def dev(s, name): return next((d for d in s('status').get('devices', []) if d['name'] == name), None)
    def play(s, name=None):
        d = s.dev(name or s.name); return (d.get('state') or {}).get('plays', [None])[0] if d and d.get('state') and d['state']['plays'] else None
    def log(s):
        try: return open(os.path.join(s.dir, 'data', 'log.txt'), encoding='utf-8-sig').read()
        except OSError: return ''
    def stop(s):
        if s.p and s.p.poll() is None:
            s('quit')
            try: s.p.wait(8)
            except subprocess.TimeoutExpired: s.p.kill()      # 이 시험이 켠 것만
        s.p = None
def wait(f, t=15, every=.25):
    e = time.time() + t
    while time.time() < e:
        r = f()
        if r: return r
        time.sleep(every)
    return None
OK = [0, 0]
def check(c, what):
    OK[0 if c else 1] += 1; print(('  ok   ' if c else '  FAIL ') + what, flush=True); return bool(c)
def done(): print(f'{OK[0]} passed, {OK[1]} failed'); sys.exit(1 if OK[1] else 0)

# ── 녹음 견주기: 두 가상 장치가 '진짜 시각' 에 무엇을 냈는지로 어긋남을 잼 ──
def load(sink):
    a = np.fromfile(os.path.join(sink, 'out.f32'), dtype='<f4'); a = a[:len(a) // 2 * 2].reshape(-1, 2)[:, 0]
    r = np.genfromtxt(os.path.join(sink, 'out.csv'), delimiter=',', dtype=np.int64, invalid_raise=False)[:-1]; r = r[r[:, 0] < len(a)]
    return a, r[0, 0], float(r[0, 1]), 1e9 / 48000, r[:, 0].astype(float), r[:, 1].astype(float)      # 적힌 시각을 그대로 이어서 씀 (중간에 지연이 바뀌어도 맞게)
def grid(rec, start, n):
    a = rec[0]; t = start + np.arange(n) * 1e9 / 48000; x = np.interp(t, rec[5], rec[4], left=-1, right=-1); i = np.floor(x).astype(np.int64); f = x - i; ok = (i >= 0) & (i + 1 < len(a)); o = np.zeros(n); o[ok] = a[i[ok]] * (1 - f[ok]) + a[i[ok] + 1] * f[ok]; return o
def offsets(sa, sb, win=.5, maxms=60, last=None):
    """b 가 a 보다 늦은 만큼(ms)을 win 초마다. 소리가 없는 구간은 건너뜀"""
    A, B = load(sa), load(sb); s = max(A[2], B[2]) + 1e8; e = min(A[5][-1], B[5][-1]) - 1e8
    if last: s = max(s, e - last * 1e9)
    n = int(win * 48000); m = int(maxms * 48); r = []
    while s + win * 1e9 < e:
        x = grid(A, s, n); y = grid(B, s, n); s += win * 1e9
        if x.std() < .01 or y.std() < .01: continue
        N = 1 << (2 * n - 1).bit_length(); c = np.fft.irfft(np.fft.rfft(y, N) * np.conj(np.fft.rfft(x, N)), N); c = np.concatenate([c[-m:], c[:m + 1]]); k = int(np.argmax(c)); q = c[k] / (n * x.std() * y.std())
        f = 0
        if 0 < k < len(c) - 1: d = c[k - 1] - 2 * c[k] + c[k + 1]; f = .5 * (c[k - 1] - c[k + 1]) / d if d else 0
        r.append(((k + f - m) / 48, q))
    return np.array(r)

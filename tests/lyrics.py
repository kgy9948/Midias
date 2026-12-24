"""가사 창에 보인 줄과 진짜 위치를 견줌. 앱이 Windows 에 알리는 순서를 흉내 낸 가짜 재생 → 진짜 창(보이지 않는 데스크톱) → 줄이 그려진 때.
   python tests/lyrics.py [이름,…]    소리 없음, 사용자의 재생은 읽지 않음"""
import os, sys, time, json, random; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from pc import *
STEP = .5; clk = lambda: time.perf_counter_ns() / 1e9
class Truth:
    """진짜 재생: (때, 곡, 그때 위치, 빠르기)"""
    def __init__(s): s.e = []
    def at(s, t, song, pos, v): s.e.append((t, song, pos, v)); return s
    def __call__(s, t):
        c = [x for x in s.e if x[0] <= t]
        if not c: return None
        t0, k, p, v = c[-1]; return k, p + (t - t0) * v
def cases():
    r = random.Random(4); C = {}
    def case(n, raw, truth, end, **o): C[n] = (raw, truth, end, o)
    A = dict(at=-1, title='가나다', dur=120, pos=9., play=True)
    case('steady', [A], Truth().at(0, '가나다', 10, 1), 12)
    case('resume-silent', [A, dict(at=4, play=False), dict(at=10, play=True)], Truth().at(0, '가나다', 10, 1).at(4, '가나다', 14, 0).at(10, '가나다', 14, 1), 18)
    case('resume-late', [A, dict(at=4, play=False, pos=14.), dict(at=10, play=True), dict(at=13, pos=17.)], Truth().at(0, '가나다', 10, 1).at(4, '가나다', 14, 0).at(10, '가나다', 14, 1), 18)
    case('seek', [A, dict(at=4, pos=60.), dict(at=9, pos=20.)], Truth().at(0, '가나다', 10, 1).at(4, '가나다', 60, 1).at(9, '가나다', 20, 1), 14)
    case('next-title-first', [A, dict(at=4, title='라마바'), dict(at=6, pos=2., dur=100)], Truth().at(0, '가나다', 10, 1).at(4, '라마바', 0, 1), 11)
    case('next-time-first', [A, dict(at=4, pos=0., dur=100), dict(at=4.4, title='라마바')], Truth().at(0, '가나다', 10, 1).at(4, '라마바', 0, 1), 11)
    case('whole-seconds', [dict(A, pos=9.)] + [dict(at=i + r.random() * .9, pos=None) for i in range(1, 18)], Truth().at(0, '가나다', 10, 1), 18)
    for x in C['whole-seconds'][0][1:]: x['pos'] = float(int(10 + x['at']))
    case('speed-untold', [dict(A, pos=8.75)] + [dict(at=i * 3., pos=10 + i * 3 * 1.25) for i in range(1, 7)], Truth().at(0, '가나다', 10, 1.25), 20)
    case('speed-told', [dict(A, pos=8.5, rate=1.5)], Truth().at(0, '가나다', 10, 1.5), 12)
    case('musiconnect', [A], Truth().at(0, '가나다', 9.5, 1), 14, jam=True)
    case('other-pc', [A, dict(at=5, play=False), dict(at=8, play=True)], Truth().at(0, '가나다', 10, 1).at(5, '가나다', 15, 0).at(8, '가나다', 15, 1), 14, far=True)
    return C
def lrc(d):
    os.makedirs(os.path.join(d, 'data', 'lyrics'), exist_ok=True)
    for t in ('가나다', '라마바'): open(os.path.join(d, 'data', 'lyrics', t + '.lrc'), 'w', encoding='utf8').write('\n'.join('[%02d:%05.2f]%s %.1f' % (i * STEP // 60, i * STEP % 60, t, i * STEP) for i in range(240)))
def start(n, i, c):
    raw, truth, end, o = c; port = 47700 + i * 20; log = os.path.join(WORK, 'lyr-' + n + '.log'); open(log, 'w').close(); go = os.path.join(WORK, 'lyr-' + n + '.go')
    if os.path.exists(go): os.remove(go)
    med = [dict(sid='s1', app='chrome', go=go, raw=raw)]; far = o.get('far'); A = Win('ly%02d' % i, port, med, extra={} if far else {'MIDIAS_TEST_LYRLOG': log}); lrc(A.dir); w = [A]
    if far: B = Win('lz%02d' % i, port + 10, extra={'MIDIAS_TEST_LYRLOG': log}); lrc(B.dir); w = [B, A]
    return dict(n=n, go=go, truth=truth, end=end, o=o, log=log, w=w)
def score(k):
    ev = []
    for l in open(k['log'], encoding='utf8'): a = l.split('\t'); ev.append((int(a[0]) / 1e9 - k['t0'], float(a[1]), a[2].split('|')[0]))
    bad = worst = 0; lag = []; t = t1 = max(1., ev[0][0] + .3 if ev else 1.)
    while t < k['end']:
        cur = [e for e in ev if e[0] <= t]; song, pos = k['truth'](t); e = 99 if not cur or cur[-1][2] != song else cur[-1][1] - pos if cur[-1][1] > pos else min(0, cur[-1][1] + STEP - pos)
        if abs(e) > .1: bad += .02
        if e == 99: e = 9.99
        if abs(e) > abs(worst): worst = e
        t += .02
    for a, b in zip(ev, ev[1:]):
        if b[0] > t1 and abs(b[1] - a[1] - STEP) < .01: s, p = k['truth'](b[0]); lag.append(p - b[1])
    lag.sort(); k['t1'] = t1; return bad, worst, lag[len(lag) // 2] if lag else 9.99
if __name__ == '__main__':
    C = cases(); names = sys.argv[1].split(',') if len(sys.argv) > 1 and sys.argv[1] != 'all' else list(C); K = []; res = {}
    for g in range(0, len(names), 4):
        K = [start(n, g + i, C[n]) for i, n in enumerate(names[g:g + 4])]
        try:
            for k in K: [w.start() for w in reversed(k['w'])]
            for k in K:
                w = k['w'][0]; d = []
                if k['o'].get('far'):
                    c = k['w'][1]('pair', 'show'); check(w('pair', '127.0.0.1:%d' % k['w'][1].port, '--code', c['code']).get('ok'), 'paired'); d = ['--device', k['w'][1].name]
                if k['o'].get('jam'): check(w('connect', 'start', '--tone', '--to', 'none').get('ok'), 'MusiConnect')
                k['d'] = d
            for k in K: k['t0'] = clk() + 2.5; open(k['go'] + '~', 'w').write(repr(k['t0'])); os.replace(k['go'] + '~', k['go'])
            for k in K:
                while clk() < k['t0'] - .8: time.sleep(.05)
                r = k['w'][0]('lyrics', 'show', *k['d']); k['open'] = clk() - k['t0']
                if not r.get('ok'): print('   ', k['n'], r)
            while clk() < max(k['t0'] + k['end'] for k in K) + .5: time.sleep(.1)
            for k in K:
                k['w'][0].a.shot(max((h for h in k['w'][0].a.tops()), key=lambda h: k['w'][0].a.rect(h)[3] - k['w'][0].a.rect(h)[2]), os.path.join(WORK, 'lyr-' + k['n'] + '.png')); b, x, m = score(k); res[k['n']] = [round(b, 2), round(x, 2), round(m * 1000)]; bad = [l for l in k['w'][0].log().split('\n') if '오류' in l or '실패' in l]
                print('%-18s wrong line %5.2f s of %2d · worst %+6.2f s · lines come %+4d ms after their time' % (k['n'], b, k['end'] - k['t1'], x, m * 1000), bad[:2], flush=True)
        finally:
            for k in K:
                for w in k['w']:
                    w.stop()
                    if w.p: w.p.kill(); w.p = None
    json.dump(res, open(os.path.join(WORK, 'lyrics.json'), 'w'))

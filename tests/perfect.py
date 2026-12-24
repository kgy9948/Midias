"""완벽한 싱크: 진짜 프로그램 + 가상 장치 + 흉내 낸 방(거리 · 울림 · 잡음). 장치가 알려 주지 않는 지연(블루투스처럼)을 마이크로 찾아내는지.
   소리는 내지 않고 진짜 마이크도 쓰지 않음.   python tests/perfect.py [듣는 동안 재기 초]"""
import os, sys, time; sys.path.insert(0, os.path.dirname(__file__)); from pc import *
SEC = int(sys.argv[1]) if len(sys.argv) > 1 else 100; W = lambda n: os.path.join(WORK, n, 'sink'); LATE = {'host': 12, 'r1': 183.4, 'r2': 397}
def room(noise): return {'MIDIAS_TEST_MIC': ';'.join(f'{W(n)}|{d}|{g}' for n, d, g in (('host', 0, .8), ('r1', 0, .5), ('r2', 0, .6))), 'MIDIAS_TEST_ROOM': f'{noise}:0.6:150'}
H = Pc('host', 47650, dac='-200:25', hi=[47661, 47671], extra={**room(.01), 'MIDIAS_TEST_HIDDEN': '12'})
C = [Pc('r1', 47660, clock='81234:60', dac='200:40', net='1:8:2', hi=[47651], extra={**room(.01), 'MIDIAS_TEST_HIDDEN': '7,183.4'}), Pc('r2', 47670, clock='-5000:-90', dac='120:60', net='1:8:2', hi=[47651], extra={'MIDIAS_TEST_HIDDEN': '397'})]
def st(): return {m['name']: m for m in H('connect', 'status')['connect']['members']}
def real(last):
    r = {c.name: offsets(H.sink, c.sink, last=last, win=2, maxms=450)[:, 0] for c in C}; return {k: (float(np.median(v)), float(abs(v).max())) for k, v in r.items()}
def lab(x):
    f = os.path.join(x.dir, 'data', 'settings.json'); os.makedirs(os.path.dirname(f), exist_ok=True); json.dump({'lab.sync': True}, open(f, 'w', encoding='utf8'))
try:
    for x in [H] + C: lab(x); x.start()
    for c in C: check(c('pair', '127.0.0.1:47650', '--code', H('pair', 'show')['code']).get('ok'), c.name + ' paired')
    C[0]('output', '헤드폰'); time.sleep(1); check(H('connect', 'start', '--tone', '--buffer', 400).get('ok') and wait(lambda: sum(m['playing'] for m in st().values()) == 3, 25), 'all three play'); time.sleep(12)
    a = real(6); print('  before:', {k: '%.1f ms' % v[0] for k, v in a.items()}); check(abs(a['r1'][0] - 171.4) < 3 and abs(a['r2'][0] - 385) < 3, 'as far apart as they were made')
    t = time.time(); r = H('connect', 'calibrate'); check(r.get('ok'), 'measured in %.0f s ' % (time.time() - t) + str(r.get('error') or '')); print('  measured:', [(x['device'], x['late'], x['offset'], x['left'], x['output']) for x in r.get('result', [])])
    time.sleep(11); a = real(8); print('  after:', {k: 'mean %.2f, worst %.2f ms' % v for k, v in a.items()}); check(max(v[1] for v in a.values()) < 1.5, 'together within 1.5 ms'); print('  buffer grew to', H('connect', 'status')['connect']['buffer'], 'ms')
    print('outputs'); o1 = st()['r1']['offset']; C[0]('output', '스피커'); check(wait(lambda: st()['r1']['out'] == 'speaker|스피커' and st()['r1']['offset'] == 0), 'an output that was never measured starts at 0'); C[0]('output', '헤드폰'); check(wait(lambda: st()['r1']['offset'] == o1), 'the Bluetooth value comes back (%s ms)' % o1)
    print('by hand'); C[1]('connect', 'offset', '+1'); o2 = r['result'][2]['offset']; check(wait(lambda: abs(st()['r2']['offset'] - o2 - 1) < .01), 'one step from the device itself'); H('connect', 'offset', '-1', '--device', 'r2'); check(abs(st()['r2']['offset'] - o2) < .01, 'and back from the host')
    check(H('connect', 'clicks', 'on').get('ok'), 'clicks'); time.sleep(8); H('connect', 'clicks', 'off'); check(st()['r2']['offset'] == o2, 'clicks change nothing')
    print('while playing'); time.sleep(4); open(os.path.join(C[1].sink, 'hidden.txt'), 'w').write('403.5'); check(H('connect', 'watch', '--mic', 'r1').get('ok'), 'r1 listens'); j0 = {c.name: c('connect', 'status')['connect']['jumps'] for c in C}
    time.sleep(SEC); s = H('connect', 'status')['connect']; print('  watch', s['watch'] == next(m['id'] for m in s['members'] if m['name'] == 'r1'), s['watch_error'], {m['name']: (m['offset'], m['left']) for m in s['members']}); a = real(12); print('  after a 6.5 ms change:', {k: 'mean %.2f, worst %.2f ms' % v for k, v in a.items()})
    check(max(v[1] for v in a.values()) < 1.5, 'corrected while playing'); check(all(c('connect', 'status')['connect']['jumps'] == j0[c.name] for c in C), 'without a jump'); H('connect', 'watch', 'off'); o1 = st()['r1']['offset']
    json.dump({'lab.sync': False}, open(os.path.join(C[0].dir, 'x.json'), 'w')); H('connect', 'stop')
    print('kept'); H.stop(); H = Pc('host', 47650, hi=[47661, 47671], fresh=False, extra={**room(.01), 'MIDIAS_TEST_HIDDEN': '12'}).start(); wait(lambda: all((H.dev(c.name) or {}).get('online') for c in C), 20); H('connect', 'start', '--tone', '--buffer', 600); check(wait(lambda: st()['r1']['offset'] == o1, 15), 'remembered after a restart')
    for x in [H] + C: check('오류' not in x.log(), x.name + ' log is clean' + ''.join(l[:200] for l in x.log().splitlines() if '오류' in l)[:300])
finally:
    for x in [H] + C: x.stop()
done()

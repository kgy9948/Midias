"""방 소리 맞추기 (실험실): 흉내 낸 방에서 마이크 자리에 비슷한 크기로 들리게 볼륨을 고르는지. 소리 · 진짜 마이크는 쓰지 않음.  python tests/room.py"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pc import *
W = lambda n: os.path.join(WORK, n, 'sink'); G = {'host': .8, 'r1': .3, 'r2': .5}
def room(): return {'MIDIAS_TEST_MIC': ';'.join(f'{W(n)}|{d}|{G[n]}' for n, d in (('host', 0), ('r1', 4), ('r2', 9))), 'MIDIAS_TEST_ROOM': '0.01:0.4:100'}
H = Pc('host', 47650, dac='-100:25', hi=[47661, 47671], extra=room()); C = [Pc('r1', 47660, clock='81234:60', dac='150:40', net='1:8:2', hi=[47651], extra=room()), Pc('r2', 47670, clock='-5000:-90', dac='120:60', net='1:8:2', hi=[47651])]
def st(): return {m['name']: m for m in H('connect', 'status')['connect']['members']}
def lab(x, on):
    f = os.path.join(x.dir, 'data', 'settings.json'); os.makedirs(os.path.dirname(f), exist_ok=True); json.dump({'lab.room': on}, open(f, 'w', encoding='utf8'))
try:
    for x in [H] + C: lab(x, True); x.start()
    for c in C: check(c('pair', '127.0.0.1:47650', '--code', H('pair', 'show')['code']).get('ok'), c.name + ' paired')
    check(H('connect', 'start', '--tone', '--buffer', 400).get('ok') and wait(lambda: sum(m['playing'] for m in st().values()) == 3, 25), 'all three play'); time.sleep(8); H('connect', 'volume', '70', '--device', 'r2'); time.sleep(.5); before = {k: m['vol'] for k, m in st().items()}
    for mic in ('host', 'r1'):
        r = H('connect', 'even', '--mic', mic); print('  heard by', mic, [(x['device'], x['db'], x['vol']) for x in r.get('levels', [])], r.get('error') or ''); v = {k: m['vol'] for k, m in st().items()}; loud = {k: G[k] * (v[k] / 100) ** 2 for k in G}; spread = 20 * np.log10(max(loud.values()) / min(loud.values()))
        check(r.get('ok') and v['r1'] == 100 and spread < 1.5, 'at the microphone they differ by %.1f dB (before %.1f)' % (spread, 20 * np.log10(.8 / .3)))
    H('connect', 'even', 'undo'); check(wait(lambda: {k: m['vol'] for k, m in st().items()} == before), 'undo'); check(wait(lambda: all(m['playing'] for m in st().values())), 'the music is back')
    for x in [H] + C: check('오류' not in x.log(), x.name + ' log is clean')
finally:
    for x in [H] + C: x.stop()
done()

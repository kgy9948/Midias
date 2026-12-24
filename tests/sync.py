"""MusiConnect 가 정말 같은 순간에 나오는지: 주인 + 받는 PC 들의 가상 장치 녹음을 진짜 시각으로 견줌.
   받는 쪽은 시계가 어긋나고(ppm), 장치 빠르기가 다르고, 망이 잃고 흔들리게 함.   python tests/sync.py [초] [opus|pcm] [버퍼 ms]"""
import os, sys, time; sys.path.insert(0, os.path.dirname(__file__)); from pc import *
SEC = int(sys.argv[1]) if len(sys.argv) > 1 else 40; CODEC = sys.argv[2] if len(sys.argv) > 2 else 'opus'; BUF = int(sys.argv[3]) if len(sys.argv) > 3 else 400
H = Pc('host', 47650, dac='35:25', net='1:6:1', hi=[47661, 47671]); C = [Pc('r1', 47660, clock='81234:60', dac='-80:40', net='2:10:2', hi=[47651]), Pc('r2', 47670, clock='-5000:-90', dac='120:90', net='1:25:4', hi=[47651])]
try:
    for x in [H] + C: x.start()
    for c in C: check(c('pair', '127.0.0.1:47650', '--code', H('pair', 'show')['code']).get('ok'), c.name + ' paired')
    time.sleep(1); r = H('connect', 'start', '--tone', '--buffer', BUF, '--codec', CODEC); check(r.get('ok'), 'session started'); ok = wait(lambda: [m for m in H('connect', 'status')['connect']['members'] if m['playing']].__len__() == 3, 25); st = H('connect', 'status')['connect']
    if not check(ok, 'all three play'): print(json.dumps(st, ensure_ascii=False)); [print(c.name, c('connect', 'status'), c.log()[-900:]) for c in C]; raise SystemExit(1)
    time.sleep(SEC); st = H('connect', 'status')['connect']
    for m in st['members']: print(f"    {m['name']}: says {m['err']} ms, rtt {m['rtt']} ms, buffered {m['buf']} ms, concealed {m['lost']}")
    print('    network %.0f kbit/s for %d devices' % (st['bytes'] * 8 / 1000 / (SEC + 5), len(C)))
finally:
    for x in [H] + C: x.stop()
res = {}
for c in C:
    o = offsets(H.sink, c.sink, last=SEC - 6 if SEC > 20 else SEC); d = o[:, 0]; res[c.name] = d; print(f"  {c.name} against the host: mean {d.mean():+.2f} ms, worst {np.abs(d).max():.2f} ms, spread {d.std():.2f} ms, likeness {o[:, 1].min():.3f} ({len(d)} windows)")
    check(np.abs(d).max() < 20, c.name + ' stays within 20 ms'); check(np.abs(d).max() < 5, c.name + ' stays within 5 ms'); check(np.median(o[:, 1]) > .97, c.name + ' plays the same sound')
n = min(map(len, res.values())); check(np.abs(res['r1'][-n:] - res['r2'][-n:]).max() < 6, 'the two receivers agree with each other (%.2f ms)' % np.abs(res['r1'][-n:] - res['r2'][-n:]).max())
done()

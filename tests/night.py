"""자기 전 · 오늘의 줄 · 이어 듣기 규칙 · 기기별 소리 기억 · 방장: 진짜 프로그램 셋 (하나는 예전 판).
   MIDIAS_OLD = 0.9.x 빌드 폴더 (있으면 양쪽 방향으로 함께 시험)"""
import os, sys, time, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import pc; from pc import *
OLD = os.environ.get('MIDIAS_OLD'); NEW = pc.APP
A = Pc('alpha', 47650, [media('유리 바다', '파도수집가', yt='abcdefghijk')], hi=[47661, 47671]); B = Pc('beta', 47660, [media('다른 곡', '누구', pos=5, app='spotify', sid='b1')], hi=[47651])
if OLD: pc.APP = OLD
C = Pc('old', 47670, [media('옛 노래', '그때', pos=50, sid='c1')], hi=[47651]); pc.APP = NEW
def pair(x): return x('pair', '127.0.0.1:47650', '--code', A('pair', 'show')['code']).get('ok')
def st(name, frm=A): return ((frm.dev(name) or {}).get('state') or {})
def who(): return {d['name']: d['state'] for d in ((A('night').get('night') or {}).get('devices') or [])}
def hush(x):
    for _ in range(6):
        if not x.play()['play']: return
        x('pause'); time.sleep(.4)
def vol(x): return x.dev(x.name)['state']['vol']
try:
    for x in (A, B, C): x.start()
    check(pair(B) and pair(C) and wait(lambda: st('beta').get('plays') and st('old').get('plays')), 'three devices paired'); print('  versions:', NEW and 'new', 'and', 'old' if OLD else 'new')
    check('night' in st('beta').get('feat', []) and (not OLD or not st('old').get('feat')), 'each says what it can do')

    print('bedtime'); check(A('volume', '60', '--device', 'beta').get('ok') and wait(lambda: vol(B) == 60), 'volume 60 on beta')
    t0 = time.time(); r = A('night', '0.35', '--fade', '10'); print('  ' + r['text'].replace('\n', '\n  ')); check(who() == {'alpha': 'ok', 'beta': 'ok', 'old': 'ok'}, 'all three agreed ' + str(who())); check(st('old', C).get('sleep', 0) > 0, 'the old one through its own sleep timer')
    vs = []; e = time.time() + 40
    while time.time() < e and B.play()['play']: vs.append(vol(B)); time.sleep(.4)
    took = time.time() - t0; print('  beta volume:', vs); vs = vs[:vs.index(min(vs)) + 1];      # 마지막 것은 멈춘 뒤 돌려 놓은 볼륨일 수 있음
    check(18 < took < 27, 'stopped after %.0f s (asked for 21)' % took); check(all(a >= b for a, b in zip(vs, vs[1:])) and min(vs) < 25 and len(set(vs)) >= 5, 'faded down in steps, never up')
    check(wait(lambda: not A.play()['play'] and not C.play()['play'], 12), 'the others stopped too'); check(wait(lambda: vol(B) == 60 and vol(A) == 50), 'volumes are back'); check(wait(lambda: A('night')['night']['done']) and set(who().values()) == {'stopped'}, 'and it was checked: ' + str(who())); A('night', 'off'); check(A('night')['night'] is None, 'result put away')

    print('awake'); [x('play') for x in (A, B)]; A('night', '0.3', '--fade', '14', '--to', 'this,beta'); wait(lambda: st('beta').get('fading'), 15); time.sleep(2); B('volume', '70'); check(wait(lambda: st('beta').get('sleep', 0) > 500 and st('alpha').get('sleep', 0) > 500, 8), 'turning the volume up on one device puts all of them off by 10 minutes'); s = st('beta')['sleep']; check(s < 640, 'once, not twice (%d s)' % s); check(B.play()['play'] and vol(B) == 70, 'keeps playing at the chosen volume'); check(A('night', 'more', '10').get('ok') and wait(lambda: 1100 < st('beta').get('sleep', 0) < 1250), 'ten more by hand'); A('night', 'off'); check(wait(lambda: not st('beta').get('sleep') and not st('alpha').get('sleep')), 'switched off everywhere')

    print('one does not answer'); B.stop(); check(wait(lambda: not A.dev('beta')['online']), 'beta is gone'); C('play'); r = A('night', '0.4', '--fade', '4'); print('  ' + r['text'].replace('\n', '\n  ')); check(who()['beta'] == 'off' and 'beta' in r['text'], 'it is named at once')
    check(wait(lambda: not A.play()['play'] and not C.play()['play'], 40), 'the others stop anyway'); check(wait(lambda: A('night')['night']['done'], 15) and who() == {'alpha': 'stopped', 'beta': 'off', 'old': 'stopped'}, 'and named again afterwards ' + str(who())); print('  ' + A('night')['text'].replace('\n', '\n  '))
    print('comes back in time'); [x('play') for x in (A, C)]; A('night', '2', '--fade', '5'); B = Pc('beta', 47660, [media('다른 곡', '누구', pos=5, app='spotify', sid='b1')], hi=[47651], fresh=False).start(); check(wait(lambda: who().get('beta') == 'ok', 20) and wait(lambda: 60 < st('beta').get('sleep', 0) < 121, 5), 'asked again with the time that is left')
    print('the one who asked is gone'); A.stop(); check(wait(lambda: not B.dev('alpha')['online'], 20), 'alpha is off'); check(wait(lambda: not B.play()['play'] and not C.play()['play'], 130, 1), 'beta and the old one still stop by themselves')
    A = Pc('alpha', 47650, [media('유리 바다', '파도수집가', yt='abcdefghijk')], hi=[47661, 47671], fresh=False).start(); check(wait(lambda: (A('night').get('night') or {}).get('done'), 25) and set(who().values()) == {'stopped'}, 'and it finds out after a restart: ' + str(who())); A('night', 'off'); check(wait(lambda: A.dev('beta')['online'] and A.dev('old')['online'], 20), 'all back')

    print('usual volume'); A('volume', '34'); A('play'); time.sleep(8); check(wait(lambda: any(34 in (v['day'], v['night']) for v in A('volumes')['volumes'])), 'learned ' + str(A('volumes')['volumes'])); A('pause'); A('volume', '80'); time.sleep(.5); B('play'); r = A('transfer', 'beta', 'this'); check(r.get('ok') and wait(lambda: vol(A) == 34, 10), 'used when music moves here (%s)' % vol(A))

    print('today'); time.sleep(2); rows = A('today')['today']; print('  ', [(x['device'], x['title'], x['resume'], x['live']) for x in rows][:8]); check(len({x['device'] for x in rows}) >= 2, 'rows from more than one device')
    if rows: k = next((x for x in rows if x['resume'] > 0), rows[0]); r = A('today', 'continue', str(k['n'])); check(r.get('ok') and wait(lambda: A.play() and A.play()['play'] and abs(A.play()['pos'] - k['resume']) < 12), 'goes on where it was left (%s)' % k['resume'])
    B('today'); check(True, 'and the other way') if B('today').get('ok') else check(False, 'today on beta')

    print('rules'); hush(A); B('play'); time.sleep(.5); json_rule = json.dumps([{'on': 'plug', 'act': 'take', 'out': '', 'dev': ''}, {'on': 'unplug', 'act': 'give', 'dev': B.dev('beta')['id']}]); r = A('rules', 'set', json_rule); print('  ', r['text']); check(len(r['rules']) == 2, 'two rules')
    hush(C); time.sleep(.5); A('output', '헤드폰'); check(wait(lambda: A.play()['play'] and not B.play()['play'], 20), 'headphones here: the music comes over'); check(wait(lambda: A('rules').get('last')), 'why: ' + str(A('rules').get('last'))); r = A('rules', 'undo'); check(r.get('ok') and wait(lambda: B.play()['play'] and not A.play()['play'], 15), 'undone')
    hush(B); A('play'); time.sleep(.6); A('output', '스피커'); check(wait(lambda: B.play()['play'] and not A.play()['play'], 20), 'headphones off: it moves on'); A('rules', 'set', '[]'); hush(B); A('play'); A('output', '헤드폰'); time.sleep(3); check(A.play()['play'], 'no rules, nothing moves')

    print('DJ'); check(A('connect', 'start', '--tone', '--to', 'all').get('ok') and wait(lambda: sum(m['state'] == 'on' for m in A('connect', 'status')['connect']['members']) == 3, 15), 'session with both'); check(wait(lambda: B('connect', 'dj', 'pause').get('ok')) and (time.sleep(1.5) or A.play()['play']), 'not the DJ: nothing happens'); r = A('connect', 'dj', 'beta'); check(r.get('ok') and wait(lambda: B('connect', 'dj').get('dj') is True), 'beta is the DJ')
    if OLD: check(A('connect', 'dj', 'old').get('error') == 'dj-old', 'an old version is refused by name')
    B('connect', 'dj', 'pause'); check(wait(lambda: not A.play()['play']), 'pauses for all'); B('connect', 'dj', 'play'); check(wait(lambda: A.play()['play']), 'and plays'); C('connect', 'suggest', 'https://music.youtube.com/watch?v=QQQQQQQQQQQ'); q = wait(lambda: A('connect', 'asks')['asks']); check(bool(q), 'a request'); B('connect', 'dj', 'ask', q[0]['id']); check(wait(lambda: A.play()['tr'].get('yt') == 'QQQQQQQQQQQ', 15) and wait(lambda: not A('connect', 'asks')['asks']), 'the DJ plays it'); B('connect', 'dj', 'back'); check(wait(lambda: A('connect', 'dj').get('dj') is None), 'given back'); A('connect', 'stop')
    if OLD:
        print('old one hosts'); check(C('connect', 'start', '--tone', '--to', 'all').get('ok') and wait(lambda: any(m['name'] == 'alpha' and m['playing'] for m in C('connect', 'status')['connect']['members']), 20), 'a 0.9 host with a 0.10 guest'); C('connect', 'stop'); C('sleep', '30', '--device', 'alpha'); check(wait(lambda: 1700 < st('alpha').get('sleep', 0) < 1801), 'a 0.9 sleep timer on 0.10'); A('sleep', 'off'); C('pause'); A('play'); check(C('transfer', 'alpha', 'this').get('ok') and wait(lambda: not A.play()['play']), '0.10 → 0.9'); check(C('transfer', 'this', 'alpha').get('ok') and wait(lambda: A.play()['play']), '0.9 → 0.10')
    for x in (A, B, C): check('오류' not in x.log(), x.name + ' log is clean' + ''.join(l[:200] for l in x.log().splitlines() if '오류' in l)[:400])
finally:
    for x in (A, B, C): x.stop()
done()

"""0.10 의 새 화면을 보이지 않는 데스크톱에서 진짜로 눌러 봄: 가사에 시각 넣기 · 이 줄이 지금 들립니다 · 자기 전 줄 · 방장.  python tests/newgui.py"""
import os, sys, time, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from pc import *
def big(w, h): return max(w.a.kids(h), key=lambda k: w.a.rect(k)[2] * w.a.rect(k)[3])
def win(w, t): return wait(lambda: next((h for h in w.a.tops() if w.a.text(h) == t), None), 8)
A = Win('gui', 47950, [media('유리 바다', '파도수집가', 200, 50, yt='abcdefghijk')], hi=[47961]); B = Pc('friend', 47960, [media('다른 곡', '누구', play=False, app='spotify', sid='b1')], hi=[47951])
d = os.path.join(A.dir, 'data', 'lyrics'); os.makedirs(d, exist_ok=True); own = os.path.join(d, '유리 바다.lrc'); text = '첫 번째 줄\n두 번째 줄\n\n세 번째 줄\n마지막 줄'; open(own, 'w', encoding='utf8', newline='\n').write(text)
try:
    A.start(); print('timing lyrics'); check(A('lyrics')['synced'] is False, 'a file without times'); A('lyrics', 'show'); h = win(A, '가사'); time.sleep(.8); A.a.shot(h, os.path.join(WORK, 'g-plain.png')); A.a.btn('가사에 시각 넣기', top=h); time.sleep(.6); c = big(A, h); at = []
    check(A.play()['pos'] < 3, 'the song starts over'); time.sleep(1.2)
    for i in range(3): A.a.click(c); at.append(A.play()['pos']); time.sleep(1.4)
    A.a.shot(h, os.path.join(WORK, 'g-tap.png')); A.a.btn('한 줄 뒤로', top=h); check(wait(lambda: A.play()['pos'] < at[2], 3), 'back one line rewinds'); time.sleep(3); A.a.click(c); time.sleep(1); A.a.click(c); time.sleep(.6); r = A('lyrics'); check(r['synced'], 'times are in'); f = [x for x in os.listdir(d) if x.startswith('_mine')]; s = open(os.path.join(d, f[0]), encoding='utf8').read(); print('  ', s.replace('\n', ' | ')); ts = [int(x[1:3]) * 60 + float(x[4:9]) for x in s.split('\n')[1:] if x]
    check(len(ts) == 4 and ts == sorted(ts) and abs(ts[0] - (at[0] - .5)) < .5, 'four lines in order, a little before the click'); check(open(own, encoding='utf8').read() == text, "the user's file is untouched"); time.sleep(.5); A.a.shot(h, os.path.join(WORK, 'g-done.png'))
    print('this line is now'); A('seek', str(ts[1] + 2)); time.sleep(.6); c = big(A, h); _, _, w, hh = A.a.rect(c); p0 = A.play()['pos']; A.a.click(c, w // 2, int(hh * .4) + 12, right=True); time.sleep(.5); m = [x for x in A.a.tops() if x != h and A.a.rect(x)[2] < 700 and A.a.text(x) != 'Midias']; check(bool(m), 'menu on the line')
    if m: A.a.shot(m[0], os.path.join(WORK, 'g-menu.png')); A.a.click(m[0], 60, 16); time.sleep(.5); o = A('lyrics')['song_ms']; print('   offset', o, 'position', p0, ts); check(min(abs(o - (p0 - x - .2) * 1000) for x in ts) < 450 and o != 0, 'the song is moved so that the line fits')
    A.a.close(h); time.sleep(.4)
    print('bedtime row'); B.start(); rp = B('pair', '127.0.0.1:47950', '--code', A('pair', 'show')['code']); print('  ', rp); check(rp.get('ok') and wait(lambda: (A.dev('friend') or {}).get('online')), 'paired'); A('night', '20'); check(wait(lambda: any('분 뒤에 멈춥니다' in t and 'friend' in t for t in A.texts()), 6), 'shown in the window'); A.snap('g-night'); A.a.btn('10분 더', top=A.top()); check(wait(lambda: (B.dev('friend')['state'].get('sleep') or 0) > 1700, 6), 'ten more'); A.a.btn('끄기', top=A.top()); check(wait(lambda: not B.dev('friend')['state'].get('sleep'), 6), 'off'); check(wait(lambda: not any('멈춥니다' in t for t in A.texts()), 5), 'the row is gone')
    print('bedtime box'); A.a.btn('자기 전…', top=A.top()); b = win(A, '자기 전'); check(bool(b), 'opens'); A.a.shot(b, os.path.join(WORK, 'g-box.png')); A.a.btn('시작', top=b); check(wait(lambda: (B.dev('friend')['state'].get('sleep') or 0) > 1700, 8), 'starts both'); A('night', 'off')
    print('DJ'); B.stop(); f = os.path.join(B.dir, 'data', 'settings.json'); j = json.load(open(f, encoding='utf-8-sig')); j.update({'firstrun.done': True, 'boot': False, 'lang': 'ko', 'theme': 'dark'}); json.dump(j, open(f, 'w', encoding='utf8')); B = Win('friend', 47960, [media('다른 곡', '누구', play=False, app='spotify', sid='b1')], hi=[47951], fresh=False); B.start(); check(wait(lambda: A.dev('friend')['online'], 15), 'friend with a window'); check(A('connect', 'start', '--tone', '--to', 'all').get('ok') and wait(lambda: B('connect', 'status').get('connect'), 10), 'session'); check(wait(lambda: A('connect', 'dj', 'friend').get('ok'), 6), 'friend is the DJ'); B.page(70); check(wait(lambda: any('방장 돌려주기' in t for t in B.texts()), 6), 'the DJ card'); B.snap('g-dj'); A.page(70); time.sleep(1); A.snap('g-host'); A.a.close(A.top()); time.sleep(.8);      # 창 둘이 겹치면 WinForms 가 누른 것으로 치지 않음 (닫아도 알림 영역에 남음)
    B.a.btn('방장 돌려주기', top=B.top()); check(wait(lambda: A('connect', 'dj').get('dj') is None, 6), 'given back'); A('connect', 'stop')
    
    for x in (A, B): check('오류' not in x.log(), x.name + ' log clean' + ''.join(l[:300] for l in x.log().splitlines() if '오류' in l)[:600])
finally:
    for x in (A, B):
        x.stop()
        if x.p: x.p.kill()
done()

"""진짜 창(보이지 않는 데스크톱)의 '기기' 화면을 열어 두고 코드 · QR 이 그대로인지, 언제 바뀌는지 (0.9.0 은 아무도 없어도 0.5초마다 바뀌었음).  python tests/pairgui.py [지켜볼 초] [en]"""
import os, sys, time, re, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pc import *; from stranger import hello, b64, G, socket; from gui import App
class Win(Pc):
    def start(s, lang='ko'):
        os.makedirs(os.path.join(s.dir, 'data'), exist_ok=True); f = os.path.join(s.dir, 'data', 'settings.json')
        if not os.path.exists(f): json.dump({'firstrun.done': True, 'boot': False, 'boot.anim': False, 'lang': lang, 'theme': 'dark'}, open(f, 'w'))
        os.environ.update(s.env); s.a = App(s.exe, s.dir); s.p = s.a.p
        for _ in range(60):
            if s('status').get('ok') and s.a.tops(): break
            time.sleep(.2)
        else: raise SystemExit('no window ' + s.log())
        time.sleep(1); return s
    def top(s): return max(s.a.tops(), key=lambda h: s.a.rect(h)[2])
    def page(s, i): nav = next(h for h in s.a.kids(s.top()) if s.a.rect(h)[2] in range(100, 400) and s.a.rect(h)[3] > 400); s.a.click(nav, 60, i)
    def texts(s): return [s.a.text(h) for h in s.a.kids(s.top()) if s.a.text(h)]
    def shown(s): return next((re.sub(r'\D', '', t) for t in s.texts() if re.fullmatch(r'\d{3} ?\d{3}', t)), None)
    def note(s): return next((t for t in s.texts() if '코드는 그대로' in t or '막아 두었' in t or 'stays the same' in t or 'Paused after' in t), None)
    def snap(s, n): s.a.shot(s.top(), os.path.join(WORK, n + '.png'))
if __name__ == '__main__':
    secs = int(sys.argv[1]) if len(sys.argv) > 1 else 60; en = 'en' in sys.argv; T = {'new': 'New code' if en else '새 코드'}; DEV = 110
    A = Win('desk', 47650, [media('유리 바다', '파도수집가')]); B = Pc('beta', 47660)
    try:
        A.start('en' if en else 'ko'); B.start(); A.page(DEV); c = wait(A.shown, 5); link = A('pair', 'show')['link']; check(c and c == A('pair', 'show')['code'], 'the page shows the code'); A.snap('pair-page')
        # 이 시간 동안: 말없이 매달리는 연결, 모르는 폰의 되풀이, 찾기 신호(가까운 기기가 생겼다 사라져 페이지가 다시 그려짐)
        end = time.time() + secs; seen = {c}; k = 0; idle = []
        while time.time() < end:
            k += 1
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as x: x.sendto(json.dumps(dict(t='hi', app='midias', id='near-%08d' % (k // 6 % 7), name='폰 %d' % (k // 6 % 7), kind='phone', port=5, ver='1')).encode(), ('127.0.0.1', at(47651)))
            try:
                if k % 3 == 0: hello(at(47650), 'auth', 'phone-%08d' % k)[0].close()
                if k % 5 == 0: s, r = hello(at(47650), 'pake', 'phone-%08d' % k, p=b64(G)); idle.append(s)
                if len(idle) > 6: idle.pop(0).close()
            except (OSError, EOFError): pass
            v = A.shown()
            if v: seen.add(v)
            time.sleep(.3)
        [s.close() for s in idle]; check(seen == {c}, f'same code for {secs} s while others knock ({k} rounds): {len(seen)}'); check(A('pair', 'show')['link'] == link, 'same QR')
        r = B('pair', '127.0.0.1:47650', '--code', '%06d' % ((int(c) + 1) % 1000000)); check(r.get('error') == 'code' and '4' in r['message'], 'wrong code: ' + r.get('message', '')); time.sleep(1); check(A.shown() == c, 'code stays after one wrong try')
        r = B('pair', '127.0.0.1:47650', '--code', c); check(r.get('ok'), 'right code pairs ' + str(r.get('error'))); n = wait(lambda: A.shown() not in (None, c) and A.shown(), 5); check(n and 'beta' in ' '.join(A.texts()), 'then a new code, and the device is listed'); check(B('pair', link).get('error') == 'closed', 'the old QR is over')
        A.a.btn(T['new']); time.sleep(.7); m = A.shown(); check(m != n and m == A('pair', 'show')['code'], 'button: ' + T['new'])
        A.page(30); time.sleep(1); check(B('pair', '127.0.0.1:47650', '--code', m).get('error') == 'closed', 'leaving the page closes it'); A.page(DEV); time.sleep(1); m = A.shown(); link = A('pair', 'show')['link']; check(m, 'open again')
        for i in range(5): r = B('pair', '127.0.0.1:47650', '--code', '%06d' % ((int(m) + 1 + i) % 1000000))
        check(r.get('error') == 'locked', 'five wrong: ' + r['message']); time.sleep(1); q = A.shown(); print('   ', A.note()); check(q != m and ('막아' in A.note() or 'Paused' in A.note()), 'new code and one line about the wait'); A.snap('pair-locked'); r = B('pair', '127.0.0.1:47650', '--code', q); check(r.get('error') == 'locked', 'locked even for the right code'); check(A('pair', 'show')['link'] == link and B('pair', link).get('ok'), 'QR works while locked')
        q = A.shown(); check(wait(lambda: A('pair', 'show')['locked'] == 0, 70), 'lock ends'); time.sleep(1); check(A.shown() == q and '막아' not in A.note() and 'Paused' not in A.note(), 'the line goes away, same code'); check(B('pair', '127.0.0.1:47650', '--code', q).get('ok'), 'and the code works')
        check('오류' not in A.log(), 'log is clean'); A.snap('pair-end')
    finally:
        B.stop()
        if A.p: A.p.kill(); A.p = None
    done()

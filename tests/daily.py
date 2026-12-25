"""날마다 쓰는 길을 진짜 창과 두 대로: 테마를 바꾼 뒤 또 켜기 · 고르던 것이 남는지 · 잠깐 끊긴 기기 · 파일 재생 · 볼륨.  python tests/daily.py [이름,…]"""
import os, sys, time, json, subprocess, struct, wave, math; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from gui import Pr, u; from pc import *
only = sys.argv[1].split(',') if len(sys.argv) > 1 else None
def tone(path, sec=6, hz=440, amp=.3, rate=48000):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, 'wb') as w: w.setparams((2, 2, rate, 0, 'NONE', '')); w.writeframes(b''.join(struct.pack('<hh', v, v) for v in (int(32767 * amp * math.sin(2 * math.pi * hz * i / rate)) for i in range(int(sec * rate)))))
def again(a, args=''): os.environ.update(a.env); p = Pr(a.exe, a.dir, args); p.wait(15); return p.poll()
def theme(a):
    """설정 화면의 테마 상자에서 ↑ (어둡게 → 밝게): 창이 새로 만들어짐"""
    a.page(205); time.sleep(1); c = sorted((a.a.rect(h)[1], h) for h in a.a.kids(a.top()) if a.a.rect(h)[2] == 260); h = c[1][1]; u.PostMessageW(h, 0x100, 0x26, 0); u.PostMessageW(h, 0x101, 0x26, 0); time.sleep(3)
def shown(a): return bool(a.a.tops())
def second():
    print('second start'); A = Win('second', 47700, [media('유리 바다', '파도수집가')])
    try:
        A.start(); A.a.close(A.top()); check(wait(lambda: not shown(A), 6), 'closing hides it in the notification area'); again(A); check(wait(lambda: shown(A), 6), 'starting again shows the window')
        theme(A); check(json.load(open(os.path.join(A.dir, 'data', 'settings.json'), encoding='utf-8-sig')).get('theme') == 'light', 'theme changed'); A.a.close(A.top()); check(wait(lambda: not shown(A), 6), 'hidden after a theme change'); again(A); check(wait(lambda: shown(A), 6), 'and shown again after a theme change'); check('오류' not in A.log(), 'log clean')
    finally: A.stop(); A.p and A.p.kill()
def keep():
    print('choices stay when a device comes'); A = Win('keep', 47710, hi=[47721]); B = Pc('keepb', 47720, hi=[47711])
    try:
        A.start(); B.start(); B('pair', '127.0.0.1:47710', '--code', A('pair', 'show')['code']); wait(lambda: (A.dev('keepb') or {}).get('online')); B.stop(); wait(lambda: not A.dev('keepb')['online']); A.page(70); time.sleep(1)
        A.a.btn('내 음악 파일', top=A.top()); check(wait(lambda: any('파일 고르기' in t for t in A.texts()), 4), 'own files chosen'); B = Pc('keepb', 47720, hi=[47711], fresh=False).start(); wait(lambda: A.dev('keepb')['online']); time.sleep(2); check(any('파일 고르기' in t for t in A.texts()), 'still chosen after a device came'); A.snap('d-keep')
    finally: A.stop(); B.stop(); A.p and A.p.kill()
def blip():
    print('a device that drops out for a moment'); A = Pc('blipa', 47730, hi=[47741]); B = Pc('blipb', 47740, hi=[47731])
    try:
        A.start(); B.start(); B('pair', '127.0.0.1:47730', '--code', A('pair', 'show')['code']); wait(lambda: (A.dev('blipb') or {}).get('online')); A('connect', 'start', '--tone', '--to', 'all'); check(wait(lambda: B('connect', 'status').get('connect'), 10), 'listening along')
        B.p.kill(); B.p.wait(5); B.p = None; B = Pc('blipb', 47740, hi=[47731], fresh=False).start(); check(wait(lambda: B('connect', 'status').get('connect'), 15), 'back in the session by itself')
        B('connect', 'leave'); time.sleep(1); B.p.kill(); B.p.wait(5); B.p = None; B = Pc('blipb', 47740, hi=[47731], fresh=False).start(); wait(lambda: A.dev('blipb')['online']); time.sleep(4); check(not B('connect', 'status').get('connect'), 'one who left stays out')
    finally: A.stop(); B.stop()
def files():
    print('own files'); A = Pc('files', 47750); d = os.path.join(WORK, 'music'); shutil.rmtree(d, True); tone(d + '/a/하나.wav', 30); tone(d + '/b/둘.wav', 30); tone(d + '/셋.wav', 30); bad = d + '/a/닫힌'; os.makedirs(bad)
    subprocess.run(['icacls', bad, '/deny', os.environ['USERNAME'] + ':(RX)'], capture_output=True, creationflags=NOWIN)
    try:
        A.start(); r = A('play', d); check(r.get('ok'), 'folder with one closed folder inside plays: ' + str(r.get('error'))); check(wait(lambda: len(A('queue').get('queue', [])) == 3, 6), 'all three are there'); r = A('play', d + '/셋.wav'); check(r.get('ok') and wait(lambda: (A.play() or {}).get('tr', {}).get('title') == '셋', 5), 'asking for one file plays that file: ' + str((A.play() or {}).get('tr', {}).get('title')))
    finally: subprocess.run(['icacls', bad, '/remove:d', os.environ['USERNAME']], capture_output=True, creationflags=NOWIN); A.stop()
def loud():
    print('volume changed outside'); f = os.path.join(WORK, 'realvol.txt'); open(f, 'w').write('60'); A = Pc('loud', 47760, [media('유리 바다', '파도수집가')], extra={'MIDIAS_TEST_VOL': f})
    try: A.start(); A('volume', '60'); open(f, 'w').write('20'); A('volume', '+5'); check(open(f).read().strip() == '25', '20 and 5 more is 25, not 65: ' + open(f).read())
    finally: A.stop()
def leave():
    print('Windows shuts down'); A = Win('leave', 47770, [media('짧은 곡', '누구', dur=20, pos=1)]); h = os.path.join(A.dir, 'data', 'history.jsonl')
    try:
        A.start(); t = A.top(); time.sleep(11); A.a.close(t); wait(lambda: not shown(A), 5); wins = []
        import ctypes as C; from ctypes import wintypes as W; P = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
        def f(x, _): d = W.DWORD(); u.GetWindowThreadProcessId(x, C.byref(d)); d.value == A.a.pid and wins.append(x); return True
        u.EnumWindows(P(f), 0)
        for m, w in ((0x11, 0), (0x16, 1)):
            for x in wins: r = C.c_size_t(); u.SendMessageTimeoutW(W.HWND(x), m, w, 0, 2, 5000, C.byref(r))
        A.p.kill(); time.sleep(.5); check(os.path.exists(h) and '짧은 곡' in open(h, encoding='utf8').read(), 'the song that was playing is in the history')
    finally: A.stop(); A.p and A.p.kill()
def broken():
    print('broken files'); A = Pc('broken', 47780, hi=[47791]); B = Pc('brokenb', 47790, hi=[47781]); j = lambda n: os.path.join(A.dir, 'data', n)
    try:
        A.start(); B.start(); B('pair', '127.0.0.1:47780', '--code', A('pair', 'show')['code']); wait(lambda: (A.dev('brokenb') or {}).get('online')); A('connect', 'start', '--tone', '--to', 'none', '--buffer', '700'); A('connect', 'stop'); i = json.load(open(j('settings.json'), encoding='utf8'))['device.id']; A('forget', 'nobody'); B.stop(); wait(lambda: not A.dev('brokenb')['online']); B = Pc('brokenb', 47790, hi=[47781], fresh=False).start(); wait(lambda: A.dev('brokenb')['online']); A.stop()
        for n in ('settings.json', 'devices.json'): open(j(n), 'wb').write(bytes(400))
        A = Pc('broken', 47780, hi=[47791], fresh=False).start(); check(json.load(open(j('settings.json'), encoding='utf8')).get('device.id') == i if os.path.getsize(j('settings.json')) != 400 else A('status')['devices'][0]['id'] == i, 'same device as before'); check(wait(lambda: (A.dev('brokenb') or {}).get('online'), 15), 'the paired device is still there'); check(os.path.exists(j('devices.json.broken')), 'the broken file is kept')
        A.stop(); d = json.load(open(j('devices.json'), encoding='utf8')); k = dict(d[0], id='f' * 16, name='잠긴 기기', key='AAAA'); json.dump(d + [k], open(j('devices.json'), 'w', encoding='utf8')); A = Pc('broken', 47780, hi=[47791], fresh=False).start(); wait(lambda: A.dev('brokenb')['online']); time.sleep(1); check(any(x['id'] == 'f' * 16 for x in json.load(open(j('devices.json'), encoding='utf8'))), "a device whose key can't be opened right now isn't thrown away")
    finally: A.stop(); B.stop()
def names():
    print('names and the play list'); d = os.path.join(WORK, 'music2'); shutil.rmtree(d, True); [tone(d + f'/{n}.wav', 20, 300 + 50 * i) for i, n in enumerate(('Rock & Roll', 'Salt & Pepper', '아주 ' * 30 + '긴 이름', '끝 곡'))]; A = Win('names', 47800, [media('Tom & Jerry', 'A & B', yt='abcdefghijk')])
    try:
        A.start(); A.snap('d-names'); A.page(70); time.sleep(1); check(A('play', d).get('ok'), 'plays the folder'); check(wait(lambda: any('재생 목록' in t or '섞어 듣기' in t for t in A.texts()), 8), 'the list is shown'); time.sleep(1.5); A.snap('d-list'); A('shuffle', 'on', '--app', 'midias'); A('repeat', 'all', '--app', 'midias'); time.sleep(1.5); A.snap('d-list2'); s = A.play(); check(s.get('shuffle') and s.get('repeat') == 'all', 'shuffle and repeat from the command line'); A('connect', 'stop')
    finally: A.stop(); A.p and A.p.kill()
if __name__ == '__main__':
    for n, f in (('second', second), ('keep', keep), ('blip', blip), ('files', files), ('loud', loud), ('leave', leave), ('broken', broken), ('names', names)):
        if only is None or n in only: f()
    done()

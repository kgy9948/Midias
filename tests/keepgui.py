"""곡 손질 · 구간 되풀이 · 모두 멈춤 · 갈피를 보이지 않는 데스크톱의 진짜 창에서 눌러 봄.  python tests/keepgui.py"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from pc import *
def win(w, t): return wait(lambda: next((h for h in w.a.tops() if w.a.text(h) == t), None), 8)
A = Win('gui', 47950, [media('유리 바다', '파도수집가', 200, 50)])
def fields(h): return [k for k in A.a.kids(h) if 'EDIT' in cls(k).upper()]
import ctypes
def cls(h): b = ctypes.create_unicode_buffer(200); ctypes.windll.user32.GetClassNameW(ctypes.c_void_p(h), b, 200); return b.value
def menu(name):
    """카드의 ⋯ → 이름이 맞는 창이 열릴 때까지 차례로 눌러 봄"""
    more = next(k for k in A.a.kids(A.top()) if A.a.rect(k)[2] < 60 and A.a.text(k) == '더 보기') if any(A.a.text(k) == '더 보기' for k in A.a.kids(A.top())) else None
    if not more: cards = [k for k in A.a.kids(A.top()) if 30 <= A.a.rect(k)[2] <= 60 and A.a.rect(k)[2] == A.a.rect(k)[3]]; more = max(cards, key=lambda k: A.a.rect(k)[0])
    for y in range(12, 420, 24):
        main = A.top(); A.a.click(more); time.sleep(.5); m = [x for x in A.a.tops() if x != main]
        if not m: return None
        h = A.a.rect(m[0])[3]
        if y > h: return None
        if y == 12: A.a.shot(m[0], os.path.join(WORK, 'k-menu.png'))
        A.a.click(m[0], 60, y); time.sleep(.6); w = [x for x in A.a.tops() if x != main]; t = [A.a.text(x) for x in w]
        if name in t: return w[t.index(name)]
        for x in w: A.a.close(x)
        time.sleep(.4)
try:
    A.start(); print('everything quiet'); A.a.btn('모두 멈춤', top=A.top()); check(wait(lambda: not A.play()['play'], 6), 'paused'); check(A.a.find('멈춘 음악 다시 재생', top=A.top()), 'the button offers the way back'); A.snap('k-hush'); A.a.btn('멈춘 음악 다시 재생', top=A.top()); check(wait(lambda: A.play()['play'], 6), 'plays again')
    print('touch-up'); h = menu('곡 손질'); check(h, 'opens from the menu')
    if h:
        f = sorted(fields(h), key=lambda k: A.a.rect(k)[1]); A.a.shot(h, os.path.join(WORK, 'k-song.png')); check(len(f) == 2, '%d boxes' % len(f)); A.a.edit(f[0], '0:07'); A.a.edit(f[1], '3:10'); A.a.btn('저장', top=h); s = wait(lambda: A('songs')['songs'], 5); check(s and s[0]['song'].get('from') == 7 and s[0]['song'].get('to') == 190, 'saved ' + str(s and s[0]['song']))
    print('a part'); h = menu('구간 되풀이'); check(h, 'opens')
    if h: f = sorted(fields(h), key=lambda k: A.a.rect(k)[1]); A.a.edit(f[0], '1:00'); A.a.edit(f[1], '1:04'); A.a.btn('되풀이', top=h); check(wait(lambda: A.play().get('loop') == [60, 64], 5), 'repeats'); time.sleep(1); A.snap('k-loop'); A('loop', 'off')
    print('bookmark'); A('mark', '메모'); A.a.btn('오늘의 줄', top=A.top()); time.sleep(1.5); A.snap('k-marks'); check('여기서 이어 듣기' in A.texts(), 'listed'); check('오류' not in A.log(), 'log is clean')
finally: A.stop(); A.p and A.p.kill()
done()

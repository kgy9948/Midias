"""가사 창 아래 단추로 싱크 맞추기 (곡 · 장치마다 기억, 다시 켜도 그대로) + 화면 찍기.  python tests/lyrgui.py [en] [light]"""
import os, sys, time, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from pc import *
en = 'en' in sys.argv; tag = ('en' if en else 'ko') + ('-light' if 'light' in sys.argv else '-dark'); NAME = 'Lyrics' if en else '가사'
SONG = ['창문을 열면 새벽이 와요', '아직 불 켜진 골목 끝에', '천천히 걸어도 괜찮아', '', '느린 계절이 지나가고', '우리는 같은 노래를 듣죠', '조금 늦어도 괜찮아', '여기서 기다릴게요'] * 4
def files(d, th):
    os.makedirs(os.path.join(d, 'data', 'lyrics'), exist_ok=True); f = os.path.join(d, 'data', 'settings.json')
    if not os.path.exists(f): json.dump({'firstrun.done': True, 'boot': False, 'boot.anim': False, 'lang': 'en' if en else 'ko', 'theme': th}, open(f, 'w'))
    for t, n in (('새벽 산책', 6.5), ('유리 바다', 4)): open(os.path.join(d, 'data', 'lyrics', t + '.lrc'), 'w', encoding='utf8').write('\n'.join('[%02d:%05.2f]%s' % (i * n // 60, i * n % 60, x) for i, x in enumerate(SONG)))
class L(Win):
    def open(s): s('lyrics', 'show'); s.h = wait(lambda: next((h for h in s.a.tops() if s.a.text(h) == NAME), None), 8); time.sleep(.8); s.b = sorted((s.a.rect(k)[0], k) for k in s.a.kids(s.h) if s.a.rect(k)[2] == s.a.rect(k)[3])
    def ms(s, k='song_ms'): return s('lyrics')[k]
    def shot(s, n): s.a.shot(s.h, os.path.join(WORK, 'lyrgui-%s-%s.png' % (n, tag)))
if __name__ == '__main__':
    A = L('lyrgui', 47990, [media('새벽 산책', '나무그늘', 214, 27)]); files(A.dir, 'light' if 'light' in sys.argv else 'dark')
    try:
        A.start('en' if en else 'ko'); A.open(); check(len(A.b) == 3, 'three buttons'); less, more, menu = (k for _, k in A.b); r = A('lyrics'); check(r['found'] and r['synced'] and r['line'] and r['song_ms'] == 0, 'cli: ' + str(r['line'])); A.shot('plain')
        for _ in range(3): A.a.click(more)
        check(A.ms() == 300, '3 x later = %s' % A.ms()); p = A('lyrics')['position']; q = A.play()['pos']; check(.25 < q - p < .75, 'lyrics position is behind by it (%.2f with the call between)' % (q - p)); A.a.click(less); check(A.ms() == 200, 'earlier'); time.sleep(.3); A.shot('song')
        check(A('output', '헤드폰').get('ok'), 'other output'); check(A('lyrics', 'offset', '-150', '--output')['output_ms'] == -150 and A('lyrics')['song_ms'] == 200, 'its own value'); A('output', '스피커'); check(wait(lambda: A.ms('output_ms') == 0, 5), 'speaker unchanged'); A('output', '헤드폰'); check(wait(lambda: A.ms('output_ms') == -150, 5), 'headphones remembered'); time.sleep(.5); A.shot('both')
        n = len(A.a.tops()); A.a.click(menu); time.sleep(.6); m = [h for h in A.a.tops() if h != A.h and A.a.rect(h)[2] < 900 and A.a.text(h) != 'Midias']; print('   menu windows', [(A.a.rect(h), A.a.cls(h)[:30]) for h in m]); m and A.a.shot(m[0], os.path.join(WORK, 'lyrgui-menu-%s.png' % tag))
        check('오류' not in A.log(), 'log clean'); A('quit'); A.p.wait(8); check(json.load(open(os.path.join(A.dir, 'data', 'lyrics-sync.json'), encoding='utf8')), 'saved'); A.start(); check(A.ms() == 200, 'still there after a restart'); A('lyrics', 'offset', 'reset'); check(A.ms() == 0, 'reset'); print(A.log()[-300:])
    finally:
        A.stop()
        if A.p: A.p.kill()
    done()

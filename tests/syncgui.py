"""완벽한 싱크 카드: 단추로 ±1 ms · 재기 · 딸깍 · 듣는 동안 맞추기 (보이지 않는 데스크톱, 가짜 마이크) + 화면.  python tests/syncgui.py [en] [light]"""
import os, sys, time, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pairgui import Win; from pc import *
en = 'en' in sys.argv; light = 'light' in sys.argv; tag = ('en' if en else 'ko') + ('-light' if light else '-dark'); t = lambda k, e: e if en else k
sk = lambda n: os.path.join(WORK, n, 'sink'); mic = {'MIDIAS_TEST_MIC': f"{sk('syncgui')}|0|.8;{sk('kitchen')}|0|.5", 'MIDIAS_TEST_ROOM': '0.01:0.6:100', 'MIDIAS_TEST_HIDDEN': '12'}
A = Win('syncgui', 47990, [media('새벽 산책', '나무그늘', 214, 27)], hi=[47971], extra=mic); B = Pc('kitchen', 47970, clock='700:40', hi=[47991], extra={'MIDIAS_TEST_HIDDEN': '7,183.4'})
def conf(d): os.makedirs(os.path.join(d, 'data'), exist_ok=True); json.dump({'firstrun.done': True, 'boot': False, 'boot.anim': False, 'lang': 'en' if en else 'ko', 'theme': 'light' if light else 'dark', 'lab.sync': True}, open(os.path.join(d, 'data', 'settings.json'), 'w'))
def m(): return next(x for x in A('connect', 'status')['connect']['members'] if x['name'] == 'kitchen')
def has(s): return any(s in x for x in A.texts())
try:
    conf(A.dir); conf(B.dir); A.start(); B.start(); B('pair', '127.0.0.1:47990', '--code', A('pair', 'show')['code']); B('output', '헤드폰'); time.sleep(1); check(A('connect', 'start', '--tone').get('ok'), 'started'); wait(lambda: m()['playing']); A.page(65); time.sleep(1.5)
    check(has(t('아직 재지 않음', 'Not measured yet')), 'the card is there'); plus = [h for h in A.a.kids(A.top()) if A.a.text(h) == '+']; check(len(plus) == 2, 'a pair of buttons per device'); A.a.click(plus[1]); A.a.click(plus[1]); check(wait(lambda: m()['offset'] == 2, 5), '+ + moves 2 ms'); A.a.click(next(h for h in A.a.kids(A.top()) if A.a.text(h) == '−' and abs(A.a.rect(h)[1] - A.a.rect(plus[1])[1]) < 9)); check(wait(lambda: m()['offset'] == 1, 5), '− takes one back')
    A.a.btn(t('딸깍 소리로 견주기', 'Compare with clicks')); check(wait(lambda: A('connect', 'status')['connect']['clicks'], 5) and wait(lambda: has(t('딸깍 소리 멈추기', 'Stop the clicks')), 5), 'clicks run'); A.a.btn(t('딸깍 소리 멈추기', 'Stop the clicks')); check(wait(lambda: not A('connect', 'status')['connect']['clicks'], 5), 'and stop')
    time.sleep(6); A('connect', 'calibrate'); check(abs(m()['offset'] - 171) < 3 and abs(m()['left']) < 1, 'measured %s ms, %s left' % (m()['offset'], m()['left'])); A.a.click(next(h for h in A.a.kids(A.top()) if A.a.text(h).startswith(t('듣는 동안 마이크로', 'Keep correcting')))); check(wait(lambda: A('connect', 'status')['connect']['watch'], 5), 'the switch turns the microphone on'); check(wait(lambda: has(t('마이크로 듣고 있습니다', 'Listening by microphone')), 60), 'results come in'); A.snap('syncgui-' + tag); print(A.texts())
    A('connect', 'stop'); check(wait(lambda: not has(t('딸깍', 'clicks')), 5), 'card gone at the end'); A.page(210); time.sleep(1); A.snap('syncset-' + tag); check('오류' not in A.log() + B.log(), 'logs clean')
finally: A.stop(); B.stop()
done()

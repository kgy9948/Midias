"""폰의 곡 손질 · 갈피 · 구간 되풀이 · 모두 멈춤 · 밤 소리 한도 (에뮬레이터, 시험용 플레이어). 환경 변수는 tests/phone.py 와 같음 (디버그판만)"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import phone as ph; from phone import *
A = Pc('desk', 47870, [media('유리 바다', '파도수집가', yt='aaaaaaaaaa1')])
def front(): sh(f'am start -n {PKG}/com.namulabs.midias.MainActivity'); time.sleep(2.5)
def up(n=1): [sh('input swipe 540 1700 540 700 250') or time.sleep(.8) for _ in range(n)]
try:
    sh('input keyevent 224; wm dismiss-keyguard'); setup(); A.start(); sh('logcat -c -b crash'); seed(); check(ready(), 'opens')
    link = A('pair', 'show')['link'].replace('127.0.0.1', '10.0.2.2'); sh(f"am start -a android.intent.action.VIEW -d '{link}' {PKG}"); wait(lambda: any('연결할까요' in e[0] for e in ui()), 90, 1); tap('연결', last=True); check(wait(lambda: (phone(A) or {}).get('online'), 90), 'paired'); d = phone(A)['id']
    sh('am start -n com.namulabs.testplayer/.Main'); check(wait(lambda: (pplay(A) or {}).get('play'), 30), 'plays'); check({'keep', 'loop'} <= set(phone(A)['state']['feat']), 'knows the new functions'); first = pplay(A)['tr']['title']
    print('a part, asked by the PC'); r = A('loop', '60', '63', '--device', d); check(r.get('ok') and wait(lambda: pplay(A).get('loop') == [60, 63], 10), 'on ' + str(r.get('error'))); s = [pplay(A)['pos'] for _ in range(24) if not time.sleep(.3)]; check(min(s) > 59 and max(s) < 64.5 and sum(b < a - 1 for a, b in zip(s, s[1:])) >= 2, 'goes round %.1f to %.1f' % (min(s), max(s))); front(); shot('k-now'); check(any('되풀이' in e[0] for e in ui()), 'shown on the phone'); A('loop', 'off', '--device', d); check(wait(lambda: not pplay(A).get('loop'), 8), 'off')
    print('song notes'); p = pplay(A)['pos']; r = A('song', 'end', str(int(p) + 12), '--device', d); check(r.get('ok'), 'end set on the PC ' + str(r)); check(wait(lambda: pplay(A)['tr']['title'] != first, 30), 'the phone goes on by itself: ' + pplay(A)['tr']['title']); second = pplay(A)['tr']['title']; A('song', 'skip', '--device', d); check(wait(lambda: pplay(A)['tr']['title'] != second, 20), 'skipped: ' + pplay(A)['tr']['title'])
    print('by hand on the phone'); front(); tap('더 보기'); time.sleep(.8); shot('k-menu'); tap('곡 손질'); time.sleep(1); shot('k-song'); check(any('여기부터 시작' in e[0] for e in ui()), 'dialog'); tap('지금 자리'); tap('저장', last=True); check(wait(lambda: len(A('songs')['songs']) == 3, 15), 'reaches the PC ' + str([x['text'] for x in A('songs')['songs']]))
    front(); tap('더 보기'); time.sleep(.8); tap('갈피 꽂기'); time.sleep(1); tap('꽂기', last=True); check(wait(lambda: len(A('marks')['marks']) == 1, 15), 'bookmark reaches the PC'); A('mark', 'from the PC'); front(); tap('갈피'); time.sleep(1.5); shot('k-marks'); check(any('from the PC' in e[0] for e in ui()), 'and the other way'); sh('input keyevent 4'); time.sleep(1)
    print('everything quiet'); A('play'); A('play', '--device', d); time.sleep(2); front(); tap('모두 멈춤'); check(wait(lambda: not A.play()['play'] and not pplay(A)['play'], 20), 'both stop'); tap('멈춘 음악 다시 재생'); check(wait(lambda: A.play()['play'] and pplay(A)['play'], 20), 'both again')
    print('night limit'); A('volume', '90', '--device', d); time.sleep(3); r = A('limit', '30', '0-0', '--device', d); check(r.get('ok') and wait(lambda: phone(A)['state']['vol'] <= 34, 60, 1), 'down to %s' % phone(A)['state']['vol']); A('volume', '90', '--device', d); time.sleep(3); check(phone(A)['state']['vol'] <= 34, 'nobody gets above it: %s' % phone(A)['state']['vol']); A('limit', 'off', '--device', d)
    front(); tap('설정', last=True); [up() for _ in range(3)]; shot('k-set'); l = log(); check('FATAL' not in l and '앱 멈춤' not in l, 'no crash')
finally:
    A.stop(); [adb('emu', 'redir', 'del', f'{k}:{PORT}') for k in ('tcp', 'udp')]
done()

"""완벽한 싱크, PC ↔ 폰(에뮬레이터): 마이크 허락 · ±1 ms · 딸깍 · 장치 이름. 에뮬레이터에는 방 소리가 없으므로 재는 값 자체는 perfect.py 와 단위 시험에서 봄.  환경 변수는 phone.py 와 같음"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from phone import *
A = Pc('desk', 47670, [media('유리 바다', '파도수집가', yt='aaaaaaaaaa1')]); m = lambda: next((x for x in (A('connect', 'status').get('connect') or {}).get('members', []) if x['kind'] == 'phone'), None)
try:
    setup(); sh('svc wifi enable; svc data disable'); check(wait(lambda: sh('ping -c 1 -W 2 10.0.2.2').find('1 received') > 0, 40), 'the network has settled'); wait(lambda: float(sh('cat /proc/loadavg').split()[0]) < 5, 150, 5); time.sleep(5)      # 막 켜진 에뮬레이터는 1~2분 뒤 5G → Wi-Fi 로 옮기며 연결을 끊음
    f = os.path.join(A.dir, 'data'); os.makedirs(f, exist_ok=True); json.dump({'lab.sync': True}, open(os.path.join(f, 'settings.json'), 'w')); A.start(); sh('logcat -c -b crash'); sh(f'am start -n {PKG}/com.namulabs.midias.MainActivity'); time.sleep(5); wait(lambda: any('건너뛰기' in e[0] for e in ui()), 25, .5); tap('건너뛰기')
    link = A('pair', 'show')['link'].replace('127.0.0.1', '10.0.2.2')
    for _ in range(4):      # 막 켜진 에뮬레이터는 창이 늦게 뜸
        sh(f"am start -a android.intent.action.VIEW -d '{link}' {PKG}"); time.sleep(4); tap('연결', last=True, must=False)
        if wait(lambda: (phone(A) or {}).get('online'), 12): break
    check((phone(A) or {}).get('online'), 'paired'); d = phone(A)['id']; check(A('connect', 'start', '--tone', '--to', d).get('ok') and wait(lambda: (m() or {}).get('playing'), 20), 'phone plays'); time.sleep(8)
    r = A('connect', 'calibrate', '--mic', d); check(r.get('error') == 'mic-off', 'the phone keeps its microphone shut until Labs is on: ' + str(r.get('message')))
    tap('설정', last=True); [sh('input swipe 500 1700 500 300 200') for _ in range(9)]; time.sleep(1); tap('완벽한 싱크'); time.sleep(1); shot('sync-lab'); tap('MusiConnect', last=True); time.sleep(1.5); o = m()['offset']; tap('1 ms 앞당기기'); tap('1 ms 앞당기기'); check(wait(lambda: m()['offset'] == o + 2, 6), '+ + on the phone reaches the PC'); tap('1 ms 늦추기'); check(wait(lambda: m()['offset'] == o + 1, 6), 'and − too'); print('  output', m()['out'], 'error', m()['err']); check((m()['out'] or '').split('|')[0] in ('speaker', 'head', 'bt', 'usb', 'hdmi'), 'output is told')
    check(A('connect', 'clicks', 'on').get('ok'), 'clicks'); time.sleep(5); A('connect', 'clicks', 'off'); check(m()['playing'] or wait(lambda: m()['playing'], 5), 'music is back'); t = time.time(); r = A('connect', 'calibrate', '--mic', d); check(r.get('error') == 'quiet', 'the phone listened for %.0f s and honestly heard nothing: %s' % (time.time() - t, r.get('error')))
    A('connect', 'watch', '--mic', d); time.sleep(25); shot('sync-guest'); s = A('connect', 'status')['connect']; check(s['watch'] == d and not s['watch_error'], 'keeps listening ' + str(s['watch_error'])); check(m()['offset'] == o + 1, 'silence moves nothing'); check(any('마이크를 쓰고' in e[0] for e in ui()), 'the phone says its microphone is on'); A('connect', 'watch', 'off'); check(wait(lambda: not any('마이크를 쓰고' in e[0] for e in ui()), 8), 'and off')
    x = m(); check(abs(x['err']) < 3, 'still in sync (%s ms)' % x['err']); A('connect', 'stop'); l = log(); print(l[-900:]); check('FATAL' not in l and '앱 멈춤' not in l, 'no crash')
finally: A.stop()
done()

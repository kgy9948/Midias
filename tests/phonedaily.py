"""폰의 날마다 쓰는 길: 이어폰이 빠질 때 · 알림을 막아 둔 폰 · 잠깐 끊긴 폰 · 회전. 환경 변수는 tests/phone.py 와 같음 (디버그판만)"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from phone import *
A = Pc('desk', 47870, [media('유리 바다', '파도수집가', yt='aaaaaaaaaa1')])
def guest(): return next((m for m in ((A('connect', 'status').get('connect') or {}).get('members') or []) if not m.get('note') and m['kind'] in ('phone', 'tablet')), None)
def front():
    for _ in range(5):
        sh(f'am start -n {PKG}/com.namulabs.midias.MainActivity'); time.sleep(2.5)
        if PKG + '/' in sh('dumpsys activity activities | grep -i topResumed'): return
try:
    sh('input keyevent 224; wm dismiss-keyguard; svc wifi enable; svc data enable; appops reset ' + PKG); setup(); A.start(); sh('logcat -c -b crash')
    seed(); front(); check(wait(lambda: any('지금 재생' in e[0] for e in ui()), 90, 1), 'opens')
    link = A('pair', 'show')['link'].replace('127.0.0.1', '10.0.2.2'); sh(f"am start -a android.intent.action.VIEW -d '{link}' {PKG}"); wait(lambda: any('연결할까요' in e[0] for e in ui()), 40, 1); tap('연결', last=True); check(wait(lambda: (phone(A) or {}).get('online'), 60), 'paired'); d = phone(A)['id']
    print('headphones come off'); r = A('connect', 'start', '--tone', '--to', 'all'); check(r.get('ok') and wait(lambda: (guest() or {}).get('playing'), 25), 'the phone listens along'); sh(f'am broadcast -a {PKG}.NOISY -p {PKG}'); check(wait(lambda: (guest() or {}).get('playing') is False, 6), 'silent once they are off'); front(); tap('MusiConnect', last=True); time.sleep(1); shot('off'); check(any('이어폰이 빠져' in e[0] for e in ui()), 'and says why'); tap('다시 듣기'); check(wait(lambda: (guest() or {}).get('playing'), 8), 'goes on when asked')
    print('drops out for a moment'); sh('svc wifi disable; svc data disable'); time.sleep(6); sh('svc wifi enable; svc data enable'); t = time.time(); ok = wait(lambda: (guest() or {}).get('playing') and (guest() or {}).get('state') == 'on' and (phone(A) or {}).get('online') and A('pause', '--device', d).get('error') != 'timeout', 90, 1); check(ok, 'back and listening after %.0f s' % (time.time() - t)); time.sleep(3); check((guest() or {}).get('playing'), 'and stays'); A('connect', 'stop')
    print('rotation'); front(); tap('기기', last=True); tap('주소와 코드로'); f = [e for e in ui() if '주소 (예' in e[0]][0]; sh(f'input tap {(f[1] + f[3]) // 2} {(f[2] + f[4]) // 2}'); time.sleep(.8); sh('input text 10.9.8.7'); sh('settings put system accelerometer_rotation 0; settings put system user_rotation 1'); time.sleep(2.5); shot('land'); check(any('10.9.8.7' in e[0] for e in ui()), 'typed address survives turning the phone'); sh('settings put system user_rotation 0'); time.sleep(2); tap('취소', last=True)
    print('notifications blocked'); sh('input keyevent KEYCODE_HOME'); sh(f'appops set {PKG} SYSTEM_ALERT_WINDOW deny; pm revoke {PKG} android.permission.POST_NOTIFICATIONS'); front(); sh('input keyevent KEYCODE_HOME'); wait(lambda: (phone(A) or {}).get('online'), 60); wait(lambda: PKG + '/' not in sh('dumpsys activity activities | grep -i topResumed'), 20); time.sleep(12); print('  ', sh(f'appops get {PKG} SYSTEM_ALERT_WINDOW'), ((phone(A) or {}).get('state') or {}).get('open')); t = time.time(); r = A('open', 'https://music.youtube.com/watch?v=aaaaaaaaaa2', '--device', d); check(r.get('error') == 'denied' and time.time() - t < 15, 'told at once: %s after %.0f s' % (r.get('error'), time.time() - t))
    l = log(); check('앱 멈춤' not in l and 'FATAL' not in l, 'no crash'); print(l[-600:])
finally: A.stop()
done()

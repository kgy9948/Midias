"""같은 네트워크의 모르는 사람이 폰의 Midias 를 끄거나 막을 수 있는지 (tests/attack.py 의 문 두드리기를 에뮬레이터에). 환경 변수는 tests/phone.py 와 같음 (디버그판만)"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from phone import *; from attack import door
def pid(): return sh('pidof ' + PKG)
try:
    sh('input keyevent 224; wm dismiss-keyguard'); setup(); sh('logcat -c -b crash'); seed(); adb('emu', 'redir', 'add', f'udp:{PORT + 1}:47641'); check(ready(), 'opens'); time.sleep(3)
    last = [pid()]
    def alive(what):
        time.sleep(1); p = pid(); ok = p != '' and p == last[0]; check(ok, what + ('' if ok else f': the app is GONE ({last[0]} -> {p})'))
        if not ok: print(sh('logcat -d -b crash | grep -E "FATAL|Error|Exception" | head -3')); ready(); time.sleep(3); last[0] = pid()
    door(PORT, PORT + 1, alive, lambda: int((sh(f'dumpsys meminfo {PKG} | grep -m1 TOTAL').split() or [0, 0])[1]) >> 10 if pid() else 0)
    l = log(); check('FATAL' not in l, 'no crash recorded')
finally: [adb('emu', 'redir', 'del', x) for x in (f'tcp:{PORT}', f'udp:{PORT}', f'udp:{PORT + 1}')]
done()

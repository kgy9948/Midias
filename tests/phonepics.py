"""설명서에 쓸 폰 · 태블릿 화면 찍기 (지어낸 곡과 이름). 환경 변수는 tests/phone.py 와 같음 → MIDIAS_WORK/phone/p-*.png"""
import os, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from phone import *
from PIL import Image, ImageDraw
def cover(f, a, b):
    i = Image.new('RGB', (300, 300)); d = ImageDraw.Draw(i)
    for y in range(300): d.line((0, y, 300, y), tuple(int(a[k] + (b[k] - a[k]) * y / 300) for k in range(3)))
    for k in range(9): h = 40 + k * 53 % 130; d.rounded_rectangle((34 + k * 27, 150 - h // 2, 49 + k * 27, 150 + h // 2), 7, fill=(255, 255, 255) if k % 2 == 0 else tuple(x // 2 for x in b))
    i.save(f); return f
os.makedirs(WORK, exist_ok=True); m = media('새벽 산책', '나무그늘', 214, 73, yt='aaaaaaaaaa1'); m['tr']['album'] = '느린 계절'; m['name'] = 'YouTube Music (Chrome)'; m['artfile'] = cover(os.path.join(WORK, 'c1.png'), (245, 158, 110), (96, 66, 140))
A = Pc('desk', 47770, [m]); A.env['MIDIAS_TEST_NAME'] = '서재 PC'
try:
    sh('input keyevent 224; wm dismiss-keyguard'); sh("settings put global device_name '내 폰'"); setup(); sh("settings put global sysui_demo_allowed 1; am broadcast -a com.android.systemui.demo -e command enter; am broadcast -a com.android.systemui.demo -e command clock -e hhmm 2310; am broadcast -a com.android.systemui.demo -e command notifications -e visible false; am broadcast -a com.android.systemui.demo -e command network -e wifi show -e level 4 -e mobile hide; am broadcast -a com.android.systemui.demo -e command battery -e level 80 -e plugged false")
    A.start(); sh(f'am start -n {PKG}/com.namulabs.midias.MainActivity'); time.sleep(5); wait(lambda: any('건너뛰기' in e[0] for e in ui()), 25, .5); tap('건너뛰기'); link = A('pair', 'show')['link'].replace('127.0.0.1', '10.0.2.2'); sh(f"am start -a android.intent.action.VIEW -d '{link}' {PKG}"); time.sleep(1.5); tap('연결', last=True); check(wait(lambda: (phone(A) or {}).get('online'), 15), 'paired'); time.sleep(4.5)
    tap('기기', last=True); time.sleep(1); shot('p-pair-light'); sh('cmd uimode night yes'); time.sleep(1.5); tap('지금 재생', last=True); d = phone(A)['id']; A('seek', '73'); A('night', '30', '--to', 'this,' + d); time.sleep(5); shot('p-now-dark')
    A('night', 'off'); r = A('connect', 'start', '--tone', '--to', 'all'); wait(lambda: A('connect', 'dj', d).get('ok'), 10); sh('cmd uimode night no'); time.sleep(2); tap('MusiConnect'); time.sleep(3); shot('p-connect'); sh('cmd locale set-app-locales ' + PKG + ' --locales en-US'); time.sleep(3); tap('MusiConnect'); time.sleep(2); shot('p-connect-en'); A('connect', 'stop'); sh('cmd locale set-app-locales ' + PKG + ' --locales ko-KR; cmd uimode night yes; wm size 1280x800; wm density 160'); time.sleep(3); tap('지금 재생'); time.sleep(2); shot('p-tablet'); sh('wm size reset; wm density reset; cmd uimode night no; am broadcast -a com.android.systemui.demo -e command exit')
finally: A.stop()
done()

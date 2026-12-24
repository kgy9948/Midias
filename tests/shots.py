"""예시 화면(지어낸 곡)을 보이지 않는 데스크톱에서 찍기.  python tests/shots.py <앱 폴더> <나올 폴더> [ko|en] [페이지,…] [firstrun]"""
import os, shutil, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gui import App
src, out = (os.path.abspath(x) for x in sys.argv[1:3]); lang = sys.argv[3] if len(sys.argv) > 3 else 'ko'; pages = sys.argv[4] if len(sys.argv) > 4 else 'now,connect,devices,history,settings'
os.makedirs(out, exist_ok=True); d = os.path.join(out, 'app'); shutil.rmtree(d, True); shutil.copytree(src, d, ignore=shutil.ignore_patterns('data')); open(os.path.join(d, 'portable.txt'), 'w').close(); os.environ['NOWKIT_SHOT_PRINT'] = '1'
for args in ([f'--shot-firstrun "{out}"'] if 'firstrun' in sys.argv else [f'--shot "{out}" {pages} --dlg']):
    a = App(os.path.join(d, 'Midias.exe'), d, args + (' --en' if lang == 'en' else '') + ' ' + os.environ.get('SHOT_ARGS', '')); a.p.wait(150)
    if a.p.poll() is None: a.p.kill(); print('timeout')
log = os.path.join(d, 'data', 'log.txt'); print(open(log, encoding='utf-8-sig').read()[-1500:] if os.path.exists(log) else 'no log'); shutil.rmtree(d, True); print(sorted(os.listdir(out)))

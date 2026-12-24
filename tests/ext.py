"""브라우저 확장 프로그램 흉내: 탭이 말하는 위치 · 속도 · 광고 멈춤이 앱에 그대로 나타나는지"""
import base64, json, os, socket, struct, subprocess, sys, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pc import *
class Ws:
    def __init__(s, port):
        s.s = socket.create_connection(('127.0.0.1', port)); s.s.sendall(('GET /ext HTTP/1.1\r\nHost: 127.0.0.1:%d\r\nOrigin: chrome-extension://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: %s\r\n\r\n' % (port, base64.b64encode(os.urandom(16)).decode())).encode()); b = b''
        while b'\r\n\r\n' not in b: b += s.s.recv(1)
        assert b'101' in b, b
    def send(s, o): b = json.dumps(o).encode(); m = os.urandom(4); s.s.sendall(bytes([0x81]) + (bytes([0x80 | len(b)]) if len(b) < 126 else bytes([0xfe]) + struct.pack('>H', len(b))) + m + bytes(c ^ m[i % 4] for i, c in enumerate(b)))
if __name__ == '__main__':
    check(subprocess.run(['node', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'ext-page.js')]).returncode == 0, 'page script'); A = Pc('extpc', 47980, [media('유리 바다', '파도수집가', pos=50)]); os.makedirs(os.path.join(A.dir, 'data'), exist_ok=True); json.dump({'ext.token': 't' * 32}, open(os.path.join(A.dir, 'data', 'settings.json'), 'w'))
    try:
        A.start(); w = Ws(A.port); w.send({'t': 'hi', 'k': 't' * 32}); time.sleep(.3)
        tab = lambda pos, **k: w.send({'t': 'tab', 'tab': 5, 'music': True, 'queue': [], 'play': dict({'tr': {'title': '유리 바다', 'artist': '파도수집가', 'dur': 200, 'yt': 'abcdefghijk'}, 'pos': pos, 'play': True, 'rate': 1, 'can': []}, **k)})
        tab(20.); t = time.time(); time.sleep(1.5); a = time.time(); p = A.play(); b = time.time(); check(20 + a - t - .1 < p['pos'] < 20 + b - t + .1, 'position of the tab, not of Windows: %.2f' % p['pos'])
        w.send({'t': 'hold', 'tab': 5}); time.sleep(.3); x = A.play()['pos']; time.sleep(1.2); check(abs(A.play()['pos'] - x) < .001 and A.play()['hold'], 'an ad holds the position'); tab(23., rate=1.5); t = time.time(); time.sleep(2); a = time.time(); p = A.play(); b = time.time(); check(23 + (a - t) * 1.5 - .15 < p['pos'] < 23 + (b - t) * 1.5 + .15 and not p.get('hold'), 'then on, at 1.5x: %.2f' % p['pos'])
        tab(40., hold=True); time.sleep(.3); x = A.play()['pos']; time.sleep(1); check(A.play()['pos'] == x == 40, 'loading holds too')
    finally: A.stop()
    done()

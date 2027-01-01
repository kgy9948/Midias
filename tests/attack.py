"""모르는 사람이 프로그램을 끄거나 막을 수 있는지: 깊은 JSON · 말없이 매달린 연결 · 끝없는 머리글 · 브라우저 듣기 문 · 찾기 꾸러미 · 짝지은 기기가 보낸 깊은 JSON. 127.0.0.1 에서만.  python tests/attack.py"""
import base64, json, os, random, socket, struct, sys, threading, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pc import *; from stranger import hello, rd, web, b64, G
def quiet(f):
    try: return f()
    except (OSError, EOFError, ValueError): return None
def deep(n, pre='{"a":', ch='['): return (pre + ch * n).encode()
def mem(p):
    o = subprocess.run(['tasklist', '/FI', f'PID eq {p.pid}', '/FO', 'CSV', '/NH'], capture_output=True, creationflags=NOWIN).stdout.decode('utf-8', 'replace'); return int('0' + ''.join(c for c in o.rsplit('","', 1)[1] if c.isdigit())) >> 10
def ws(port, path='/ws', origin=None):
    s = socket.create_connection(('127.0.0.1', port), 5); s.settimeout(5); s.sendall((f'GET {path} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n' + (f'Origin: {origin}\r\n' if origin else '') + 'Upgrade: websocket\r\nSec-WebSocket-Key: YWJj\r\n\r\n').encode()); h = b''
    while b'\r\n\r\n' not in h: h += rd(s, 1)
    return s, h
def frame(b, op=1, fin=True): n = len(b); return bytes([(128 if fin else 0) | op]) + (bytes([128 | n]) if n < 126 else bytes([254]) + struct.pack('>H', n) if n < 65536 else bytes([255]) + struct.pack('>Q', n)) + b'\0' * 4 + b
def cut(x):
    x.settimeout(.2)
    try: return x.recv(1) == b''
    except TimeoutError: return False
    except OSError: return True
def held(port, n, tick=None, sec=0):
    """n 개를 열고 붙잡음 (tick: 가끔 한 바이트)"""
    S = []
    for _ in range(n):
        x = quiet(lambda: socket.create_connection(('127.0.0.1', port), 2))
        if x: S.append(x); quiet(lambda: x.sendall(b'MUS1'))
    e = time.time() + sec
    while time.time() < e:
        for x in S: quiet(lambda: x.sendall(tick))
        time.sleep(1)
    return S
def door(port, disc, alive, size):
    """아직 아무 말도 하지 않은 사람이 두드릴 수 있는 문 (PC 와 폰이 같음)"""
    for ch in '[', '{"a":':
        for n in (1000, 4000) if ch == '[' else (700,):
            def f():
                s = socket.create_connection(('127.0.0.1', port), 5); s.settimeout(5); b = deep(n, ch=ch)[:4096]; s.sendall(b'MUS1' + struct.pack('>H', len(b)) + b); s.recv(9); s.close()
            [quiet(f) for _ in range(3)]; alive(f'greeting nested {n} deep')
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as u:
        for n in (200, 1190): u.sendto(deep(n), ('127.0.0.1', disc))
    alive('search packet nested 1190 deep')
    quiet(lambda: web(port, 'GET / HTTP/1.1\r\nX: ' + 'a' * 200000)); quiet(lambda: web(port, 'GET \r\n\r\n')); quiet(lambda: web(port, 'GET /../../data/devices.json HTTP/1.1\r\n\r\n')); alive('odd web requests')
    # 매달린 연결: 한 기기가 문을 모두 차지해도 다른 기기는 들어와야 함
    m0 = size(); S = held(port, 300); t = time.time(); r = quiet(lambda: hello(port, 'auth')[1]); check(bool(r), f'300 silent connections: somebody else still gets in ({time.time() - t:.1f} s)'); check(size() - m0 < 60, f'memory +{size() - m0} MB'); [x.close() for x in S]; time.sleep(1)
    S = held(port, 60, b'\x0f', 1); [quiet(lambda: x.sendall(b'\x0f')) for x in S]; ok = None
    stop = threading.Event()
    def drip():
        while not stop.is_set():
            for x in S: quiet(lambda: x.sendall(b'{'))
            time.sleep(2)
    threading.Thread(target=drip, daemon=True).start(); t = time.time(); ok = wait(lambda: quiet(lambda: hello(port, 'auth')[1]), 35, 1); check(bool(ok), f'60 connections that send a byte now and then: somebody else gets in ({time.time() - t:.0f} s)'); time.sleep(max(0, 25 - (time.time() - t))); stop.set(); n = sum(cut(x) for x in S); check(n == 60, f'and {n} of 60 are cut off after 25 s'); [x.close() for x in S]; time.sleep(1)
def main():
    A = Pc('alpha', 47650, [media('유리 바다', '파도수집가')]); B = Pc('beta', 47660)
    def alive(what):
        time.sleep(.7); ok = A.p.poll() is None; check(ok, what + ('' if ok else ': the program is GONE, exit %x' % (A.p.returncode & 0xffffffff)))
        if not ok: A.start()
        return ok
    try:
        A.start(); P = at(47650)
        door(P, at(47651), alive, lambda: mem(A.p)); check(A('status').get('ok'), 'answers')
        # 짝지은 기기
        check(B.start() and B('pair', '127.0.0.1:47650', '--code', A('pair', 'show')['code']).get('ok'), 'paired'); aid = A('status')['devices'][0]['id']; bid = B('status')['devices'][0]['id']
        # 짝지은 기기의 번호를 흉내 내어 주소를 밀어냄 → 진짜 기기를 다시 찾을 수 있어야 함
        B.stop(); time.sleep(1)
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as u:
            for i in range(40): u.sendto(json.dumps({'app': 'midias', 't': 'here', 'id': bid, 'name': 'x', 'kind': 'pc', 'port': 1000 + i}).encode(), ('127.0.0.1', at(47651)))
        time.sleep(1); A('quit'); A.p.wait(10); ad = [o['addrs'] for o in json.load(open(os.path.join(A.dir, 'data', 'devices.json'), encoding='utf-8-sig'))]; A.start(); print('  addresses kept', ad); check(ad[0][0].endswith(':%d' % at(47660)) and len(ad[0]) <= 8, 'made-up search packets do not push out the address that worked')
        # 브라우저로 듣기를 켠 동안
        check(A('connect', 'start', '--tone').get('ok') and A('connect', 'web', 'on').get('ok'), 'listening in a browser is on'); check(b'200 OK' in web(P, 'GET /listen HTTP/1.1\r\nHost: x\r\n\r\n'), 'the page is there')
        def f(): s, h = ws(P); s.sendall(frame(deep(500000))); s.recv(9); s.close()
        quiet(f); alive('browser door: JSON nested 500000 deep, no token')
        if not A('connect', 'status').get('connect'): A('connect', 'start', '--tone'); A('connect', 'web', 'on')
        def f(): s, h = ws(P); [s.sendall(frame(b'x' * 60000, 1 if i == 0 else 0, False)) for i in range(200)]; s.close()
        quiet(f); alive('browser door: endless message')
        x = quiet(lambda: ws(P, origin='http://evil.example')); check(x is None or b'403' in x[1], 'another web page is turned away')
        S = [q for q in (quiet(lambda: ws(P)) for _ in range(60)) if q]; r = quiet(lambda: hello(P, 'auth')[1]); check(bool(r), f'{len(S)} browsers that never say who they are: devices still get in'); [q[0].close() for q in S]
        for i in range(300):
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as u: u.sendto(bytes([random.randrange(6)]) + os.urandom(random.randrange(1, 1400)), ('127.0.0.1', P))
        alive('junk sound packets'); check(A('connect', 'status').get('connect'), 'the session goes on'); check('처리되지' not in A.log() and '예기치' not in A.log(), 'log')
    finally: A.stop(); B.stop()
    done()
if __name__ == '__main__': main()

"""같은 네트워크의 모르는 사람이 할 수 있는 일: 짝짓기 · 엿듣기 · 흉내 · 다시 보내기. 실제 프로그램에 실제 소켓으로 (127.0.0.1 에서만)
   attack(port) 는 tests/phone.py 가 폰에도 씀"""
import base64, hashlib, hmac, os, socket, struct, sys, threading, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from pc import *
G = bytes.fromhex('6b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c2964fe342e2fe1a7f9b8ee7eb4a7c0f9e162bce33576b315ececbb6406837bf51f5')   # 곡선 위의 아무 점이면 됨
b64 = lambda b: base64.urlsafe_b64encode(b).rstrip(b'=').decode(); un = lambda s: base64.urlsafe_b64decode(s + '=' * (-len(s) % 4))
def rd(s, n):
    b = b''
    while len(b) < n:
        x = s.recv(n - len(b))
        if not x: raise EOFError
        b += x
    return b
def hello(port, mode, id='stranger-000001', **kw):
    s = socket.create_connection(('127.0.0.1', port), 5); s.settimeout(6); j = json.dumps(dict(v=1, id=id, name='x', kind='pc', ver='1', mode=mode, e=b64(G), n=b64(os.urandom(16)), **kw)).encode()
    s.sendall(b'MUS1' + struct.pack('>H', len(j)) + j); n, = struct.unpack('>H', rd(s, 2)); return s, json.loads(rd(s, n))
def leaks(r): return [k for k in r if k not in ('v', 'ok', 'id', 'name', 'kind', 'ver', 'e', 'n', 'p', 'err', 'num')]
# SPAKE2 거는 쪽 (src/Core/Pake.cs 와 같은 규칙을 따로 씀)
P = 0xffffffff00000001000000000000000000000000ffffffffffffffffffffffff; Q = 0xffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551
xy = lambda b: (int.from_bytes(b[:32], 'big'), int.from_bytes(b[32:], 'big')); raw = lambda p: p[0].to_bytes(32, 'big') + p[1].to_bytes(32, 'big')
def add(a, b):
    if a is None or b is None: return a or b
    if a[0] == b[0] and (a[1] + b[1]) % P == 0: return None
    l = (3 * a[0] * a[0] - 3) * pow(2 * a[1], -1, P) if a == b else (b[1] - a[1]) * pow(b[0] - a[0], -1, P); x = (l * l - a[0] - b[0]) % P; return x, (l * (a[0] - x) - a[1]) % P
def mul(k, p):
    r = None
    for c in bin(k)[2:]: r = add(r, r); r = add(r, p) if c == '1' else r
    return r
def lift(h): x = int(h[2:], 16); y = pow(x ** 3 - 3 * x + 0x5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b, (P + 1) // 4, P); return x, y if y % 2 == int(h[1]) % 2 else P - y
M, N = lift('02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f'), lift('03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49'); sha = lambda *b: hashlib.sha256(b''.join(b)).digest()
def back(s): n, = struct.unpack('>H', rd(s, 2)); return json.loads(rd(s, n))
class Guess:
    """코드 하나를 짚어 보는 연결. 인사까지 하고 멈춤 → prove() 로 답을 냄"""
    def __init__(g, port, code, i=0):
        w = int.from_bytes(sha(b'midias pake 1 ', code.encode()) + sha(b'midias pake 2 ', code.encode()), 'big') % Q; x = int.from_bytes(os.urandom(48), 'big') % Q; g.s = socket.create_connection(('127.0.0.1', port), 5); g.s.settimeout(15)
        ch = json.dumps(dict(v=1, id='stranger-%06d' % i, name='x', kind='pc', ver='1', mode='pake', e=b64(G), n=b64(os.urandom(16)), p=b64(raw(add(mul(x, xy(G)), mul(w, M)))))).encode(); g.s.sendall(b'MUS1' + struct.pack('>H', len(ch)) + ch); n, = struct.unpack('>H', rd(g.s, 2)); sh = rd(g.s, n); g.r = json.loads(sh)
        if g.r.get('ok'):
            k = mul(x, add(xy(un(g.r['p'])), (lambda p: (p[0], P - p[1]))(mul(w, N)))); psk = sha(b'midias pake key', w.to_bytes(32, 'big'), raw(k)); z = sha(un(g.r['e'])[:32])      # 내 ECDH 열쇠가 1 이라 (점 G) 공유 점 = 상대 점
            g.proof = hmac.new(psk, b'midias pake proof' + z + sha(ch, sh), hashlib.sha256).digest()
    def prove(g):
        try: g.s.sendall(g.proof); return back(g.s)
        except (OSError, EOFError): return {}
def web(port, req):
    with socket.create_connection(('127.0.0.1', port), 5) as s:
        s.settimeout(6); s.sendall(req.encode()); b = b''
        try:
            while x := s.recv(4096): b += x
        except OSError: pass
        return b
def attack(port, known_id, show):
    """show() = 지금 화면에 보이는 코드 (받기를 열어 둔 채로)"""
    s, r = hello(port, 'auth'); check(r.get('err') == 'unknown' and not leaks(r), 'unknown device refused'); s.close()
    for m in ('qr', 'guest'): s, r = hello(port, m, tid='0' * 16); check(r.get('err') == 'closed', m + ' with a made-up token refused'); s.close()
    s, r = hello(port, 'admin'); check(r.get('err') == 'proto', 'made-up mode refused'); s.close()
    if known_id:
        s, r = hello(port, 'auth', known_id); check(not leaks(r), 'posing as a paired device: nothing but the greeting'); s.sendall(struct.pack('>I', 40) + os.urandom(40))
        try: x = s.recv(4096)
        except OSError: x = b''
        check(x == b'', 'and cut off without the key'); s.close()
    for q in ('/', '/listen', '/ext', '/ws', '/status'): b = web(port, f'GET {q} HTTP/1.1\r\nHost: 127.0.0.1\r\nOrigin: http://evil.example\r\nUpgrade: websocket\r\nSec-WebSocket-Key: YWJj\r\n\r\n'); check(b == b'' or b.split(b' ')[1] in (b'404', b'403'), 'web ' + q + ' closed ' + b[:24].decode('ascii', 'replace'))
    code = show(); s, r = hello(port, 'pin'); check(r.get('err') == 'version', 'the old bit-by-bit way is gone'); s.close()
    gs = [Guess(port, '%06d' % ((int(code) + 1 + i) % 1000000), i) for i in range(20)]; check(all(g.r.get('ok') and not leaks(g.r) for g in gs), '20 connections that offer no proof'); [g.s.close() for g in gs]; check(show() == code, 'they change nothing: same code')
    gs = [Guess(port, '%06d' % ((int(code) + 1 + i) % 1000000), i) for i in range(18)] + [Guess(port, code, 99)]      # 마지막 하나는 맞는 코드: 막힌 뒤에는 그것도 안 됨
    out = [None] * 18; go = threading.Barrier(18)
    def one(i): go.wait(); out[i] = gs[i].prove()
    th = [threading.Thread(target=one, args=(i,)) for i in range(18)]; [t.start() for t in th]; [t.join() for t in th]; last = gs[-1].prove(); e = [o.get('err') for o in out]; [g.s.close() for g in gs]
    check(e.count('code') == 4 and e.count('locked') == 14 and not any(o.get('ok') or set(o) - {'v', 'ok', 'err', 'num'} for o in out), f'18 guesses at the same moment: {e.count("code")} told wrong, then locked, nothing else said ' + str([o for o in out if o.get('err') not in ('code', 'locked')])); check(last.get('err') == 'locked', 'after that even the right code is refused'); check(sorted(o['num'] for o in out if o.get('err') == 'code') == [1, 2, 3, 4], 'tries left are told')
    s, r = hello(port, 'pake', p=b64(G)); check(r.get('err') == 'locked' and 40 < r.get('num', 0) <= 60, 'locked, with the time left: %s s' % r.get('num')); s.close(); check(show() != code, 'and there is a new code')
class Tap:
    """두 기기 사이에 앉아 모두 적어 두는 사람"""
    def __init__(s, port, to):
        s.up = b''; s.all = b''; s.flip = False; s.l = socket.create_server(('127.0.0.1', port)); s.to = to; threading.Thread(target=s.run, daemon=True).start()
    def run(s):
        while True:
            try: c, _ = s.l.accept()
            except OSError: return
            d = socket.create_connection(('127.0.0.1', s.to)); s.up = b''
            for a, b, up in ((c, d, True), (d, c, False)): threading.Thread(target=s.pump, args=(a, b, up), daemon=True).start()
    def pump(s, a, b, up):
        try:
            while x := a.recv(65536):
                s.all += x
                if up: s.up += x
                if s.flip and len(x) > 30: x = x[:25] + bytes([x[25] ^ 1]) + x[26:]
                b.sendall(x)
        except OSError: pass
        for q in (a, b):
            try: q.close()
            except OSError: pass
if __name__ == '__main__':
    A = Pc('alpha', 47650, [media('유리 바다', '파도수집가', yt='abcdefghijk')]); B = Pc('beta', 47660, [media('다른 곡', '누구', play=False)])
    try:
        A.start(); B.start(); print('listening in'); t = Tap(at(47690), at(47650)); u = A('pair', 'show')['link'].replace(':%d' % at(47650), ':%d' % at(47690)); r = B('pair', u); check(r.get('ok'), 'paired through the tap ' + str(r.get('error'))); check(wait(lambda: B.play('alpha')), 'song arrives'); B('pause', '--device', 'alpha'); time.sleep(.5)
        key = u.split('k=')[1].split('&')[0]; check(len(t.all) > 500 and not any(x in t.all for x in ('유리 바다'.encode(), '파도수집가'.encode(), b'abcdefghijk', b'"key"', b'pause', key.encode(), un(key))), f'nothing readable in {len(t.all)} bytes')
        old = t.up; n = A.log().count('연결됨'); s = socket.create_connection(('127.0.0.1', at(47650))); s.sendall(old); time.sleep(1); s.close(); check(A.log().count('연결됨') == n, 'replaying the recorded pairing does nothing'); check(B('pair', u).get('error') == 'closed', 'the QR link works only once')
        t.flip = True; A('pause'); A('play'); check(wait(lambda: '연결 끊김: pc refused' in B.log() + A.log(), 8), 'changed bytes are noticed'); t.flip = False; check(wait(lambda: (A.dev('beta') or {}).get('online'), 30), 'and the devices find each other again')
        print('stranger'); bid = A.dev('beta')['id']; attack(at(47650), bid, lambda: A('pair', 'show')['code']); check(len(A('status')['devices']) == 2, 'nobody was added')
        for i in range(200):
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as x: x.sendto(os.urandom(i + 1), ('127.0.0.1', at(47650))); x.sendto(b'{"app":"midias","t":"hi","port":1,"id":' + os.urandom(20), ('127.0.0.1', at(47651)))
        check(A('status').get('ok') and A.play(), 'still fine after junk packets')
        for x in (A, B): check('오류' not in x.log(), x.name + ' log is clean')
    finally: A.stop(); B.stop()
    done()

"""시험용 음악 파일을 지어냄 (ffmpeg 필요). 1초마다 음 높이가 달라서(300 + 50·(초 % 40) Hz), 푼 소리만 보고 그 자리가 몇 초인지 알 수 있음.  python tests/makefiles.py <폴더>"""
import os, subprocess, sys
import numpy as np
D = os.path.abspath(sys.argv[1]); os.makedirs(D, exist_ok=True); R = 44100
def sound(sec, rate=R, noisy=True):
    t = np.arange(int(sec * rate)); s = t // rate; f = 300 + 50 * (s % 40); p = np.cumsum(f / rate) * 2 * np.pi; x = .3 * np.sin(p)
    if noisy: x = x + np.random.default_rng(1).normal(0, .12, len(t)) * ((s // 5) % 2)      # 5초씩 시끄럽게: 비트레이트가 크게 오르내림
    return (np.clip(np.stack([x, x], 1), -1, 1) * 32767).astype('<i2').tobytes()
def ff(name, data, *a, rate=R):
    p = os.path.join(D, name); os.makedirs(os.path.dirname(p), exist_ok=True); r = subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(rate), '-ac', '2', '-i', '-', *a, p], input=data, capture_output=True)
    if r.returncode: print('ffmpeg', name, r.stderr.decode()[-300:])
    return p
s60 = sound(60); s10 = sound(10, noisy=False)
ff('cbr.mp3', s60, '-b:a', '128k'); ff('vbr.mp3', s60, '-q:a', '4'); ff('vbr-noheader.mp3', s60, '-q:a', '4', '-write_xing', '0'); ff('aac.m4a', s60, '-b:a', '128k'); ff('raw.aac', s60, '-b:a', '128k'); ff('flac.flac', s60); ff('opus.opus', s60, '-b:a', '96k'); ff('vorbis.ogg', s60, '-c:a', 'libvorbis'); ff('wma.wma', s60, '-c:a', 'wmav2', '-b:a', '128k')
ff('mono8k.wav', s10, '-ar', '8000', '-ac', '1'); ff('24bit96k.flac', s10, '-ar', '96000', '-sample_fmt', 's32'); ff('surround.flac', s10, '-ac', '6'); ff('quad.wav', s10, '-ac', '4'); ff('192k.wav', s10, '-ar', '192000')
for n in ('50% #1 & [live] 100%25.mp3', '한글 이름 ♪ 日本語.mp3', ' 앞에 빈칸.mp3', ('긴 이름 ' * 24).strip() + '.mp3', '/'.join(['아주 깊은 폴더 이름'] * 22) + '/deep.mp3'):
    try: ff(n, s10, '-b:a', '128k')
    except OSError:
        p = '\\\\?\\' + os.path.join(D, n.replace('/', '\\')); os.makedirs(os.path.dirname(p), exist_ok=True); open(p, 'wb').write(open(os.path.join(D, 'cbr.mp3'), 'rb').read())
b = open(os.path.join(D, 'cbr.mp3'), 'rb').read(); w = lambda n, x: open(os.path.join(D, n), 'wb').write(x)
w('cut.mp3', b[:len(b) // 2]); w('hole.mp3', b[:300000] + bytes(200000) + b[500000:]); w('zero.mp3', b''); w('text.mp3', b'this is not music\n' * 500); w('garbage.flac', os.urandom(60000)); m = open(os.path.join(D, 'aac.m4a'), 'rb').read(); w('cut.m4a', m[:len(m) // 2]); w('justheader.wav', open(os.path.join(D, 'mono8k.wav'), 'rb').read()[:44])
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'lavfi', '-i', 'color=c=black:s=64x64:d=2', os.path.join(D, 'noaudio.mp4')])
def tagged(n, frames, v=3):
    out = b''
    for k, e in frames: out += k.encode() + len(e).to_bytes(4, 'big') + b'\0\0' + e
    z = len(out); w(n, b'ID3' + bytes([v, 0, 0]) + bytes([(z >> 21) & 127, (z >> 14) & 127, (z >> 7) & 127, z & 127]) + out + b[b.index(b'\xff\xfb'):])
u16 = lambda s: b'\x01' + s.encode('utf-16'); an = lambda s, c: b'\0' + s.encode(c)
tagged('tag-utf16.mp3', [('TIT2', u16('밤의 산책')), ('TPE1', u16('나무그늘'))]); tagged('tag-cp949.mp3', [('TIT2', an('밤의 산책', 'cp949')), ('TPE1', an('나무그늘', 'cp949'))]); tagged('tag-sjis.mp3', [('TIT2', an('さくらの歌', 'cp932')), ('TPE1', an('花の声', 'cp932'))]); tagged('tag-latin.mp3', [('TIT2', an('Café Été', 'latin1')), ('TPE1', an('Björk', 'latin1'))]); tagged('tag-huge.mp3', [('TIT2', b'\x01\xff'), ('TPE1', b'')])
if 'long' in sys.argv: ff('long.mp3', sound(3 * 3600, 22050, False), '-b:a', '48k', rate=22050)
print(len(os.listdir(D)), 'files')

// 암호 바탕: P-256 ECDH · HMAC-SHA256 · AES-256-GCM (.NET Framework 4.8 에는 AesGcm 이 없어 Windows CNG 를 직접 부름. PlayNow P2pCrypto 와 같은 코드)
// Android 쪽은 core/Crypto.kt 가 같은 규칙을 Java 표준 암호로 구현한다. 바꾸면 양쪽을 함께.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Midias
{
    public static class Cr
    {
        public static byte[] U(string s) => Encoding.UTF8.GetBytes(s);
        public static byte[] Rand(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        public static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (var h = new HMACSHA256(key))
            {
                foreach (var p in parts) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }
        public static byte[] Sha(params byte[][] parts)
        {
            using (var h = SHA256.Create())
            {
                foreach (var p in parts) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }
        public static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0;
        }
        public static string Hex(byte[] b, int n = -1) { var sb = new StringBuilder(); for (int i = 0; i < (n < 0 ? b.Length : n); i++) sb.Append(b[i].ToString("x2")); return sb.ToString(); }
        public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        public static byte[] UnB64(string s)
        {
            if (s == null) return null;
            try { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); } catch { return null; }
        }
        /// <summary>6자리 연결 코드 (고르게)</summary>
        public static int Code() { while (true) { var b = Rand(4); uint v = BitConverter.ToUInt32(b, 0); if (v < 4294000000u) return (int)(v % 1000000); } }
    }

#if LINUX
    /// <summary>한 번만 쓰는 P-256 열쇠 (리눅스: .NET 의 OpenSSL). 공개 값 = X||Y, 비밀 = SHA256(공유 점의 X)</summary>
    public sealed class Ecdh : IDisposable
    {
        readonly ECDiffieHellman _k = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); public readonly byte[] Pub;
        public Ecdh() { var q = _k.ExportParameters(false).Q; Pub = new byte[64]; q.X.CopyTo(Pub, 32 - q.X.Length); q.Y.CopyTo(Pub, 64 - q.Y.Length); }
        public byte[] Derive(byte[] other)
        {
            if (other == null || other.Length != 64) throw new CryptographicException("bad key");
            using var o = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = other[..32], Y = other[32..] } }); return _k.DeriveKeyFromHash(o.PublicKey, HashAlgorithmName.SHA256);   // OpenSSL 이 곡선 위의 점인지 검사
        }
        public void Dispose() => _k.Dispose();
    }
    /// <summary>AES-256-GCM. 한 객체를 여러 스레드가 쓰면 lock 으로 감쌀 것</summary>
    public sealed class Gcm : IDisposable
    {
        readonly AesGcm _g; public Gcm(byte[] key) { _g = new AesGcm(key, 16); }
        public void Encrypt(byte[] nonce, byte[] pt, int ptOff, int len, byte[] aad, int aadOff, int aadLen, byte[] outp, int outOff) => _g.Encrypt(nonce, pt.AsSpan(ptOff, len), outp.AsSpan(outOff, len), outp.AsSpan(outOff + len, 16), aadLen > 0 ? aad.AsSpan(aadOff, aadLen) : default);
        public bool Decrypt(byte[] nonce, byte[] ct, int ctOff, int ctLen, byte[] aad, int aadOff, int aadLen, byte[] pt, int ptOff)
        {
            int len = ctLen - 16; if (len < 0) return false; try { _g.Decrypt(nonce, ct.AsSpan(ctOff, len), ct.AsSpan(ctOff + len, 16), pt.AsSpan(ptOff, len), aadLen > 0 ? aad.AsSpan(aadOff, aadLen) : default); return true; } catch (CryptographicException) { return false; }
        }
        public void Dispose() => _g.Dispose();
    }
#else
    /// <summary>한 번만 쓰는 P-256 열쇠. 공개 값 = X||Y (64바이트), 비밀 = SHA256(공유 점의 X)</summary>
    public sealed class Ecdh : IDisposable
    {
        static readonly byte[] Head = { 0x45, 0x43, 0x4B, 0x31, 32, 0, 0, 0 };   // "ECK1" + 32
        readonly ECDiffieHellmanCng _k;
        public readonly byte[] Pub;
        public Ecdh()
        {
            _k = new ECDiffieHellmanCng(256) { KeyDerivationFunction = ECDiffieHellmanKeyDerivationFunction.Hash, HashAlgorithm = CngAlgorithm.Sha256 };
            var b = _k.PublicKey.ToByteArray(); Pub = new byte[64]; Buffer.BlockCopy(b, 8, Pub, 0, 64);
        }
        public byte[] Derive(byte[] other)
        {
            if (other == null || other.Length != 64) throw new CryptographicException("bad key");
            var b = new byte[72]; Buffer.BlockCopy(Head, 0, b, 0, 8); Buffer.BlockCopy(other, 0, b, 8, 64);
            using (var pk = ECDiffieHellmanCngPublicKey.FromByteArray(b, CngKeyBlobFormat.EccPublicBlob)) return _k.DeriveKeyMaterial(pk);   // CNG 가 곡선 위의 점인지 검사
        }
        public void Dispose() => _k.Dispose();
    }

    /// <summary>AES-256-GCM (Windows CNG). 한 객체를 여러 스레드가 쓰면 lock 으로 감쌀 것</summary>
    public sealed unsafe class Gcm : IDisposable
    {
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern int BCryptOpenAlgorithmProvider(out IntPtr alg, string id, string impl, int flags);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern int BCryptSetProperty(IntPtr h, string prop, byte[] input, int size, int flags);
        [DllImport("bcrypt.dll")] static extern int BCryptGenerateSymmetricKey(IntPtr alg, out IntPtr key, IntPtr obj, int objSize, byte[] secret, int secretSize, int flags);
        [DllImport("bcrypt.dll")] static extern int BCryptEncrypt(IntPtr key, byte* input, int inSize, ref AuthInfo pad, IntPtr iv, int ivSize, byte* output, int outSize, out int result, int flags);
        [DllImport("bcrypt.dll")] static extern int BCryptDecrypt(IntPtr key, byte* input, int inSize, ref AuthInfo pad, IntPtr iv, int ivSize, byte* output, int outSize, out int result, int flags);
        [DllImport("bcrypt.dll")] static extern int BCryptDestroyKey(IntPtr key);

        [StructLayout(LayoutKind.Sequential)]
        struct AuthInfo
        {
            public int cbSize, dwInfoVersion;
            public byte* pbNonce; public int cbNonce;
            public byte* pbAuthData; public int cbAuthData;
            public byte* pbTag; public int cbTag;
            public byte* pbMacContext; public int cbMacContext;
            public int cbAAD; public long cbData; public int dwFlags;
        }

        static IntPtr _alg;
        static readonly object AlgLock = new object();
        IntPtr _key;

        public Gcm(byte[] key)
        {
            lock (AlgLock)
            {
                if (_alg == IntPtr.Zero)
                {
                    Check(BCryptOpenAlgorithmProvider(out var a, "AES", null, 0), "open");
                    var mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
                    Check(BCryptSetProperty(a, "ChainingMode", mode, mode.Length, 0), "mode");
                    _alg = a;
                }
            }
            Check(BCryptGenerateSymmetricKey(_alg, out _key, IntPtr.Zero, 0, key, key.Length, 0), "key");
        }
        static void Check(int st, string what) { if (st != 0) throw new CryptographicException("bcrypt " + what + " 0x" + st.ToString("X8")); }

        /// <summary>pt[ptOff..+len] → outp[outOff..] (암호문 len + tag 16)</summary>
        public void Encrypt(byte[] nonce, byte[] pt, int ptOff, int len, byte[] aad, int aadOff, int aadLen, byte[] outp, int outOff)
        {
            fixed (byte* n = nonce) fixed (byte* p = pt) fixed (byte* o = outp) fixed (byte* a = aad)
            {
                var info = new AuthInfo { cbSize = sizeof(AuthInfo), dwInfoVersion = 1, pbNonce = n, cbNonce = nonce.Length, pbAuthData = aadLen > 0 ? a + aadOff : null, cbAuthData = aadLen, pbTag = o + outOff + len, cbTag = 16 };
                byte dummy = 0;
                Check(BCryptEncrypt(_key, len > 0 ? p + ptOff : &dummy, len, ref info, IntPtr.Zero, 0, len > 0 ? o + outOff : &dummy, len, out _, 0), "encrypt");
            }
        }
        /// <summary>ct[ctOff..+ctLen] (암호문 + tag 16) → pt[ptOff..]. 인증 실패면 false</summary>
        public bool Decrypt(byte[] nonce, byte[] ct, int ctOff, int ctLen, byte[] aad, int aadOff, int aadLen, byte[] pt, int ptOff)
        {
            int len = ctLen - 16; if (len < 0) return false;
            fixed (byte* n = nonce) fixed (byte* c = ct) fixed (byte* p = pt) fixed (byte* a = aad)
            {
                var info = new AuthInfo { cbSize = sizeof(AuthInfo), dwInfoVersion = 1, pbNonce = n, cbNonce = nonce.Length, pbAuthData = aadLen > 0 ? a + aadOff : null, cbAuthData = aadLen, pbTag = c + ctOff + len, cbTag = 16 };
                byte dummy = 0;
                return BCryptDecrypt(_key, len > 0 ? c + ctOff : &dummy, len, ref info, IntPtr.Zero, 0, len > 0 ? p + ptOff : &dummy, len, out _, 0) == 0;
            }
        }
        public void Dispose() { if (_key != IntPtr.Zero) { BCryptDestroyKey(_key); _key = IntPtr.Zero; } }
    }
#endif
}

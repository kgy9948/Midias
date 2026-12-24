// 6자리 코드로 짝짓기: SPAKE2 (RFC 9382, P-256). 코드를 모르는 쪽은 한 번 시도할 때 코드 하나만 짚어 볼 수 있고, 틀려도 '틀렸다' 말고는 알게 되는 것이 없다.
// 그래서 같은 코드를 계속 보여 주면서 틀린 횟수만 세면 된다. Android core/Pake.kt 와 같은 규칙 — 바꾸면 양쪽을 함께
using System;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace Midias
{
    public static class Pake
    {
        static BigInteger H(string s) => BigInteger.Parse("0" + s, NumberStyles.HexNumber);
        static readonly BigInteger P = H("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff"), B = H("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b"), N0 = H("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551");
        static readonly Pt G = Open("036b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296"), M = Open("02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f"), N = Open("03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49");

        /// <summary>곡선 위의 점 (야코비 좌표). Z = 0 이면 무한 원점</summary>
        struct Pt { public BigInteger X, Y, Z; }
        static BigInteger Md(BigInteger a) { a %= P; return a.Sign < 0 ? a + P : a; }
        static Pt Open(string hex)
        {
            var x = H(hex.Substring(2)); var y = BigInteger.ModPow(Md(x * x * x - 3 * x + B), (P + 1) / 4, P);
            return new Pt { X = x, Y = y.IsEven == (hex[1] == '2') ? y : P - y, Z = 1 };
        }
        static Pt Dbl(Pt a)
        {
            if (a.Z.IsZero) return a;
            var d = Md(a.Z * a.Z); var g = Md(a.Y * a.Y); var b = Md(a.X * g); var al = Md(3 * (a.X - d) * (a.X + d)); var x = Md(al * al - 8 * b); var s = a.Y + a.Z;
            return new Pt { X = x, Y = Md(al * (4 * b - x) - 8 * g * g), Z = Md(s * s - g - d) };
        }
        static Pt Add(Pt a, Pt b)
        {
            if (a.Z.IsZero) return b; if (b.Z.IsZero) return a;
            var za = Md(a.Z * a.Z); var zb = Md(b.Z * b.Z); var u1 = Md(a.X * zb); var u2 = Md(b.X * za); var s1 = Md(a.Y * b.Z * zb); var s2 = Md(b.Y * a.Z * za);
            if (u1 == u2) return s1 == s2 ? Dbl(a) : new Pt { X = 1, Y = 1, Z = 0 };
            var h = Md(u2 - u1); var r = Md(s2 - s1); var hh = Md(h * h); var hc = Md(h * hh); var v = Md(u1 * hh); var x = Md(r * r - hc - 2 * v);
            return new Pt { X = x, Y = Md(r * (v - x) - s1 * hc), Z = Md(h * a.Z * b.Z) };
        }
        static Pt Mul(BigInteger k, Pt a) { var r = new Pt { X = 1, Y = 1, Z = 0 }; var b = k.ToByteArray(); for (int i = b.Length * 8 - 1; i >= 0; i--) { r = Dbl(r); if ((b[i >> 3] >> (i & 7) & 1) != 0) r = Add(r, a); } return r; }
        static Pt Neg(Pt a) => new Pt { X = a.X, Y = a.Y.IsZero ? a.Y : P - a.Y, Z = a.Z };

        static byte[] B32(BigInteger v) { var l = v.ToByteArray(); var o = new byte[32]; for (int i = 0; i < 32 && i < l.Length; i++) o[31 - i] = l[i]; return o; }
        static BigInteger Big(byte[] b, int off, int n) { var l = new byte[n + 1]; for (int i = 0; i < n; i++) l[n - 1 - i] = b[off + i]; return new BigInteger(l); }
        static byte[] Bytes(Pt a)
        {
            if (a.Z.IsZero) throw new CryptographicException("infinity");
            var zi = BigInteger.ModPow(a.Z, P - 2, P); var z2 = Md(zi * zi); var o = new byte[64]; Buffer.BlockCopy(B32(Md(a.X * z2)), 0, o, 0, 32); Buffer.BlockCopy(B32(Md(a.Y * z2 * zi)), 0, o, 32, 32); return o;
        }
        static Pt Point(byte[] b)
        {
            if (b == null || b.Length != 64) throw new CryptographicException("bad point");
            var x = Big(b, 0, 32); var y = Big(b, 32, 32); if (x >= P || y >= P || Md(y * y) != Md(x * x * x - 3 * x + B)) throw new CryptographicException("bad point");
            return new Pt { X = x, Y = y, Z = 1 };
        }

        /// <summary>코드 → 곱하는 수</summary>
        public static byte[] W(int code) { var c = Cr.U(code.ToString("000000", CultureInfo.InvariantCulture)); var b = new byte[64]; Buffer.BlockCopy(Cr.Sha(Cr.U("midias pake 1 "), c), 0, b, 0, 32); Buffer.BlockCopy(Cr.Sha(Cr.U("midias pake 2 "), c), 0, b, 32, 32); return B32(Big(b, 0, 64) % N0); }
        public static byte[] Secret() => B32(Big(Cr.Rand(48), 0, 48) % (N0 - 1) + 1);
        /// <summary>상대에게 보낼 값. 이것만으로는 코드를 알 수 없음</summary>
        public static byte[] Share(byte[] secret, byte[] w, bool client) => Bytes(Add(Mul(Big(secret, 0, 32), G), Mul(Big(w, 0, 32), client ? M : N)));
        /// <summary>양쪽 코드가 같을 때만 같아지는 비밀. 상대 값이 엉터리면 CryptographicException</summary>
        public static byte[] Common(byte[] secret, byte[] w, byte[] theirs, bool client) => Bytes(Mul(Big(secret, 0, 32), Add(Point(theirs), Neg(Mul(Big(w, 0, 32), client ? N : M)))));
    }
}

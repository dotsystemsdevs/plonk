/*
 * QR Code encoder for plonk. C# 5 port of the algorithm in Nayuki's
 * QR Code generator library, reduced to byte mode, ECC level M, versions 1-10.
 *
 * Original: Copyright (c) Project Nayuki. (MIT License)
 * https://www.nayuki.io/page/qr-code-generator-library
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy of
 * this software and associated documentation files (the "Software"), to deal in
 * the Software without restriction, including without limitation the rights to
 * use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
 * the Software, and to permit persons to whom the Software is furnished to do so,
 * subject to the following conditions:
 * - The above copyright notice and this permission notice shall be included in
 *   all copies or substantial portions of the Software.
 * - The Software is provided "as is", without warranty of any kind, express or
 *   implied, including but not limited to the warranties of merchantability,
 *   fitness for a particular purpose and noninfringement. In no event shall the
 *   authors or copyright holders be liable for any claim, damages or other
 *   liability, whether in an action of contract, tort or otherwise, arising from,
 *   out of or in connection with the Software or the use or other dealings in the
 *   Software.
 */

using System;
using System.Collections.Generic;
using System.Text;

namespace Plonk
{
    public sealed class QrCode
    {
        public int Size { get; private set; }
        public int Version { get; private set; }

        private bool[,] modules;     // [y, x], true = dark
        private bool[,] isFunction;

        // Index = version. Error correction level M.
        private static readonly int[] EccPerBlock = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        private static readonly int[] NumBlocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

        public bool Get(int x, int y)
        {
            return x >= 0 && x < Size && y >= 0 && y < Size && modules[y, x];
        }

        public static QrCode EncodeText(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            int ver = 1;
            while (true)
            {
                if (ver > 10) throw new ArgumentException("Text too long for QR version 10");
                int ccBits = ver <= 9 ? 8 : 16;
                if (4 + ccBits + data.Length * 8 <= DataCodewords(ver) * 8) break;
                ver++;
            }

            List<bool> bits = new List<bool>();
            AppendBits(bits, 4, 4); // byte mode
            AppendBits(bits, data.Length, ver <= 9 ? 8 : 16);
            for (int i = 0; i < data.Length; i++) AppendBits(bits, data[i], 8);

            int capBits = DataCodewords(ver) * 8;
            int term = Math.Min(4, capBits - bits.Count);
            for (int i = 0; i < term; i++) bits.Add(false);
            while (bits.Count % 8 != 0) bits.Add(false);
            for (int pad = 0xEC; bits.Count < capBits; pad ^= 0xEC ^ 0x11) AppendBits(bits, pad, 8);

            byte[] codewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++)
                if (bits[i]) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

            return new QrCode(ver, codewords);
        }

        private QrCode(int ver, byte[] dataCodewords)
        {
            Version = ver;
            Size = ver * 4 + 17;
            modules = new bool[Size, Size];
            isFunction = new bool[Size, Size];

            DrawFunctionPatterns();
            byte[] all = AddEccAndInterleave(dataCodewords);
            DrawCodewords(all);

            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(m);
                DrawFormatBits(m);
                int p = Penalty();
                if (p < bestPenalty) { bestPenalty = p; bestMask = m; }
                ApplyMask(m); // undo
            }
            ApplyMask(bestMask);
            DrawFormatBits(bestMask);
        }

        // ---- function patterns ----

        private void SetFunction(int x, int y, bool dark)
        {
            modules[y, x] = dark;
            isFunction[y, x] = true;
        }

        private void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++)
            {
                SetFunction(6, i, i % 2 == 0);
                SetFunction(i, 6, i % 2 == 0);
            }
            DrawFinder(3, 3);
            DrawFinder(Size - 4, 3);
            DrawFinder(3, Size - 4);

            int[] pos = AlignmentPositions();
            int n = pos.Length;
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == n - 1) || (i == n - 1 && j == 0)) continue;
                    DrawAlignment(pos[i], pos[j]);
                }
            }
            DrawFormatBits(0);
            DrawVersion();
        }

        private void DrawFinder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < Size && y >= 0 && y < Size)
                        SetFunction(x, y, dist != 2 && dist != 4);
                }
            }
        }

        private void DrawAlignment(int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    SetFunction(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }

        private int[] AlignmentPositions()
        {
            if (Version == 1) return new int[0];
            int n = Version / 7 + 2;
            int step = (Version * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            int[] r = new int[n];
            r[0] = 6;
            for (int i = n - 1, pos = Size - 7; i >= 1; i--, pos -= step) r[i] = pos;
            return r;
        }

        private void DrawFormatBits(int mask)
        {
            // ECC level M has format bits 00.
            int data = mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) SetFunction(8, i, Bit(bits, i));
            SetFunction(8, 7, Bit(bits, 6));
            SetFunction(8, 8, Bit(bits, 7));
            SetFunction(7, 8, Bit(bits, 8));
            for (int i = 9; i < 15; i++) SetFunction(14 - i, 8, Bit(bits, i));

            for (int i = 0; i < 8; i++) SetFunction(Size - 1 - i, 8, Bit(bits, i));
            for (int i = 8; i < 15; i++) SetFunction(8, Size - 15 + i, Bit(bits, i));
            SetFunction(8, Size - 8, true);
        }

        private void DrawVersion()
        {
            if (Version < 7) return;
            int rem = Version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (Version << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                bool dark = Bit(bits, i);
                int a = Size - 11 + i % 3;
                int b = i / 3;
                SetFunction(a, b, dark);
                SetFunction(b, a, dark);
            }
        }

        // ---- codewords ----

        private static int NumRawDataModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (25 * numAlign - 10) * numAlign - 55;
                if (ver >= 7) result -= 36;
            }
            return result;
        }

        private static int DataCodewords(int ver)
        {
            return NumRawDataModules(ver) / 8 - EccPerBlock[ver] * NumBlocks[ver];
        }

        private byte[] AddEccAndInterleave(byte[] data)
        {
            int nb = NumBlocks[Version];
            int bel = EccPerBlock[Version];
            int raw = NumRawDataModules(Version) / 8;
            int numShort = nb - raw % nb;
            int shortLen = raw / nb;

            byte[][] blocks = new byte[nb][];
            byte[] div = RsDivisor(bel);
            int k = 0;
            for (int i = 0; i < nb; i++)
            {
                int datLen = shortLen - bel + (i < numShort ? 0 : 1);
                byte[] dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen);
                k += datLen;
                byte[] ecc = RsRemainder(dat, div);
                byte[] blk = new byte[shortLen + 1];
                Array.Copy(dat, 0, blk, 0, datLen);
                Array.Copy(ecc, 0, blk, shortLen - bel + 1, bel);
                blocks[i] = blk;
            }

            byte[] result = new byte[raw];
            int r = 0;
            for (int i = 0; i <= shortLen; i++)
            {
                for (int j = 0; j < nb; j++)
                {
                    if (i != shortLen - bel || j >= numShort)
                        result[r++] = blocks[j][i];
                }
            }
            return result;
        }

        private void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!isFunction[y, x] && i < data.Length * 8)
                        {
                            modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
                }
            }
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert && !isFunction[y, x]) modules[y, x] = !modules[y, x];
                }
            }
        }

        private bool M(int dir, int a, int b)
        {
            return dir == 0 ? modules[a, b] : modules[b, a];
        }

        private int Penalty()
        {
            int result = 0;
            int total = Size * Size;
            int dark = 0;

            for (int dir = 0; dir < 2; dir++)
            {
                for (int a = 0; a < Size; a++)
                {
                    int run = 1;
                    for (int b = 1; b < Size; b++)
                    {
                        if (M(dir, a, b) == M(dir, a, b - 1)) run++;
                        else { if (run >= 5) result += 3 + (run - 5); run = 1; }
                    }
                    if (run >= 5) result += 3 + (run - 5);

                    // finder-like 1:1:3:1:1 with four light modules on one side
                    for (int b = 0; b + 11 <= Size; b++)
                    {
                        if (Pattern(dir, a, b, true) || Pattern(dir, a, b, false)) result += 40;
                    }
                }
            }

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (modules[y, x]) dark++;
                    if (x + 1 < Size && y + 1 < Size)
                    {
                        bool c = modules[y, x];
                        if (c == modules[y, x + 1] && c == modules[y + 1, x] && c == modules[y + 1, x + 1]) result += 3;
                    }
                }
            }

            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            result += k * 10;
            return result;
        }

        private static readonly int[] PatA = { 1, 0, 1, 1, 1, 0, 1, 0, 0, 0, 0 };
        private static readonly int[] PatB = { 0, 0, 0, 0, 1, 0, 1, 1, 1, 0, 1 };

        private bool Pattern(int dir, int a, int b, bool first)
        {
            int[] p = first ? PatA : PatB;
            for (int i = 0; i < 11; i++)
                if ((M(dir, a, b + i) ? 1 : 0) != p[i]) return false;
            return true;
        }

        // ---- helpers ----

        private static bool Bit(int value, int i)
        {
            return ((value >> i) & 1) != 0;
        }

        private static void AppendBits(List<bool> bb, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--) bb.Add(((val >> i) & 1) != 0);
        }

        private static byte[] RsDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = Mul(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = Mul(root, 0x02);
            }
            return result;
        }

        private static byte[] RsRemainder(byte[] data, byte[] divisor)
        {
            byte[] result = new byte[divisor.Length];
            for (int d = 0; d < data.Length; d++)
            {
                byte factor = (byte)(data[d] ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= Mul(divisor[i], factor);
            }
            return result;
        }

        private static byte Mul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }
    }
}

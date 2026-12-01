using System.Drawing.Drawing2D;
using System.Text;

namespace EDBrowser.Services;

/// <summary>
/// 100% offline, zero-dependency ISO/IEC 18004 QR Code encoder (Byte mode, ECC Level L, versions 1–10)
/// for instant "Telefona Gönder" URL sharing without sending URLs to any third-party service.
/// </summary>
public static class QrCodeGenerator
{
    // Capacity in bytes for Byte mode, ECC Level L (versions 1..10)
    // Format: (Version, TotalCodewords, EccPerBlock, NumBlocks)
    private static readonly (int Ver, int DataCodewords, int EccPerBlock, int Blocks)[] VersionTable =
    {
        (1, 19, 7, 1),
        (2, 34, 10, 1),
        (3, 55, 15, 1),
        (4, 80, 20, 1),
        (5, 108, 26, 1),
        (6, 136, 18, 2),
        (7, 156, 20, 2),
        (8, 194, 24, 2),
        (9, 232, 30, 2),
        (10, 274, 18, 4)
    };

    private static readonly int[][] AlignmentCoords =
    {
        Array.Empty<int>(),
        Array.Empty<int>(),
        new[] { 6, 18 },
        new[] { 6, 22 },
        new[] { 6, 26 },
        new[] { 6, 30 },
        new[] { 6, 34 },
        new[] { 6, 22, 38 },
        new[] { 6, 24, 42 },
        new[] { 6, 26, 46 },
        new[] { 6, 28, 50 }
    };

    private static readonly byte[] GfExp = new byte[512];
    private static readonly byte[] GfLog = new byte[256];

    static QrCodeGenerator()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            GfExp[i] = (byte)x;
            GfLog[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++)
            GfExp[i] = GfExp[i - 255];
    }

    public static bool[,] Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
        if (bytes.Length > 268)
            bytes = bytes[..268];

        var spec = VersionTable[^1];
        foreach (var v in VersionTable)
        {
            int headerBits = 4 + (v.Ver >= 10 ? 16 : 8);
            int maxDataBytes = (v.DataCodewords * 8 - headerBits) / 8;
            if (bytes.Length <= maxDataBytes)
            {
                spec = v;
                break;
            }
        }

        int ver = spec.Ver;
        int size = ver * 4 + 17;

        // 1. Build data bit stream (Byte mode = 0100)
        var bits = new List<bool>(spec.DataCodewords * 8);
        AppendBits(bits, 0b0100, 4);
        AppendBits(bits, bytes.Length, ver >= 10 ? 16 : 8);
        foreach (var b in bytes) AppendBits(bits, b, 8);

        int capacityBits = spec.DataCodewords * 8;
        int termLen = Math.Min(4, capacityBits - bits.Count);
        AppendBits(bits, 0, termLen);
        while (bits.Count % 8 != 0) bits.Add(false);

        int padIdx = 0;
        while (bits.Count < capacityBits)
        {
            AppendBits(bits, (padIdx++ & 1) == 0 ? 0xEC : 0x11, 8);
        }

        var dataCw = new byte[spec.DataCodewords];
        for (int i = 0; i < dataCw.Length; i++)
        {
            int val = 0;
            for (int b = 0; b < 8; b++)
                val = (val << 1) | (bits[i * 8 + b] ? 1 : 0);
            dataCw[i] = (byte)val;
        }

        // 2. Reed-Solomon ECC & Block Interleaving
        int blocks = spec.Blocks;
        int shortDataLen = spec.DataCodewords / blocks;
        int longBlocks = spec.DataCodewords % blocks;
        int shortBlocks = blocks - longBlocks;

        var dataBlocks = new byte[blocks][];
        var eccBlocks = new byte[blocks][];
        var genPoly = BuildRsGenerator(spec.EccPerBlock);
        int offset = 0;
        for (int b = 0; b < blocks; b++)
        {
            int len = shortDataLen + (b >= shortBlocks ? 1 : 0);
            var blk = new byte[len];
            Buffer.BlockCopy(dataCw, offset, blk, 0, len);
            offset += len;
            dataBlocks[b] = blk;
            eccBlocks[b] = ComputeRsEcc(blk, genPoly);
        }

        var finalCw = new List<byte>(spec.DataCodewords + blocks * spec.EccPerBlock);
        int maxBlockLen = shortDataLen + (longBlocks > 0 ? 1 : 0);
        for (int i = 0; i < maxBlockLen; i++)
            for (int b = 0; b < blocks; b++)
                if (i < dataBlocks[b].Length) finalCw.Add(dataBlocks[b][i]);
        for (int i = 0; i < spec.EccPerBlock; i++)
            for (int b = 0; b < blocks; b++)
                finalCw.Add(eccBlocks[b][i]);

        // 3. Function patterns
        var modules = new bool[size, size];
        var isFunction = new bool[size, size];

        DrawFinder(modules, isFunction, 0, 0);
        DrawFinder(modules, isFunction, size - 7, 0);
        DrawFinder(modules, isFunction, 0, size - 7);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            SetFunction(modules, isFunction, 6, i, i % 2 == 0);
            SetFunction(modules, isFunction, i, 6, i % 2 == 0);
        }

        // Alignment patterns
        var aligns = AlignmentCoords[ver];
        foreach (int r in aligns)
        {
            foreach (int c in aligns)
            {
                if ((r == 6 && c == 6) || (r == 6 && c == size - 7) || (r == size - 7 && c == 6))
                    continue;
                DrawAlignment(modules, isFunction, r, c);
            }
        }

        // Reserve format info + dark module
        for (int i = 0; i <= 8; i++)
        {
            if (i < size) isFunction[8, i] = true;
            if (i < size) isFunction[i, 8] = true;
        }
        for (int i = size - 8; i < size; i++)
        {
            isFunction[8, i] = true;
            isFunction[i, 8] = true;
        }
        SetFunction(modules, isFunction, size - 8, 8, true);

        // Version info (ver >= 7)
        if (ver >= 7)
        {
            int vBits = ComputeVersionInfo(ver);
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((vBits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                SetFunction(modules, isFunction, a, b, bit);
                SetFunction(modules, isFunction, b, a, bit);
            }
        }

        // 4. Place data bits
        int bitIdx = 0;
        int totalBits = finalCw.Count * 8;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool upward = ((right + 1) & 2) == 0;
            for (int vert = 0; vert < size; vert++)
            {
                int r = upward ? (size - 1 - vert) : vert;
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j;
                    if (!isFunction[r, c])
                    {
                        bool dark = bitIdx < totalBits && ((finalCw[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        modules[r, c] = dark;
                        bitIdx++;
                    }
                }
            }
        }

        // 5. Apply Mask 0 ((r + c) % 2 == 0) + write Format Info (ECC L = 01, Mask 0 = 000)
        const int maskId = 0;
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                if (!isFunction[r, c] && ((r + c) % 2 == 0))
                    modules[r, c] = !modules[r, c];

        int fmt = ComputeFormatInfo(0b01, maskId);
        for (int i = 0; i <= 5; i++) modules[8, i] = ((fmt >> (14 - i)) & 1) != 0;
        modules[8, 7] = ((fmt >> 8) & 1) != 0;
        modules[8, 8] = ((fmt >> 7) & 1) != 0;
        modules[7, 8] = ((fmt >> 6) & 1) != 0;
        for (int i = 0; i <= 5; i++) modules[5 - i, 8] = ((fmt >> (5 - i)) & 1) != 0;

        for (int i = 0; i < 8; i++) modules[8, size - 1 - i] = ((fmt >> i) & 1) != 0;
        for (int i = 0; i < 7; i++) modules[size - 1 - i, 8] = ((fmt >> (14 - i)) & 1) != 0;

        return modules;
    }

    public static Bitmap RenderBitmap(string text, int pixelsPerModule = 6, int quietZoneModules = 4)
    {
        var matrix = Encode(text);
        int n = matrix.GetLength(0);
        int imgSize = (n + quietZoneModules * 2) * pixelsPerModule;
        var bmp = new Bitmap(imgSize, imgSize);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.Clear(Color.White);
        using var darkBrush = new SolidBrush(Color.Black);
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                if (matrix[r, c])
                {
                    g.FillRectangle(darkBrush,
                        (c + quietZoneModules) * pixelsPerModule,
                        (r + quietZoneModules) * pixelsPerModule,
                        pixelsPerModule,
                        pixelsPerModule);
                }
            }
        }
        return bmp;
    }

    private static void SetFunction(bool[,] m, bool[,] f, int r, int c, bool dark)
    {
        if (r < 0 || c < 0 || r >= m.GetLength(0) || c >= m.GetLength(1)) return;
        m[r, c] = dark;
        f[r, c] = true;
    }

    private static void DrawFinder(bool[,] m, bool[,] f, int top, int left)
    {
        int n = m.GetLength(0);
        for (int dr = -1; dr <= 7; dr++)
        {
            for (int dc = -1; dc <= 7; dc++)
            {
                int r = top + dr, c = left + dc;
                if (r < 0 || c < 0 || r >= n || c >= n) continue;
                int dist = Math.Max(Math.Abs(dr - 3), Math.Abs(dc - 3));
                bool dark = dist != 2 && dist != 4;
                SetFunction(m, f, r, c, dark);
            }
        }
    }

    private static void DrawAlignment(bool[,] m, bool[,] f, int cr, int cc)
    {
        for (int dr = -2; dr <= 2; dr++)
        {
            for (int dc = -2; dc <= 2; dc++)
            {
                int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                SetFunction(m, f, cr + dr, cc + dc, dist != 1);
            }
        }
    }

    private static void AppendBits(List<bool> bits, int val, int count)
    {
        for (int i = count - 1; i >= 0; i--)
            bits.Add(((val >> i) & 1) != 0);
    }

    private static byte GfMul(byte a, byte b) => (a == 0 || b == 0) ? (byte)0 : GfExp[GfLog[a] + GfLog[b]];

    private static byte[] BuildRsGenerator(int degree)
    {
        var poly = new byte[] { 1 };
        for (int i = 0; i < degree; i++)
        {
            var next = new byte[poly.Length + 1];
            byte root = GfExp[i];
            for (int j = 0; j < poly.Length; j++)
            {
                next[j] ^= poly[j];
                next[j + 1] ^= GfMul(poly[j], root);
            }
            poly = next;
        }
        return poly;
    }

    private static byte[] ComputeRsEcc(byte[] data, byte[] gen)
    {
        int eccLen = gen.Length - 1;
        var res = new byte[eccLen];
        foreach (var b in data)
        {
            byte factor = (byte)(b ^ res[0]);
            Buffer.BlockCopy(res, 1, res, 0, eccLen - 1);
            res[eccLen - 1] = 0;
            for (int j = 0; j < eccLen; j++)
                res[j] ^= GfMul(gen[j + 1], factor);
        }
        return res;
    }

    private static int ComputeFormatInfo(int eccBits, int maskId)
    {
        int data = (eccBits << 3) | maskId;
        int rem = data << 10;
        for (int i = 4; i >= 0; i--)
            if (((rem >> (i + 10)) & 1) != 0)
                rem ^= 0x537 << i;
        return ((data << 10) | rem) ^ 0x5412;
    }

    private static int ComputeVersionInfo(int ver)
    {
        int rem = ver << 12;
        for (int i = 5; i >= 0; i--)
            if (((rem >> (i + 12)) & 1) != 0)
                rem ^= 0x1F25 << i;
        return (ver << 12) | rem;
    }
}

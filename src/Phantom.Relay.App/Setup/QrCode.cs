// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using System.Text;

namespace Phantom.Relay.App.Setup;

/// <summary>
/// A QR code (ISO/IEC 18004) for a short text: byte mode, error correction level M, the smallest version from 1 to 10
/// that holds it, and the mask with the lowest penalty. The setup shows one for the phone to open the gateway's pairing
/// page. Game-agnostic: an engine candidate (any app could show a link to a phone), kept here until the engine has one.
/// Every number below is the spec's; the encoder allocates once per code and never in a frame.
/// </summary>
public sealed class QrCode
{
    /// <summary>NOT DATA: the largest version made; 10 at level M holds 213 bytes, plenty for a link.</summary>
    public const int MaxVersion = 10;

    /// <summary>The light border the spec asks around the code, in modules.</summary>
    public const int QuietZone = 4;

    private const int BitsPerByte = 8;
    private const int HighBit = 7;

    // The data: byte mode, its count field's width (wider from version 10), the terminator and the pad bytes.
    private const int ByteMode = 0b0100;
    private const int ModeBits = 4;
    private const int ShortCountBits = 8;
    private const int LongCountBits = 16;
    private const int LongCountFromVersion = 10;
    private const int TerminatorBits = 4;
    private const int PadA = 0xEC;
    private const int PadB = 0x11;

    // The symbol: version 1 is 21 modules, each version 4 more; the timing line, finders and alignment patterns.
    private const int VersionOneSize = 21;
    private const int SizePerVersion = 4;
    private const int TimingLine = 6;
    private const int Alternate = 2;
    private const int FinderCentre = 3;
    private const int FinderReach = 4;
    private const int FinderGap = 2;
    private const int FinderSpan = 6;
    private const int AlignmentReach = 2;
    private const int AlignmentFromEdge = 7;
    private const int AlignmentsPer = 7;
    private const int AlignmentsBase = 2;
    private const int FirstAlignedVersion = 2;
    private const int AlignmentStepPerVersion = 4;

    // Modules taken by the function patterns, for the codeword count (the spec's table, computed).
    private const int RawPerVersionSquared = 16;
    private const int RawPerVersion = 128;
    private const int RawBase = 64;
    private const int AlignmentModules = 25;
    private const int AlignmentOverlap = 10;
    private const int AlignmentCorrection = 55;
    private const int VersionInfoModules = 36;

    // Format bits: level M is 0 (L 1, M 0, Q 3, H 2), three mask bits, a BCH(15,5) code under a fixed mask.
    private const int LevelMBits = 0;
    private const int MaskBits = 3;
    private const int FormatCheckBits = 10;
    private const int FormatLength = 15;
    private const int FormatPolynomial = 0x537;
    private const int FormatXor = 0x5412;
    private const int FormatFirstRun = 5;
    private const int FormatRow = 8;
    private const int FormatSkip = 7;
    private const int FormatCorner = 8;
    private const int FormatSecondStart = 9;
    private const int FormatMirror = 14;
    private const int FormatSplit = 8;

    // Version bits, from version 7: a BCH(18,6) code in two 6 by 3 blocks.
    private const int VersionInfoFrom = 7;
    private const int VersionCheckBits = 12;
    private const int VersionLength = 18;
    private const int VersionPolynomial = 0x1F25;
    private const int VersionBlockWidth = 3;
    private const int VersionBlockOffset = 11;

    /// <summary>GF(256) as QR codes reduce it (x^8 + x^4 + x^3 + x^2 + 1).</summary>
    private const int FieldPolynomial = 0x11D;

    private const int Generator = 2;

    // The masks and the penalty that chooses one (N1 runs, N2 boxes, N3 finder-like, N4 balance).
    private const int Triple = 3;
    private const int Third = 3;
    private const int Half = 2;
    private const int RunPenalty = 3;
    private const int RunLength = 5;
    private const int BoxPenalty = 3;
    private const int FinderLikePenalty = 40;
    private const int BalancePenalty = 10;
    private const int BalanceSteps = 20;
    private const int BalanceMiddle = 10;
    private const int FinderLikeLight = 4;

    /// <summary>Level M's error-correction codewords per block and blocks, versions 1 to 10 (index 0 unused).</summary>
    private static readonly int[] EccPerBlock = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];

    private static readonly int[] Blocks = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5];

    /// <summary>The finder's 1:1:3:1:1 with four light modules before it, and after it.</summary>
    private static readonly bool[] FinderLikeBefore = [false, false, false, false, true, false, true, true, true, false, true];

    /// <summary>The spec's eight mask conditions, in order: a module where one holds is flipped.</summary>
    private static readonly Func<int, int, bool>[] MaskConditions =
    [
        static (x, y) => (x + y) % Half == 0,
        static (_, y) => y % Half == 0,
        static (x, _) => x % Third == 0,
        static (x, y) => (x + y) % Third == 0,
        static (x, y) => ((x / Triple) + (y / Half)) % Half == 0,
        static (x, y) => ((x * y) % Half) + ((x * y) % Third) == 0,
        static (x, y) => (((x * y) % Half) + ((x * y) % Third)) % Half == 0,
        static (x, y) => (((x + y) % Half) + ((x * y) % Third)) % Half == 0,
    ];

    private static readonly bool[] FinderLikeAfter = [true, false, true, true, true, false, true, false, false, false, false];

    private readonly bool[,] _dark;
    private readonly bool[,] _function;

    private QrCode(int version)
    {
        Version = version;
        Size = VersionOneSize + ((version - 1) * SizePerVersion);
        _dark = new bool[Size, Size];
        _function = new bool[Size, Size];
    }

    /// <summary>1 to <see cref="MaxVersion"/>.</summary>
    public int Version { get; }

    /// <summary>Modules across and down, without the quiet zone.</summary>
    public int Size { get; }

    /// <summary>The mask chosen, 0 to 7.</summary>
    public int Mask { get; private set; }

    /// <summary>The code for <paramref name="text"/>'s UTF-8 bytes; throws when it needs more than version 10.</summary>
    public static QrCode Encode(string text)
    {
        return Encode(text, null);
    }

    /// <summary>The code with <paramref name="mask"/> forced (for tests against a reference), or the best one when null.</summary>
    public static QrCode Encode(string text, int? mask)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] bytes = Encoding.UTF8.GetBytes(text);

        for (var version = 1; version <= MaxVersion; version++)
        {
            int countBits = CountBits(version);

            if (ModeBits + countBits + (bytes.Length * BitsPerByte) <= DataCodewords(version) * BitsPerByte)
            {
                var code = new QrCode(version);
                code.Draw(Codewords(bytes, version, countBits), mask);

                return code;
            }
        }

        throw new ArgumentException($"The text needs a QR code larger than version {MaxVersion}.", nameof(text));
    }

    /// <summary>Whether the module at column <paramref name="x"/>, row <paramref name="y"/> is dark.</summary>
    public bool IsDark(int x, int y)
    {
        return _dark[y, x];
    }

    /// <summary>The code as text, '#' dark and '.' light, a row per line (for tests and the log).</summary>
    public override string ToString()
    {
        var text = new StringBuilder((Size + 1) * Size);

        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                text.Append(Glyph(_dark[y, x]));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static char Glyph(bool dark)
    {
        if (dark)
        {
            return '#';
        }

        return '.';
    }

    private static int CountBits(int version)
    {
        if (version < LongCountFromVersion)
        {
            return ShortCountBits;
        }

        return LongCountBits;
    }

    private static int RawCodewords(int version)
    {
        int modules = (((RawPerVersionSquared * version) + RawPerVersion) * version) + RawBase;

        if (version >= FirstAlignedVersion)
        {
            int alignments = (version / AlignmentsPer) + AlignmentsBase;
            modules -= (((AlignmentModules * alignments) - AlignmentOverlap) * alignments) - AlignmentCorrection;
        }

        if (version >= VersionInfoFrom)
        {
            modules -= VersionInfoModules;
        }

        return modules / BitsPerByte;
    }

    private static int DataCodewords(int version)
    {
        return RawCodewords(version) - (EccPerBlock[version] * Blocks[version]);
    }

    /// <summary>The data codewords split into blocks, each with its error correction, interleaved.</summary>
    private static byte[] Codewords(byte[] bytes, int version, int countBits)
    {
        byte[] data = DataBytes(bytes, version, countBits);
        int blockCount = Blocks[version];
        int eccLength = EccPerBlock[version];
        int shortBlocks = blockCount - (RawCodewords(version) % blockCount);
        int shortLength = RawCodewords(version) / blockCount;
        byte[] divisor = Divisor(eccLength);

        var blocks = new byte[blockCount][];

        for (int index = 0, at = 0; index < blockCount; index++)
        {
            int length = shortLength - eccLength;

            if (index >= shortBlocks)
            {
                length++;
            }

            blocks[index] = Block(data[at..(at + length)], divisor, shortLength);
            at += length;
        }

        return Interleave(blocks, version, shortBlocks, shortLength - eccLength);
    }

    /// <summary>Mode, count, the bytes, the terminator and the padding, as many bytes as the version holds.</summary>
    private static byte[] DataBytes(byte[] bytes, int version, int countBits)
    {
        int capacity = DataCodewords(version) * BitsPerByte;
        var bits = new BitList();
        bits.Add(ByteMode, ModeBits);
        bits.Add(bytes.Length, countBits);

        foreach (var value in bytes)
        {
            bits.Add(value, BitsPerByte);
        }

        bits.Add(0, Math.Min(TerminatorBits, capacity - bits.Count));
        bits.Add(0, (BitsPerByte - (bits.Count % BitsPerByte)) % BitsPerByte);

        for (var pad = PadA; bits.Count < capacity; pad ^= PadA ^ PadB)
        {
            bits.Add(pad, BitsPerByte);
        }

        return bits.ToBytes();
    }

    /// <summary>
    /// A block of <paramref name="shortLength"/> + 1 bytes: its data, then its error correction at the end, so a short
    /// block has a gap where the long ones have their extra byte and interleaving reads column by column.
    /// </summary>
    private static byte[] Block(byte[] data, byte[] divisor, int shortLength)
    {
        byte[] ecc = Remainder(data, divisor);
        var block = new byte[shortLength + 1];
        data.CopyTo(block, 0);
        ecc.CopyTo(block, block.Length - ecc.Length);

        return block;
    }

    private static byte[] Interleave(byte[][] blocks, int version, int shortBlocks, int gapColumn)
    {
        var result = new byte[RawCodewords(version)];
        var written = 0;

        for (var column = 0; column < blocks[0].Length; column++)
        {
            for (var index = 0; index < blocks.Length; index++)
            {
                if (column != gapColumn || index >= shortBlocks)
                {
                    result[written++] = blocks[index][column];
                }
            }
        }

        return result;
    }

    /// <summary>The Reed-Solomon generator of <paramref name="degree"/> over GF(256), its leading 1 left out.</summary>
    private static byte[] Divisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        var root = 1;

        for (var step = 0; step < degree; step++)
        {
            for (var index = 0; index < degree; index++)
            {
                result[index] = Multiply(result[index], root);

                if (index + 1 < degree)
                {
                    result[index] ^= result[index + 1];
                }
            }

            root = Multiply(root, Generator);
        }

        return result;
    }

    private static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];

        foreach (var value in data)
        {
            int factor = value ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;

            for (var index = 0; index < result.Length; index++)
            {
                result[index] ^= Multiply(divisor[index], factor);
            }
        }

        return result;
    }

    private static byte Multiply(int x, int y)
    {
        var product = 0;

        for (var bit = HighBit; bit >= 0; bit--)
        {
            product = (product << 1) ^ ((product >> HighBit) * FieldPolynomial);
            product ^= ((y >> bit) & 1) * x;
        }

        return (byte)product;
    }

    private void Draw(byte[] codewords, int? forced)
    {
        DrawFunctionPatterns();
        DrawCodewords(codewords);

        int chosen = forced ?? BestMask();
        ApplyMask(chosen);
        DrawFormat(chosen);
        Mask = chosen;
    }

    private int BestMask()
    {
        var best = 0;
        var lowest = int.MaxValue;

        for (var mask = 0; mask < MaskConditions.Length; mask++)
        {
            ApplyMask(mask);
            DrawFormat(mask);
            int penalty = Penalty();

            if (penalty < lowest)
            {
                lowest = penalty;
                best = mask;
            }

            // Masking twice undoes it.
            ApplyMask(mask);
        }

        return best;
    }

    private void DrawFunctionPatterns()
    {
        for (var index = 0; index < Size; index++)
        {
            SetFunction(TimingLine, index, index % Alternate == 0);
            SetFunction(index, TimingLine, index % Alternate == 0);
        }

        DrawFinder(FinderCentre, FinderCentre);
        DrawFinder(Size - 1 - FinderCentre, FinderCentre);
        DrawFinder(FinderCentre, Size - 1 - FinderCentre);
        DrawAlignments();

        // The format bits' places are reserved now and written once the mask is known.
        DrawFormat(0);
        DrawVersion();
    }

    private void DrawAlignments()
    {
        int[] positions = AlignmentPositions();
        int last = positions.Length - 1;

        for (var i = 0; i < positions.Length; i++)
        {
            for (var j = 0; j < positions.Length; j++)
            {
                bool onFinder = (i == 0 && j == 0) || (i == 0 && j == last) || (i == last && j == 0);

                if (!onFinder)
                {
                    DrawAlignment(positions[i], positions[j]);
                }
            }
        }
    }

    private int[] AlignmentPositions()
    {
        if (Version == 1)
        {
            return [];
        }

        int count = (Version / AlignmentsPer) + AlignmentsBase;
        int step = (((Version * AlignmentStepPerVersion) + (count * Alternate) + 1) / ((count * Alternate) - Alternate)) * Alternate;
        var positions = new int[count];
        positions[0] = TimingLine;

        for (int index = count - 1, position = Size - AlignmentFromEdge; index >= 1; index--, position -= step)
        {
            positions[index] = position;
        }

        return positions;
    }

    private void DrawFinder(int centreX, int centreY)
    {
        for (var dy = -FinderReach; dy <= FinderReach; dy++)
        {
            for (var dx = -FinderReach; dx <= FinderReach; dx++)
            {
                int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int x = centreX + dx;
                int y = centreY + dy;

                if (x >= 0 && x < Size && y >= 0 && y < Size)
                {
                    SetFunction(x, y, distance != FinderGap && distance != FinderReach);
                }
            }
        }
    }

    private void DrawAlignment(int centreX, int centreY)
    {
        for (var dy = -AlignmentReach; dy <= AlignmentReach; dy++)
        {
            for (var dx = -AlignmentReach; dx <= AlignmentReach; dx++)
            {
                SetFunction(centreX + dx, centreY + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
        }
    }

    private static int FormatBits(int mask)
    {
        int data = (LevelMBits << MaskBits) | mask;
        int remainder = data;

        for (var step = 0; step < FormatCheckBits; step++)
        {
            remainder = (remainder << 1) ^ ((remainder >> (FormatCheckBits - 1)) * FormatPolynomial);
        }

        return ((data << FormatCheckBits) | remainder) ^ FormatXor;
    }

    private void DrawFormat(int mask)
    {
        int bits = FormatBits(mask);

        // Beside the top-left finder, around the timing line.
        for (var index = 0; index <= FormatFirstRun; index++)
        {
            SetFunction(FormatRow, index, Bit(bits, index));
        }

        SetFunction(FormatRow, FormatSkip, Bit(bits, FormatFirstRun + 1));
        SetFunction(FormatRow, FormatCorner, Bit(bits, FormatSkip));
        SetFunction(FormatSkip, FormatCorner, Bit(bits, FormatCorner));

        for (var index = FormatSecondStart; index < FormatLength; index++)
        {
            SetFunction(FormatMirror - index, FormatRow, Bit(bits, index));
        }

        // Again beside the other two finders, and the dark module.
        for (var index = 0; index < FormatSplit; index++)
        {
            SetFunction(Size - 1 - index, FormatRow, Bit(bits, index));
        }

        for (var index = FormatSplit; index < FormatLength; index++)
        {
            SetFunction(FormatRow, Size - FormatLength + index, Bit(bits, index));
        }

        SetFunction(FormatRow, Size - FormatSplit, true);
    }

    private void DrawVersion()
    {
        if (Version < VersionInfoFrom)
        {
            return;
        }

        int remainder = Version;

        for (var step = 0; step < VersionCheckBits; step++)
        {
            remainder = (remainder << 1) ^ ((remainder >> (VersionCheckBits - 1)) * VersionPolynomial);
        }

        int bits = (Version << VersionCheckBits) | remainder;

        for (var index = 0; index < VersionLength; index++)
        {
            int a = Size - VersionBlockOffset + (index % VersionBlockWidth);
            int b = index / VersionBlockWidth;
            SetFunction(a, b, Bit(bits, index));
            SetFunction(b, a, Bit(bits, index));
        }
    }

    /// <summary>The codewords' bits in the zigzag the spec lays down: column pairs from the right, up then down, around the timing column.</summary>
    private void DrawCodewords(byte[] codewords)
    {
        var bit = 0;

        for (int right = Size - 1; right >= 1; right -= Alternate)
        {
            if (right == TimingLine)
            {
                right = TimingLine - 1;
            }

            bool upward = ((right + 1) & Alternate) == 0;

            for (var step = 0; step < Size; step++)
            {
                int y = step;

                if (upward)
                {
                    y = Size - 1 - step;
                }

                bit = DrawPair(codewords, bit, right, y);
            }
        }
    }

    /// <summary>The next bits at <paramref name="right"/> and its left neighbour in row <paramref name="y"/>; gives the next bit.</summary>
    private int DrawPair(byte[] codewords, int bit, int right, int y)
    {
        for (var side = 0; side < Alternate; side++)
        {
            int x = right - side;

            if (!_function[y, x] && bit < codewords.Length * BitsPerByte)
            {
                _dark[y, x] = ((codewords[bit / BitsPerByte] >> (HighBit - (bit % BitsPerByte))) & 1) != 0;
                bit++;
            }
        }

        return bit;
    }

    private void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!_function[y, x] && Flips(mask, x, y))
                {
                    _dark[y, x] = !_dark[y, x];
                }
            }
        }
    }

    /// <summary>The spec's eight mask condition, by number.</summary>
    private static bool Flips(int mask, int x, int y)
    {
        return MaskConditions[mask](x, y);
    }

    private int Penalty()
    {
        var penalty = 0;

        for (var line = 0; line < Size; line++)
        {
            penalty += LinePenalty(line, horizontal: true) + LinePenalty(line, horizontal: false);
        }

        return penalty + BoxesPenalty() + Balance();
    }

    private int BoxesPenalty()
    {
        var penalty = 0;

        for (var y = 0; y + 1 < Size; y++)
        {
            for (var x = 0; x + 1 < Size; x++)
            {
                bool dark = _dark[y, x];

                if (dark == _dark[y, x + 1] && dark == _dark[y + 1, x] && dark == _dark[y + 1, x + 1])
                {
                    penalty += BoxPenalty;
                }
            }
        }

        return penalty;
    }

    /// <summary>Ten points for each 5 % the share of dark modules strays from half.</summary>
    private int Balance()
    {
        var dark = 0;

        foreach (var module in _dark)
        {
            if (module)
            {
                dark++;
            }
        }

        int total = Size * Size;
        int steps = ((Math.Abs((dark * BalanceSteps) - (total * BalanceMiddle)) + total - 1) / total) - 1;

        return Math.Max(0, steps) * BalancePenalty;
    }

    /// <summary>Runs of five or more alike, and the finder's 1:1:3:1:1 with four light modules on a side.</summary>
    private int LinePenalty(int line, bool horizontal)
    {
        var penalty = 0;
        var run = 0;
        var previous = false;

        for (var index = 0; index < Size; index++)
        {
            bool dark = At(line, index, horizontal);
            run = Next(run, index > 0 && dark == previous);
            previous = dark;

            if (run == RunLength)
            {
                penalty += RunPenalty;
            }
            else if (run > RunLength)
            {
                penalty++;
            }
        }

        for (var start = -FinderLikeLight; start + FinderLikeBefore.Length <= Size + FinderLikeLight; start++)
        {
            if (Matches(line, horizontal, start, FinderLikeBefore) || Matches(line, horizontal, start, FinderLikeAfter))
            {
                penalty += FinderLikePenalty;
            }
        }

        return penalty;
    }

    private static int Next(int run, bool continues)
    {
        if (continues)
        {
            return run + 1;
        }

        return 1;
    }

    private bool At(int line, int index, bool horizontal)
    {
        if (horizontal)
        {
            return _dark[line, index];
        }

        return _dark[index, line];
    }

    private bool Matches(int line, bool horizontal, int start, bool[] pattern)
    {
        for (var offset = 0; offset < pattern.Length; offset++)
        {
            int index = start + offset;

            // Outside the symbol is the light quiet zone.
            bool dark = index >= 0 && index < Size && At(line, index, horizontal);

            if (dark != pattern[offset])
            {
                return false;
            }
        }

        return true;
    }

    private void SetFunction(int x, int y, bool dark)
    {
        _dark[y, x] = dark;
        _function[y, x] = true;
    }

    private static bool Bit(int value, int index)
    {
        return ((value >> index) & 1) != 0;
    }

    /// <summary>Bits appended most significant first, read back as bytes.</summary>
    private sealed class BitList
    {
        private readonly List<bool> _bits = [];

        public int Count => _bits.Count;

        public void Add(int value, int length)
        {
            for (var index = length - 1; index >= 0; index--)
            {
                _bits.Add(((value >> index) & 1) != 0);
            }
        }

        public byte[] ToBytes()
        {
            var bytes = new byte[_bits.Count / BitsPerByte];

            for (var index = 0; index < _bits.Count; index++)
            {
                if (_bits[index])
                {
                    bytes[index / BitsPerByte] |= (byte)(1 << (HighBit - (index % BitsPerByte)));
                }
            }

            return bytes;
        }
    }
}

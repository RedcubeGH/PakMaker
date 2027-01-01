// author: Redcube
using System.Buffers.Binary;

readonly record struct MipPatchEntry(int Index, int SizeX, int SizeY, long Offset, int Size, bool IsInline);

static class HexPatcher
{
    // UE4 package file footer tag (0x9E2A83C1 little-endian)
    static readonly byte[] EndMarker = { 0xC1, 0x83, 0x2A, 0x9E };

    // Classic DDS header is 128 bytes (4 magic + 124 header). DX10 adds an extra 20-byte header.
    const int DdsHeaderSizeLegacy = 128;
    const int DdsHeaderSizeDx10 = 148;
    const uint DdsdMipMapCount = 0x20000;

    public static void Patch(string uassetPath, string ddsPath, IReadOnlyList<MipPatchEntry> mips)
    {
        if (mips.Count == 0)
            throw new Exception("no mip levels provided to patch");

        var uasset = File.ReadAllBytes(uassetPath);
        var dds = File.ReadAllBytes(ddsPath);
        var originalLength = uasset.Length;

        var ddsHeaderSize = ParseDdsHeader(dds, mips.Count);

        // Protect the trailing 4-byte UE4 package footer tag if present.
        long protectedEnd = originalLength;
        if (originalLength >= EndMarker.Length && MatchesEndMarker(uasset, originalLength - EndMarker.Length))
            protectedEnd = originalLength - EndMarker.Length;

        // Validate all mip ranges and DDS payload sizes before modifying anything.
        var intervals = new List<(long Start, long End, int Index)>(mips.Count);
        long ddsPos = ddsHeaderSize;

        foreach (var mip in mips)
        {
            if (mip.Size <= 0)
                throw new Exception($"mip {mip.Index} ({mip.SizeX}x{mip.SizeY}): invalid size {mip.Size}");

            if (mip.Offset < 0 || mip.Offset + mip.Size > protectedEnd)
            {
                throw new Exception(
                    $"mip {mip.Index} ({mip.SizeX}x{mip.SizeY}) at offset 0x{mip.Offset:X} " +
                    $"(size {mip.Size:N0}) runs outside the patchable uasset range " +
                    $"(0..0x{protectedEnd:X}, file length {originalLength:N0})");
            }

            if (ddsPos + mip.Size > dds.Length)
            {
                var available = Math.Max(0, dds.Length - ddsPos);
                throw new Exception(
                    $"mip {mip.Index} ({mip.SizeX}x{mip.SizeY}): expected {mip.Size:N0} bytes " +
                    $"from DDS, but only {available:N0} bytes remain. Make sure the DDS matches " +
                    "the original dimensions, format, and mip count.");
            }

            intervals.Add((mip.Offset, mip.Offset + mip.Size, mip.Index));
            ddsPos += mip.Size;
        }

        intervals.Sort((a, b) => a.Start.CompareTo(b.Start));
        for (var i = 1; i < intervals.Count; i++)
        {
            var prev = intervals[i - 1];
            var curr = intervals[i];
            if (curr.Start < prev.End)
            {
                throw new Exception(
                    $"mip ranges overlap: mip {prev.Index} [0x{prev.Start:X}..0x{prev.End:X}) " +
                    $"overlaps mip {curr.Index} [0x{curr.Start:X}..0x{curr.End:X}). Aborting patch.");
            }
        }

        var leftover = dds.Length - ddsPos;
        if (leftover != 0)
        {
            Console.Error.WriteLine(
                $"note: {leftover:N0} unused trailing byte(s) in DDS after reading all {mips.Count} mip(s)");
        }

        // Apply every mip patch in place without touching any bytes outside declared mip regions.
        ddsPos = ddsHeaderSize;
        foreach (var mip in mips)
        {
            Buffer.BlockCopy(dds, checked((int)ddsPos), uasset, checked((int)mip.Offset), mip.Size);
            ddsPos += mip.Size;

            var kind = mip.IsInline ? "inline" : "payload";
            Console.WriteLine(
                $"  mip{mip.Index,-2} {mip.SizeX,5}x{mip.SizeY,-5}  offset=0x{mip.Offset:X}  " +
                $"size={mip.Size:N0} bytes ({kind})  -> patched");
        }

        if (uasset.Length != originalLength)
            throw new Exception("uasset length changed during patching; aborting write");

        File.WriteAllBytes(uassetPath, uasset);
    }

    static int ParseDdsHeader(byte[] dds, int expectedMipCount)
    {
        if (dds.Length < DdsHeaderSizeLegacy ||
            dds[0] != (byte)'D' || dds[1] != (byte)'D' || dds[2] != (byte)'S' || dds[3] != (byte)' ')
        {
            throw new Exception("dds file missing DDS magic header");
        }

        var dwSize = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(4, 4));
        if (dwSize != 124)
            throw new Exception($"invalid DDS header size: expected 124, got {dwSize}");

        var dwFlags = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(8, 4));
        if ((dwFlags & DdsdMipMapCount) != 0)
        {
            var mipMapCount = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(28, 4));
            if (mipMapCount > 0 && mipMapCount < expectedMipCount)
            {
                throw new Exception(
                    $"dds contains only {mipMapCount} mip level(s), but the original uasset expects " +
                    $"{expectedMipCount}. Regenerate the DDS with the full mip chain.");
            }
        }

        // DDS_PIXELFORMAT.dwFourCC lives at file offset 84
        var isDx10 = dds[84] == (byte)'D' && dds[85] == (byte)'X' && dds[86] == (byte)'1' && dds[87] == (byte)'0';
        var headerSize = isDx10 ? DdsHeaderSizeDx10 : DdsHeaderSizeLegacy;

        if (dds.Length < headerSize)
            throw new Exception($"dds file truncated inside {(isDx10 ? "DX10" : "legacy")} header");

        return headerSize;
    }

    static bool MatchesEndMarker(byte[] data, int index)
    {
        return data[index] == EndMarker[0] &&
               data[index + 1] == EndMarker[1] &&
               data[index + 2] == EndMarker[2] &&
               data[index + 3] == EndMarker[3];
    }
}

// author: Redcube
using System.Buffers.Binary;
using CUE4Parse.Encryption.Aes;
using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Versions;

static class PakLookup
{
    const string AesKey = "0x37A0BC3DC2E01D9EB4923CA266A5701F56A4802347F07927FC3FC25C93B31B50";

    const EBulkDataFlags CompressedBulkFlags =
        EBulkDataFlags.BULKDATA_SerializeCompressedZLIB |
        EBulkDataFlags.BULKDATA_CompressedLZO |
        EBulkDataFlags.BULKDATA_SerializeCompressedBitWindow;

    static string FindConfigFile()
    {
        var besideExe = Path.Combine(AppContext.BaseDirectory, "Path.cfg");
        if (File.Exists(besideExe))
            return besideExe;

        const string legacyRelative = "net10.0/Path.cfg";
        if (File.Exists(legacyRelative))
            return legacyRelative;

        throw new Exception($"Path.cfg not found (checked '{besideExe}' and '{legacyRelative}').");
    }

    static string GetPaksPath()
    {
        var path = File.ReadAllText(FindConfigFile()).Trim().Trim('"');
        path = Path.TrimEndingDirectorySeparator(path);

        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            throw new Exception("The path in Path.cfg does not exist.");

        if (!string.Equals(Path.GetFileName(path), "Paks", StringComparison.OrdinalIgnoreCase))
            throw new Exception("The path in Path.cfg must end in a folder named 'Paks'.");

        return path;
    }

    [Obsolete]
    static DefaultFileProvider OpenProvider()
    {
        var provider = new DefaultFileProvider(
            GetPaksPath(),
            SearchOption.TopDirectoryOnly,
            true,
            new VersionContainer(EGame.GAME_SeaOfThieves)
        );

        provider.Initialize();
        provider.SubmitKey(new FGuid(), new FAesKey(AesKey));
        return provider;
    }

    static string FindUassetKey(DefaultFileProvider provider, string assetName)
    {
        var cleanName = Path.GetFileNameWithoutExtension(assetName.Trim());
        var hit = provider.Files.Keys.FirstOrDefault(k =>
            string.Equals(Path.GetFileNameWithoutExtension(k), cleanName, StringComparison.OrdinalIgnoreCase) &&
            k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase));

        if (hit is null)
            throw new Exception($"not found in paks: {cleanName}");

        return hit;
    }

    [Obsolete]
    public static string GetPixelFormat(string assetName)
    {
        using var provider = OpenProvider();
        var hit = FindUassetKey(provider, assetName);
        var packagePath = hit[..^7];
        var texture = provider.LoadPackageObject<UTexture2D>(packagePath);

        if (texture is null)
            throw new Exception("no Texture2D found in package");

        return texture.Format.ToString();
    }

    [Obsolete]
    public static string GetAssetPath(string assetName)
    {
        using var provider = OpenProvider();
        return FindUassetKey(provider, assetName);
    }

    [Obsolete]
    public static (string Format, int SizeX, int SizeY, int MipCount) GetTextureInfo(string assetName)
    {
        using var provider = OpenProvider();
        var hit = FindUassetKey(provider, assetName);
        var packagePath = hit[..^7];
        var texture = provider.LoadPackageObject<UTexture2D>(packagePath);

        if (texture is null)
            throw new Exception("no Texture2D found in package");

        var platformData = texture.PlatformData
            ?? throw new Exception("texture has no PlatformData");
        var mipCount = platformData.Mips?.Length ?? 0;

        return (texture.Format.ToString(), platformData.SizeX, platformData.SizeY, mipCount);
    }

    [Obsolete]
    public static IReadOnlyList<MipPatchEntry> ExportRawAndGetMips(string assetName, string outputUassetPath)
    {
        using var provider = OpenProvider();
        var hit = FindUassetKey(provider, assetName);

        var saved = provider.SavePackage(hit);
        byte[] rawBytes;
        if (saved.TryGetValue(hit, out var exact))
        {
            rawBytes = exact;
        }
        else
        {
            var uassetEntry = saved.FirstOrDefault(kv =>
                kv.Key.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase));
            rawBytes = uassetEntry.Value ?? saved.Values.First();
        }

        var outDir = Path.GetDirectoryName(outputUassetPath);
        if (!string.IsNullOrEmpty(outDir))
            Directory.CreateDirectory(outDir);

        File.WriteAllBytes(outputUassetPath, rawBytes);

        var packagePath = hit[..^7];
        var texture = provider.LoadPackageObject<UTexture2D>(packagePath);

        if (texture is null)
            throw new Exception("no Texture2D found in package");

        var platformData = texture.PlatformData
            ?? throw new Exception("texture has no PlatformData");
        var mips = platformData.Mips;
        if (mips is null || mips.Length == 0)
            throw new Exception("no mips found on texture");

        long bulkDataStartOffset = texture.Owner?.Summary.BulkDataStartOffset ?? 0;
        var entries = new List<MipPatchEntry>(mips.Length);

        for (var i = 0; i < mips.Length; i++)
        {
            var mip = mips[i];
            if (mip?.BulkData is null)
                throw new Exception($"mip {i} has no bulk data");

            var header = mip.BulkData.Header;
            var flags = header.BulkDataFlags;

            if (flags.HasFlag(EBulkDataFlags.BULKDATA_PayloadInSeperateFile))
                throw new Exception($"mip {i} ({mip.SizeX}x{mip.SizeY}) is stored in a separate .ubulk file, which is not supported");

            if ((flags & CompressedBulkFlags) != 0)
                throw new Exception($"mip {i} ({mip.SizeX}x{mip.SizeY}) uses compressed bulk data ({flags}), which is not supported");

            if (flags.HasFlag(EBulkDataFlags.BULKDATA_Unused) || header.SizeOnDisk == 0)
                throw new Exception($"mip {i} ({mip.SizeX}x{mip.SizeY}) is unused or empty on disk (flags={flags}, size={header.SizeOnDisk})");

            if (header.SizeOnDisk > int.MaxValue)
                throw new Exception($"mip {i} ({mip.SizeX}x{mip.SizeY}) size {header.SizeOnDisk} exceeds supported limit");

            var size = (int)header.SizeOnDisk;
            var isEndOfFile = flags.HasFlag(EBulkDataFlags.BULKDATA_PayloadAtEndOfFile);
            long offset;

            if (isEndOfFile)
            {
                // For BULKDATA_PayloadAtEndOfFile, CUE4Parse applies BulkDataStartOffset when
                // BULKDATA_NoOffsetFixUp is absent, yielding the true absolute .uasset offset.
                offset = header.OffsetInFile;
            }
            else
            {
                // In UE 4.10 single-file .uasset packages (Sea of Thieves), inline mips (e.g. flags=0x48,
                // BULKDATA_ForceInlinePayload | BULKDATA_SingleUse) already store an absolute OffsetInFile
                // right after their FByteBulkDataHeader. CUE4Parse 1.2.2 unconditionally adds
                // Summary.BulkDataStartOffset when BULKDATA_NoOffsetFixUp is not set, shifting inline
                // offsets into mip 0. Verify against the serialized FByteBulkDataHeader to pick the true offset.
                offset = ResolveInlineOffset(
                    rawBytes,
                    flags,
                    header.OffsetInFile,
                    bulkDataStartOffset,
                    header.ElementCount,
                    header.SizeOnDisk,
                    i,
                    mip.SizeX,
                    mip.SizeY);
            }

            entries.Add(new MipPatchEntry(i, mip.SizeX, mip.SizeY, offset, size, !isEndOfFile));
        }

        return entries;
    }

    static long ResolveInlineOffset(
        byte[] uasset,
        EBulkDataFlags flags,
        long cueOffset,
        long bulkDataStartOffset,
        int elementCount,
        uint sizeOnDisk,
        int mipIndex,
        int sizeX,
        int sizeY)
    {
        var adjusted = flags.HasFlag(EBulkDataFlags.BULKDATA_NoOffsetFixUp)
            ? cueOffset
            : cueOffset - bulkDataStartOffset;

        if (MatchesInlineHeader(uasset, adjusted, flags, elementCount, sizeOnDisk))
            return adjusted;

        if (cueOffset != adjusted && MatchesInlineHeader(uasset, cueOffset, flags, elementCount, sizeOnDisk))
            return cueOffset;

        throw new Exception(
            $"mip {mipIndex} ({sizeX}x{sizeY}): could not verify inline bulk data header " +
            $"(flags=0x{(uint)flags:X}, size={sizeOnDisk}, adjusted=0x{adjusted:X}, cueOffset=0x{cueOffset:X})");
    }

    static bool MatchesInlineHeader(
        byte[] uasset,
        long payloadOffset,
        EBulkDataFlags expectedFlags,
        int expectedElementCount,
        uint expectedSizeOnDisk)
    {
        var size64 = expectedFlags.HasFlag(EBulkDataFlags.BULKDATA_Size64Bit);
        var baseHeaderSize = size64 ? 28 : 20;
        var expectedFlagsClean = (uint)(expectedFlags & ~EBulkDataFlags.BULKDATA_BadDataVersion);

        foreach (var extraTail in new[] { 0, 2 })
        {
            var headerStart = payloadOffset - baseHeaderSize - extraTail;
            if (headerStart < 0 || payloadOffset + expectedSizeOnDisk > uasset.Length)
                continue;

            var span = uasset.AsSpan((int)headerStart, baseHeaderSize);
            var fileFlags = BinaryPrimitives.ReadUInt32LittleEndian(span[..4]);

            var hasBadDataVersion = (fileFlags & (uint)EBulkDataFlags.BULKDATA_BadDataVersion) != 0;
            if (hasBadDataVersion != (extraTail == 2))
                continue;

            if ((fileFlags & ~(uint)EBulkDataFlags.BULKDATA_BadDataVersion) != expectedFlagsClean)
                continue;

            long fileElementCount;
            long fileSizeOnDisk;
            long fileOffsetInFile;

            if (size64)
            {
                fileElementCount = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(4, 8));
                fileSizeOnDisk = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(12, 8));
                fileOffsetInFile = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(20, 8));
            }
            else
            {
                fileElementCount = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(4, 4));
                fileSizeOnDisk = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, 4));
                fileOffsetInFile = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(12, 8));
            }

            if (fileElementCount == expectedElementCount &&
                fileSizeOnDisk == expectedSizeOnDisk &&
                fileOffsetInFile == payloadOffset)
            {
                return true;
            }
        }

        return false;
    }
}

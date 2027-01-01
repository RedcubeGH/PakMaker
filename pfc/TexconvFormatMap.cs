// author: Redcube
static class TexconvFormatMap
{
    static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        // Block-compressed (BCn)
        ["PF_DXT1"] = "BC1_UNORM",
        ["PF_DXT3"] = "BC2_UNORM",
        ["PF_DXT5"] = "BC3_UNORM",
        ["PF_BC4"] = "BC4_UNORM",
        ["PF_BC5"] = "BC5_UNORM",
        ["PF_BC6H"] = "BC6H_UF16",
        ["PF_BC7"] = "BC7_UNORM",

        // Uncompressed integer formats
        ["PF_B8G8R8A8"] = "B8G8R8A8_UNORM",
        ["PF_R8G8B8A8"] = "R8G8B8A8_UNORM",
        ["PF_A8R8G8B8"] = "B8G8R8A8_UNORM", // channel order differs; texconv cannot reorder BGRA<->ARGB
        ["PF_G8"] = "R8_UNORM",
        ["PF_R8"] = "R8_UNORM",
        ["PF_R8G8"] = "R8G8_UNORM",
        ["PF_G16"] = "R16_UNORM",
        ["PF_G16R16"] = "R16G16_UNORM",
        ["PF_A16B16G16R16"] = "R16G16B16A16_UNORM",
        ["PF_R16G16B16A16_UNORM"] = "R16G16B16A16_UNORM",
        ["PF_A2B10G10R10"] = "R10G10B10A2_UNORM",

        // Floating-point formats
        ["PF_FloatRGBA"] = "R16G16B16A16_FLOAT",
        ["PF_R32_FLOAT"] = "R32_FLOAT",
        ["PF_G16R16F"] = "R16G16_FLOAT",
        ["PF_A32B32G32R32F"] = "R32G32B32A32_FLOAT",
    };

    static readonly Dictionary<string, string> UnsupportedFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PF_ETC1"] = "mobile-only ETC1 -- texconv can't encode this, need a separate ETC/ASTC tool",
        ["PF_ETC2_RGB"] = "mobile-only ETC2 -- texconv can't encode this, need a separate ETC/ASTC tool",
        ["PF_ETC2_RGBA"] = "mobile-only ETC2 -- texconv can't encode this, need a separate ETC/ASTC tool",
        ["PF_ASTC_4x4"] = "mobile-only ASTC -- texconv can't encode this, need a separate ASTC tool",
        ["PF_ASTC_6x6"] = "mobile-only ASTC -- texconv can't encode this, need a separate ASTC tool",
        ["PF_ASTC_8x8"] = "mobile-only ASTC -- texconv can't encode this, need a separate ASTC tool",
        ["PF_ASTC_10x10"] = "mobile-only ASTC -- texconv can't encode this, need a separate ASTC tool",
        ["PF_ASTC_12x12"] = "mobile-only ASTC -- texconv can't encode this, need a separate ASTC tool",
        ["PF_PVRTC2"] = "mobile-only PVRTC -- texconv can't encode this, need a separate PVRTC tool",
        ["PF_PVRTC4"] = "mobile-only PVRTC -- texconv can't encode this, need a separate PVRTC tool",
        ["PF_ATC_RGB"] = "mobile-only ATC -- texconv can't encode this, need a separate ATC tool",
        ["PF_ATC_RGBA_E"] = "mobile-only ATC -- texconv can't encode this, need a separate ATC tool",
        ["PF_ATC_RGBA_I"] = "mobile-only ATC -- texconv can't encode this, need a separate ATC tool",
    };

    public static string? Resolve(string pixelFormat, out string? reason)
    {
        if (UnsupportedFormats.TryGetValue(pixelFormat, out var unsupportedReason))
        {
            reason = $"{pixelFormat} is not supported -- {unsupportedReason}";
            return null;
        }

        if (Map.TryGetValue(pixelFormat, out var tcFormat))
        {
            reason = null;
            return tcFormat;
        }

        var known = string.Join(", ", Map.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
        reason = $"no texconv mapping for {pixelFormat} yet. Known formats: {known}. " +
                 "Add an entry to TexconvFormatMap.cs if you know the matching DXGI format name.";
        return null;
    }
}

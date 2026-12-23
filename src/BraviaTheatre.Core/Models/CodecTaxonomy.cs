using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BraviaTheatre.Core.Models;

/// <summary>A sound format for display: the name people know it by, and the variant playing.</summary>
public readonly record struct CodecLabel(string Title, string? Detail = null);

public static class CodecTaxonomy
{
    private readonly record struct CodecInfo(string BadgeKind, string Title, string? Detail = null);

    private static readonly Dictionary<string, CodecInfo> CodecMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // Dolby Atmos
        ["dolby_atmos_truehd"] = new("atmos_truehd", "Dolby Atmos", "TrueHD"),
        ["dolby_atmos_mat"] = new("atmos", "Dolby Atmos", "MAT"),
        ["dolby_atmos_digital_plus"] = new("atmos", "Dolby Atmos", "Digital Plus"),
        ["dolby_atmos"] = new("atmos", "Dolby Atmos"),
        ["atmos"] = new("atmos", "Dolby Atmos"),

        // Dolby Audio
        ["dolby_digital_truehd"] = new("truehd", "Dolby TrueHD"),
        ["dolby_digital_plus"] = new("ddplus", "Dolby Digital Plus"),
        ["dolby_mat"] = new("ddplus", "Dolby MAT"),
        ["dolby_audio"] = new("ddplus", "Dolby Audio"),
        ["ddplus"] = new("ddplus", "Dolby Digital Plus"),
        ["dd_plus"] = new("ddplus", "Dolby Digital Plus"),
        ["eac3"] = new("ddplus", "Dolby Digital Plus"),
        ["e_ac3"] = new("ddplus", "Dolby Digital Plus"),
        ["e_ac_3"] = new("ddplus", "Dolby Digital Plus"),
        ["dolby_digital"] = new("dd", "Dolby Digital"),
        ["dd"] = new("dd", "Dolby Digital"),
        ["ac3"] = new("dd", "Dolby Digital"),
        ["ac_3"] = new("dd", "Dolby Digital"),

        // DTS and IMAX Enhanced
        ["dts_x"] = new("dtsx", "DTS:X"),
        ["dtsx"] = new("dtsx", "DTS:X"),
        ["dts_x_master_audio"] = new("dtsx", "DTS:X", "Master Audio"),
        ["dts_x_high_resolution"] = new("dtsx", "DTS:X", "High Resolution"),
        ["dts_x_imax"] = new("imax", "IMAX Enhanced", "DTS:X"),
        ["imax_dts_x"] = new("imax", "IMAX Enhanced", "DTS:X"),
        ["imax_dts"] = new("imax", "IMAX Enhanced", "DTS"),
        ["dts_hd_master_audio"] = new("dtshd", "DTS-HD", "Master Audio"),
        ["dts_hd_high_resolution"] = new("dtshd", "DTS-HD", "High Resolution"),
        ["dts_hd"] = new("dtshd", "DTS-HD"),
        ["dtshd"] = new("dtshd", "DTS-HD"),
        ["dts_es_6_1_matrix"] = new("dts", "DTS-ES", "Matrix 6.1"),
        ["dts_es_6_1_discrete"] = new("dts", "DTS-ES", "Discrete 6.1"),
        ["dts_es_8ch_discrete"] = new("dts", "DTS-ES", "Discrete 8 ch"),
        ["dts_96_24"] = new("dts", "DTS 96/24"),
        ["dts_express"] = new("dts", "DTS Express"),
        ["dts_unknown"] = new("dts", "DTS", "Digital Surround"),
        ["dts"] = new("dts", "DTS", "Digital Surround"),

        // Uncompressed, music, and spatial formats
        ["lpcm"] = new("lpcm", "LPCM"),
        ["pcm"] = new("lpcm", "PCM"),
        ["linear_pcm"] = new("lpcm", "Linear PCM"),
        ["multichannel_pcm"] = new("lpcm", "Multichannel PCM"),
        ["mpeg_2_aac"] = new("aac", "AAC", "MPEG-2"),
        ["mpeg_4_aac"] = new("aac", "AAC", "MPEG-4"),
        ["aac"] = new("aac", "AAC"),
        ["dsd"] = new("dsd", "DSD"),
        ["360_reality_audio"] = new("360ra", "360 Reality Audio"),
        ["360ra"] = new("360ra", "360 Reality Audio"),

        // Non-playing values are normally cleared by BraviaEngine first.
        ["imax_off"] = new("idle", "IMAX Off"),
        ["no_audio"] = new("idle", "No Audio"),
        ["none"] = new("idle", "No Audio"),
        ["unknown"] = new("idle", "Unknown")
    };

    public static string Classify(string? rawCodec)
    {
        var clean = Normalize(rawCodec);
        if (clean.Length == 0)
            return "idle";

        if (CodecMap.TryGetValue(clean, out var info))
            return info.BadgeKind;

        if (clean.Contains("imax") && clean.Contains("dts")) return "imax";
        if (clean.Contains("atmos")) return "atmos";
        if (clean.Contains("truehd")) return "truehd";
        if (clean.Contains("digital_plus") || clean.Contains("ddplus") || clean.Contains("dd_plus") ||
            clean.Contains("eac3") || clean.Contains("e_ac3") || clean.Contains("e_ac_3")) return "ddplus";
        if (clean.Contains("dts_x") || clean.Contains("dtsx")) return "dtsx";
        if (clean.Contains("dts_hd") || clean.Contains("dtshd")) return "dtshd";
        if (clean.Contains("dts")) return "dts";
        if (clean.Contains("dsd")) return "dsd";
        if (clean.Contains("pcm")) return "lpcm";
        if (clean.Contains("dolby") || clean.Contains("ac3") || clean.Contains("ac_3")) return "dd";
        if (clean.Contains("360")) return "360ra";
        if (clean.Contains("aac")) return "aac";

        return "idle";
    }

    /// <summary>Whether the value names a sound at all; the soundbar also reports "none" and "unknown".</summary>
    public static bool IsPlaying(string? rawCodec) =>
        Normalize(rawCodec) is not ("" or "none" or "no_audio" or "unknown");

    public static CodecLabel Describe(string? rawCodec)
    {
        if (string.IsNullOrWhiteSpace(rawCodec))
            return new("Idle");

        return CodecMap.TryGetValue(Normalize(rawCodec), out var info)
            ? new(info.Title, info.Detail)
            : new(rawCodec.Trim().ToUpperInvariant());
    }

    /// <summary>A channel layout with its unit, such as "7.1 ch"; null when none is reported.</summary>
    public static string? FormatChannel(string? channel)
    {
        if (string.IsNullOrWhiteSpace(channel)) return null;
        channel = channel.Trim();
        return channel.EndsWith("ch", StringComparison.OrdinalIgnoreCase) ? channel : $"{channel} ch";
    }

    /// <summary>The format on one line, such as "Dolby Atmos · TrueHD · 7.1 ch".</summary>
    public static string FormatHumanReadable(string? rawCodec, string? channel = null)
    {
        var label = Describe(rawCodec);
        return JoinParts(label.Title, label.Detail, string.IsNullOrWhiteSpace(rawCodec) ? null : FormatChannel(channel));
    }

    /// <summary>Joins the parts that are there, the way every line about the sound is written.</summary>
    public static string JoinParts(params string?[] parts) =>
        string.Join(" · ", parts.Where(part => !string.IsNullOrEmpty(part)));

    private static string Normalize(string? rawCodec)
    {
        if (string.IsNullOrWhiteSpace(rawCodec)) return string.Empty;

        var source = rawCodec.Trim().Replace("+", " plus ", StringComparison.Ordinal);
        var result = new StringBuilder(source.Length);
        var separatorPending = false;

        foreach (var character in source)
        {
            if (char.IsLetterOrDigit(character))
            {
                if (separatorPending && result.Length > 0)
                    result.Append('_');
                result.Append(char.ToLowerInvariant(character));
                separatorPending = false;
            }
            else
            {
                separatorPending = result.Length > 0;
            }
        }

        return result.ToString();
    }
}

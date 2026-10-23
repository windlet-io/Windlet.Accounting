using System.Text;

namespace Domain.Services;

/// <summary>
/// User/agent-written text is hostile until proven otherwise (platform rule, CLAUDE.md): NFC → strip
/// C0/C1 controls and the BOM (tab/CR/LF kept only for prose) → refuse lone surrogates → trim → THEN
/// bound the length. Returns null when nothing usable is left or the text is unencodable/too long.
/// </summary>
public static class InputText
{
    private const char ByteOrderMark = '﻿';

    public static string? Sanitise(string? raw, int maxLength, bool multiline = false)
    {
        if (raw is null) return null;
        var text = raw.Normalize(NormalizationForm.FormC);
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) return null;
                sb.Append(c).Append(text[++i]);
                continue;
            }
            if (char.IsLowSurrogate(c)) return null;
            if (c == ByteOrderMark) continue;
            if (char.IsControl(c))
            {
                if (multiline && c is '\t' or '\n' or '\r') sb.Append(c);
                continue;
            }
            sb.Append(c);
        }
        var result = sb.ToString().Trim();
        if (result.Length == 0 || result.Length > maxLength) return null;
        return result;
    }
}

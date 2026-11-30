using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal static class DataBlockText
{
    internal const string OpeningPattern = @"^(?:\|\s*)?""?(?<ticks>`{3,})(?:[A-Za-z][A-Za-z0-9_.+-]*)?$";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> Regexes =
        new ConcurrentDictionary<(string, RegexOptions), Regex>();

    internal static Regex GetRegex(string pattern, RegexOptions options = RegexOptions.None)
    {
        return Regexes.GetOrAdd((pattern, options | RegexOptions.CultureInvariant),
            key => new Regex(key.Pattern, key.Options, Timeout));
    }

    internal static string NormalizeBreaks(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("入力テキストが空です。");
        string text = NormalizeMarkdownLines(source);
        return GetRegex(@"\n?[ \t]*<br\s*/?>[ \t]*\n?", RegexOptions.IgnoreCase).Replace(text, "\n");
    }

    internal static string NormalizeMarkdownLines(string source)
    {
        string text = source.Replace("\r\n", "\n").Replace('\r', '\n');
        if (!text.Contains("\\`")) return text;

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimStart();
            if (!line.Contains("\\`") || !line.EndsWith("\\", StringComparison.Ordinal)) continue;
            var opening = OpeningFence(NormalizeFenceLine(line.Substring(0, line.Length - 1)));
            if (!opening.Success) continue;

            // 貼り付け時に全行へ付いた改行記号だけを外す。本文内のバックスラッシュは保持する。
            int end = i + 1;
            while (end < lines.Length && lines[end].EndsWith("\\", StringComparison.Ordinal)) end++;
            if (end == lines.Length) continue;
            string closing = NormalizeFenceLine(lines[end]);
            if (!GetRegex(@"^`{3,}$").IsMatch(closing) || closing.Length < opening.Groups["ticks"].Length) continue;
            for (; i < end; i++) lines[i] = lines[i].Substring(0, lines[i].Length - 1);
        }
        return string.Join("\n", lines);
    }

    internal static List<string> SplitPlainByCategory(string text, Func<string, bool> matchesCategory)
    {
        var lines = text.Split('\n');
        var blocks = new List<string>();
        int start = 0;
        for (int i = 1; i + 1 < lines.Length; i++)
        {
            if (!GetRegex(@"^《[^《》]+》$").IsMatch(lines[i].Trim())) continue;
            int next = i + 1;
            while (next < lines.Length && string.IsNullOrWhiteSpace(lines[next])) next++;
            if (next == lines.Length || !matchesCategory(lines[next].Trim())) continue;
            blocks.Add(string.Join("\n", lines, start, i - start));
            start = i;
        }
        blocks.Add(string.Join("\n", lines, start, lines.Length - start));
        return blocks;
    }

    internal static List<string> ReadBlocks(string text, string kind, bool keepFences = true,
        Func<string, List<string>> splitPlain = null, string openingPattern = OpeningPattern)
    {
        string[] lines = text.Split('\n');
        bool fenced = lines.Any(x => OpeningFence(NormalizeFenceLine(x, openingPattern), openingPattern).Success);
        if (!fenced)
        {
            string plain = text.Trim();
            if (plain.Length >= 2 && plain.StartsWith("|", StringComparison.Ordinal) &&
                plain.EndsWith("|", StringComparison.Ordinal))
                plain = plain.Substring(1, plain.Length - 2).Trim();
            return splitPlain == null ? new List<string> { plain } : splitPlain(plain);
        }

        var blocks = new List<string>();
        var body = new List<string>();
        bool inside = false;
        bool quoted = false;
        int openingFenceLength = 0;
        foreach (string raw in lines)
        {
            string line = NormalizeFenceLine(raw, openingPattern);
            if (!inside)
            {
                if (line.Length == 0 || line == "|" || GetRegex(@"^\|\s*:?-{3,}:?\s*\|$").IsMatch(line)) continue;
                Match opening = OpeningFence(line, openingPattern);
                if (!opening.Success)
                {
                    if (line.StartsWith("《", StringComparison.Ordinal) || line.StartsWith("【", StringComparison.Ordinal))
                        throw new InvalidOperationException(kind + "の行がコードブロック外にあります：" + raw);
                    continue;
                }
                quoted = line.Contains("\"");
                openingFenceLength = opening.Groups["ticks"].Value.Length;
                inside = true;
                body.Clear();
                continue;
            }

            Match closing = GetRegex(@"^(?<ticks>`{3,})""?\s*\|?$").Match(line);
            if (closing.Success && closing.Groups["ticks"].Value.Length >= openingFenceLength)
            {
                string block = string.Join("\n", body);
                if (quoted) block = block.Replace("\"\"", "\"");
                blocks.Add(keepFences ? "```\n" + block + "\n```" : block);
                inside = false;
                continue;
            }
            body.Add(raw);
        }
        if (inside) throw new InvalidOperationException("末尾のコードフェンスがありません。");
        if (blocks.Count == 0) throw new InvalidOperationException(kind + "のコードブロックがありません。");
        return blocks;
    }

    internal static Match OpeningFence(string line, string openingPattern = OpeningPattern)
    {
        return GetRegex(openingPattern).Match(line);
    }

    internal static string NormalizeFenceLine(string raw, string openingPattern = OpeningPattern)
    {
        string line = raw.Trim();
        if (!line.Contains("\\`")) return line;
        string candidate = line.Replace("\\`", "`");
        return OpeningFence(candidate, openingPattern).Success || GetRegex(@"^`{3,}""?\s*\|?$").IsMatch(candidate) ? candidate : line;
    }
}

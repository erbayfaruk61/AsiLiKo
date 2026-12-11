using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AsiLiKo.Module.Ring.Services;

public sealed partial class DocumentConvertService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".html", ".htm", ".txt"
    };

    public bool IsSupported(string filePath)
        => SupportedExtensions.Contains(Path.GetExtension(filePath));

    public string Convert(string sourceFilePath, string targetFormat, string? targetDirectory = null)
    {
        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Kaynak belge bulunamadı.", sourceFilePath);

        string srcExt = Path.GetExtension(sourceFilePath).ToLowerInvariant();
        string fmt = targetFormat.Trim().ToLowerInvariant();
        string content = File.ReadAllText(sourceFilePath, Encoding.UTF8);

        string result = (srcExt, fmt) switch
        {
            (".md" or ".markdown", "html") => MarkdownToHtml(content, Path.GetFileNameWithoutExtension(sourceFilePath)),
            (".md" or ".markdown", "txt") => MarkdownToPlainText(content),
            (".html" or ".htm", "txt") => HtmlToPlainText(content),
            (".html" or ".htm", "md") => HtmlToMarkdown(content),
            (".txt", "html") => PlainTextToHtml(content, Path.GetFileNameWithoutExtension(sourceFilePath)),
            (".txt", "md") => content,
            _ when fmt == srcExt.TrimStart('.') => content,
            _ => throw new NotSupportedException($"'{srcExt}' -> '{fmt}' belge dönüşümü desteklenmiyor.")
        };

        string dir = !string.IsNullOrEmpty(targetDirectory) && Directory.Exists(targetDirectory)
            ? targetDirectory
            : Path.GetDirectoryName(sourceFilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        string baseName = Path.GetFileNameWithoutExtension(sourceFilePath);
        string outPath = Path.Combine(dir, $"{baseName}.{fmt}");
        int counter = 1;
        while (File.Exists(outPath))
        {
            outPath = Path.Combine(dir, $"{baseName}_{counter++}.{fmt}");
        }

        File.WriteAllText(outPath, result, Encoding.UTF8);
        return outPath;
    }

    private static string MarkdownToHtml(string md, string title)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"tr\"><head><meta charset=\"utf-8\">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(title)}</title>");
        sb.AppendLine("<style>body{font-family:system-ui,sans-serif;max-width:800px;margin:40px auto;padding:0 20px;line-height:1.6;color:#1e293b}pre,code{background:#f1f5f9;padding:2px 6px;border-radius:4px}pre{padding:12px;overflow:auto}</style>");
        sb.AppendLine("</head><body>");

        bool inCode = false;
        foreach (string rawLine in md.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine;
            if (line.TrimStart().StartsWith("```"))
            {
                sb.AppendLine(inCode ? "</code></pre>" : "<pre><code>");
                inCode = !inCode;
                continue;
            }
            if (inCode)
            {
                sb.AppendLine(WebUtility.HtmlEncode(line));
                continue;
            }

            if (line.StartsWith("### ")) sb.AppendLine($"<h3>{FormatInlineMd(line[4..])}</h3>");
            else if (line.StartsWith("## ")) sb.AppendLine($"<h2>{FormatInlineMd(line[3..])}</h2>");
            else if (line.StartsWith("# ")) sb.AppendLine($"<h1>{FormatInlineMd(line[2..])}</h1>");
            else if (line.StartsWith("- ") || line.StartsWith("* ")) sb.AppendLine($"<li>{FormatInlineMd(line[2..])}</li>");
            else if (string.IsNullOrWhiteSpace(line)) sb.AppendLine("<br/>");
            else sb.AppendLine($"<p>{FormatInlineMd(line)}</p>");
        }

        if (inCode) sb.AppendLine("</code></pre>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string FormatInlineMd(string text)
    {
        string encoded = WebUtility.HtmlEncode(text);
        encoded = BoldRegex().Replace(encoded, "<strong>$1</strong>");
        encoded = ItalicRegex().Replace(encoded, "<em>$1</em>");
        encoded = InlineCodeRegex().Replace(encoded, "<code>$1</code>");
        return encoded;
    }

    private static string MarkdownToPlainText(string md)
    {
        string s = HeadingPrefixRegex().Replace(md, "");
        s = s.Replace("**", "").Replace("__", "").Replace("`", "");
        return s.Trim();
    }

    private static string HtmlToPlainText(string html)
    {
        string s = ScriptStyleRegex().Replace(html, "");
        s = BlockTagRegex().Replace(s, "\n");
        s = AnyTagRegex().Replace(s, "");
        return WebUtility.HtmlDecode(s).Trim();
    }

    private static string HtmlToMarkdown(string html)
    {
        string s = ScriptStyleRegex().Replace(html, "");
        s = Regex.Replace(s, "<h1[^>]*>(.*?)</h1>", "# $1\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, "<h2[^>]*>(.*?)</h2>", "## $1\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, "<h3[^>]*>(.*?)</h3>", "### $1\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, "<li[^>]*>(.*?)</li>", "- $1\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, "<strong[^>]*>(.*?)</strong>|<b[^>]*>(.*?)</b>", "**$1$2**", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = BlockTagRegex().Replace(s, "\n");
        s = AnyTagRegex().Replace(s, "");
        return WebUtility.HtmlDecode(s).Trim();
    }

    private static string PlainTextToHtml(string txt, string title)
    {
        string encoded = WebUtility.HtmlEncode(txt).Replace("\r\n", "\n").Replace("\n", "<br/>\n");
        return $"<!DOCTYPE html>\n<html lang=\"tr\"><head><meta charset=\"utf-8\"><title>{WebUtility.HtmlEncode(title)}</title></head>\n<body style=\"font-family:system-ui,sans-serif;max-width:800px;margin:40px auto;line-height:1.6\">{encoded}</body></html>";
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"\*(.+?)\*")]
    private static partial Regex ItalicRegex();

    [GeneratedRegex(@"`(.+?)`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"^#{1,6}\s+", RegexOptions.Multiline)]
    private static partial Regex HeadingPrefixRegex();

    [GeneratedRegex(@"<(script|style)[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"</?(p|div|br|h[1-6]|li|tr)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTagRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTagRegex();
}

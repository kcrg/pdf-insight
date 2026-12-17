using System.Text;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Api.Ai;

internal static class DocumentChunks
{
    private const string PageSeparator = "\n\n";

    public static List<string> Split(
        IReadOnlyList<PdfPageText> pages,
        int maxCharacters,
        int maxChunks,
        CancellationToken cancellationToken)
    {
        var chunks = new List<string>(maxChunks);
        var current = new StringBuilder();

        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var heading = $"[Page {page.Number}]\n";
            var pageBudget = maxCharacters - heading.Length - PageSeparator.Length;
            if (pageBudget < 0 || (pageBudget == 0 && page.Text.Length != 0))
            {
                throw TooLong();
            }

            var remaining = page.Text.AsSpan();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (remaining.Length <= pageBudget)
                {
                    if (remaining.Length > pageBudget - current.Length)
                    {
                        Flush();
                    }

                    current.Append(heading).Append(remaining).Append(PageSeparator);
                    break;
                }

                Flush();
                var length = FindSplit(remaining, pageBudget);
                if (length == 0)
                {
                    throw TooLong();
                }

                current.Append(heading).Append(remaining[..length]).Append(PageSeparator);
                remaining = remaining[length..];
                Flush();
            }
        }

        Flush();
        return chunks;

        void Flush()
        {
            if (current.Length == 0)
            {
                return;
            }

            if (chunks.Count == maxChunks)
            {
                throw TooLong();
            }

            chunks.Add(current.ToString());
            current.Clear();
        }
    }

    private static int FindSplit(ReadOnlySpan<char> text, int limit)
    {
        var tail = text[(limit / 2)..limit];
        var lf = tail.LastIndexOf("\n\n", StringComparison.Ordinal);
        var crlf = tail.LastIndexOf("\r\n\r\n", StringComparison.Ordinal);
        var paragraph = Math.Max(lf < 0 ? 0 : lf + 2, crlf < 0 ? 0 : crlf + 4);
        if (paragraph > 0)
        {
            return (limit / 2) + paragraph;
        }

        var newline = tail.LastIndexOf('\n');
        if (newline >= 0)
        {
            return (limit / 2) + newline + 1;
        }

        for (var index = limit - 1; index >= limit / 2; index--)
        {
            if (char.IsWhiteSpace(text[index]) && !(text[index] == '\r' && text[index + 1] == '\n'))
            {
                return index + 1;
            }
        }

        var splitsSurrogate = char.IsHighSurrogate(text[limit - 1]) && char.IsLowSurrogate(text[limit]);
        var splitsLineBreak = text[limit - 1] == '\r' && text[limit] == '\n';
        return splitsSurrogate || splitsLineBreak ? limit - 1 : limit;
    }

    private static OpenRouterException TooLong() => new(OpenRouterFailure.DocumentTooLong);
}

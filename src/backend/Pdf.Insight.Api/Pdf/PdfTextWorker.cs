using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pdf.Insight.Api.Analysis;

namespace Pdf.Insight.Api.Pdf;

internal static class PdfTextWorker
{
    public const string Command = "--pdf-text-worker";

    private const int ExtractionErrorBase = 60;

    public static async Task<PdfPageText[]> ExtractAsync(
        ReadOnlyMemory<byte> pdf, int maxPages, int maxTextCharacters, CancellationToken cancellationToken)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The API executable path is unavailable.");
        var runsInApi = Assembly.GetEntryAssembly() == typeof(PdfTextWorker).Assembly;
        var startInfo = PdfProcess.CreateStartInfo(
            runsInApi ? executable : Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet");
        if (!runsInApi)
        {
            startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Pdf.Insight.Api.dll"));
        }
        else if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }

        foreach (var key in startInfo.Environment.Keys
            .Where(key => key.Equals("Ai__ApiKey", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("Ai:ApiKey", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            startInfo.Environment.Remove(key);
        }

        startInfo.ArgumentList.Add(Command);
        startInfo.ArgumentList.Add(maxPages.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add(maxTextCharacters.ToString(CultureInfo.InvariantCulture));
        // JSON string escaping can use up to six bytes per UTF-16 code unit.
        var maxOutputBytes = (int)Math.Min(int.MaxValue, 6L * maxTextCharacters + 128L * maxPages + 32);
        var (exitCode, output) = await PdfProcess.RunAsync(
            startInfo, pdf, maxOutputBytes, PdfExtractionError.DocumentTooLong, cancellationToken);
        if (exitCode == 0)
        {
            var pages = JsonSerializer.Deserialize(output.AsSpan(), PdfTextWorkerJsonContext.Default.PdfPageTextArray);
            cancellationToken.ThrowIfCancellationRequested();
            return pages ?? throw new InvalidOperationException("The PDF worker returned no pages.");
        }

        var error = (PdfExtractionError)(exitCode - ExtractionErrorBase);
        throw error switch
        {
            PdfExtractionError.InvalidPdf or PdfExtractionError.PasswordRequired or PdfExtractionError.DocumentTooLong =>
                new PdfExtractionException(error),
            _ => new InvalidOperationException("The PDF worker exited unexpectedly."),
        };
    }

    public static async Task<int> RunAsync(string[] args)
    {
        if (args is not [Command, var pages, var characters] ||
            !int.TryParse(pages, NumberStyles.None, CultureInfo.InvariantCulture, out var maxPages) || maxPages <= 0 ||
            !int.TryParse(characters, NumberStyles.None, CultureInfo.InvariantCulture, out var maxTextCharacters) ||
            maxTextCharacters <= 0)
        {
            return 64;
        }

        try
        {
            using var input = Console.OpenStandardInput();
            var pdf = await PdfProcess.ReadAsync(
                input, AnalyzeEndpoint.MaxFileBytes, PdfExtractionError.InvalidPdf, CancellationToken.None);
            var extracted = PdfTextExtractor.Extract(pdf, maxPages, maxTextCharacters);
            using var output = Console.OpenStandardOutput();
            await JsonSerializer.SerializeAsync(output, extracted, PdfTextWorkerJsonContext.Default.PdfPageTextArray);
            return 0;
        }
        catch (PdfExtractionException exception)
        {
            return ExtractionErrorBase + (int)exception.Error;
        }
    }
}

[JsonSerializable(typeof(PdfPageText[]))]
internal sealed partial class PdfTextWorkerJsonContext : JsonSerializerContext;

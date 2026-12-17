using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;

namespace Pdf.Insight.Api.Pdf;

internal static class PdfProcess
{
    public static ProcessStartInfo CreateStartInfo(string fileName) => new()
    {
        FileName = fileName,
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true,
    };

    public static async Task<(int ExitCode, ArraySegment<byte> Output)> RunAsync(
        ProcessStartInfo startInfo,
        ReadOnlyMemory<byte> input,
        int maxOutputBytes,
        PdfExtractionError outputLimitError,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start PDF processing.");
        var writing = WriteAsync(process.StandardInput.BaseStream, input, cancellationToken);
        var reading = ReadAsync(process.StandardOutput.BaseStream, maxOutputBytes, outputLimitError, cancellationToken);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
        try
        {
            // WaitAsync also cancels the wait when the operating system cannot cancel a pipe read.
            var output = await reading.WaitAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            await writing.WaitAsync(cancellationToken);
            await errors.WaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return (process.ExitCode, output);
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception exception) when ((exception is InvalidOperationException or Win32Exception) && process.HasExited)
                {
                    // The process has already finished.
                }
            }

            await process.WaitForExitAsync();
            await DrainAsync(writing);
            await DrainAsync(reading);
            await DrainAsync(errors);
        }
    }

    public static async Task<ArraySegment<byte>> ReadAsync(
        Stream source,
        int maxBytes,
        PdfExtractionError limitError,
        CancellationToken cancellationToken)
    {
        using var result = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(32 * 1024);
        try
        {
            int count;
            while ((count = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) != 0)
            {
                if (result.Length + count > maxBytes)
                {
                    throw new PdfExtractionException(limitError);
                }

                result.Write(buffer.AsSpan(0, count));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }

        return new ArraySegment<byte>(result.GetBuffer(), 0, (int)result.Length);
    }

    private static async Task WriteAsync(Stream output, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        using (output)
        {
            await output.WriteAsync(input, cancellationToken);
        }
    }

    private static async Task DrainAsync(Task transfer)
    {
        try
        {
            await transfer;
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or PdfExtractionException)
        {
            // Propagate the original operation's error after cleanup.
        }
    }
}

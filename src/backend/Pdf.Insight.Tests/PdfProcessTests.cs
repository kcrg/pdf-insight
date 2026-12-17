using System.Diagnostics;
using NUnit.Framework;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Tests;

public sealed class PdfProcessTests
{
    [Test]
    public async Task CancellingAStalledPipe_TerminatesAndReapsTheWorker()
    {
        var directory = Directory.CreateTempSubdirectory("pdf-insight-worker-");
        var marker = Path.Combine(directory.FullName, "pid");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var startInfo = CreateStalledWorker(marker);
            var running = PdfProcess.RunAsync(
                startInfo, ReadOnlyMemory<byte>.Empty, 128, PdfExtractionError.DocumentTooLong, timeout.Token);

            var processId = 0;
            while (!File.Exists(marker) || !int.TryParse(await File.ReadAllTextAsync(marker, timeout.Token), out processId))
            {
                await Task.Delay(20, timeout.Token);
            }

            using var worker = Process.GetProcessById(processId);
            Assert.That(worker.HasExited, Is.False);
            await timeout.CancelAsync();
            Assert.That(async () => await running.WaitAsync(TimeSpan.FromSeconds(5)),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(worker.HasExited, Is.True);
        }
        finally
        {
            File.Delete(marker);
            directory.Delete();
        }
    }

    private static ProcessStartInfo CreateStalledWorker(string marker)
    {
        var startInfo = PdfProcess.CreateStartInfo(OperatingSystem.IsWindows() ? "powershell.exe" : "/bin/sh");
        startInfo.Environment["PDF_INSIGHT_WORKER_PID_FILE"] = marker;
        if (OperatingSystem.IsWindows())
        {
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add(
                "[IO.File]::WriteAllText($env:PDF_INSIGHT_WORKER_PID_FILE, [string]$PID); Start-Sleep -Seconds 30");
        }
        else
        {
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add("""printf '%s' "$$" > "$PDF_INSIGHT_WORKER_PID_FILE"; exec sleep 30""");
        }

        return startInfo;
    }
}

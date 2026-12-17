using Pdf.Insight.Api;
using Pdf.Insight.Api.Pdf;

if (args is [PdfTextWorker.Command, ..])
{
    return await PdfTextWorker.RunAsync(args);
}

await ApiApplication.Build(args).RunAsync();
return 0;

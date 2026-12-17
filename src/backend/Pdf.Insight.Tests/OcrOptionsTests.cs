using NUnit.Framework;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Tests;

public sealed class OcrOptionsTests
{
    [TestCase("http://192.168.2.125:11434", "http://192.168.2.125:11434/")]
    [TestCase("http://192.168.2.125:11434/api/tags", "http://192.168.2.125:11434/")]
    [TestCase("http://192.168.2.125:11434/api/tags/", "http://192.168.2.125:11434/")]
    [TestCase("http://192.168.2.125:11434/api/", "http://192.168.2.125:11434/")]
    [TestCase("https://ollama.internal:8443/api/chat", "https://ollama.internal:8443/")]
    [TestCase("http://[::1]:11434/api/tags", "http://[::1]:11434/")]
    public void NormalizesSupportedOllamaUrls(string provided, string expected)
    {
        var options = new OcrOptions { Enabled = true, BaseUrl = provided };

        Assert.That(options.Validate(), Is.EqualTo(new Uri(expected)));
    }

    [TestCase("https://public:password@192.168.2.125:11434/api/tags", "without credentials")]
    [TestCase("https://192.168.2.125:11434/api/tags?query=1", "without credentials")]
    [TestCase("https://192.168.2.125:11434/api/tags#models", "without credentials")]
    [TestCase("ftp://192.168.2.125:11434/api/tags", "HTTP or HTTPS")]
    [TestCase("https://192.168.2.125:11434/other/api/tags", "Ollama root")]
    [TestCase("http://8.8.8.8:11434/api/tags", "private IP address")]
    public void RejectsUnsupportedOrUnsafeOllamaUrls(string provided, string reason)
    {
        var options = new OcrOptions { Enabled = true, BaseUrl = provided, AllowPrivateHttp = true };

        Assert.That(() => options.Validate(), Throws.InvalidOperationException.With.Message.Contains(reason));
    }

    [TestCase("http://ollama.internal:11434/api/tags", null)]
    [TestCase("http://192.168.2.125:11434/", false)]
    public void PrivateHttpHostnameRequiresOptInAndExplicitFalseAlsoBlocksPrivateIps(string url, bool? allowPrivateHttp)
    {
        var options = new OcrOptions { Enabled = true, BaseUrl = url, AllowPrivateHttp = allowPrivateHttp };

        Assert.That(() => options.Validate(),
            Throws.InvalidOperationException.With.Message.Contains("Ocr:AllowPrivateHttp=true"));
    }

    [Test]
    public void PrivateHostnameCanUseHttpWhenEnabledExplicitly()
    {
        var options = new OcrOptions
        {
            Enabled = true,
            BaseUrl = "http://ollama.internal:11434/api/tags",
            AllowPrivateHttp = true,
        };

        Assert.That(options.Validate(), Is.EqualTo(new Uri("http://ollama.internal:11434/")));
    }
}

using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using Pdf.Insight.Api.Ai;
using Pdf.Insight.Api.Analysis;
using Pdf.Insight.Api.Contracts;
using Pdf.Insight.Api.Pdf;

namespace Pdf.Insight.Api;

public static class ApiApplication
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        var allowedOrigin = builder.Configuration["Cors:AllowedOrigin"]?.Trim();
        if (!string.IsNullOrEmpty(allowedOrigin))
        {
            if (!Uri.TryCreate(allowedOrigin, UriKind.Absolute, out var origin) ||
                origin.AbsolutePath != "/" || origin.Query.Length != 0 ||
                origin.Fragment.Length != 0 || origin.UserInfo.Length != 0 ||
                (origin.IsLoopback && !builder.Environment.IsDevelopment()) ||
                (origin.Scheme != Uri.UriSchemeHttps && !(origin.IsLoopback && origin.Scheme == Uri.UriSchemeHttp)))
            {
                throw new InvalidOperationException("Cors:AllowedOrigin must be an HTTPS origin or a loopback origin in Development.");
            }

            builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy => policy
                .WithOrigins(origin.GetLeftPart(UriPartial.Authority))
                .WithMethods(HttpMethods.Post)
                .WithHeaders(HeaderNames.Accept, HeaderNames.ContentType)));
        }

        var options = builder.Configuration.GetSection("Extraction").Get<ExtractionOptions>() ?? new();
        options.Validate();
        ForwardedHeadersOptions? forwardedHeaders = null;
        if (!string.IsNullOrWhiteSpace(options.TrustedProxy))
        {
            if (!IPAddress.TryParse(options.TrustedProxy, out var trustedProxy) ||
                trustedProxy.Equals(IPAddress.Any) || trustedProxy.Equals(IPAddress.IPv6Any))
            {
                throw new InvalidOperationException("Extraction:TrustedProxy must be a specific IP address.");
            }

            forwardedHeaders = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor,
                ForwardLimit = 1,
            };
            forwardedHeaders.KnownIPNetworks.Clear();
            forwardedHeaders.KnownProxies.Clear();
            forwardedHeaders.KnownProxies.Add(trustedProxy);
        }

        var ocrOptions = builder.Configuration.GetSection("Ocr").Get<OcrOptions>() ?? new();
        var ocrAddress = ocrOptions.Validate();
        builder.Services.AddSingleton(ocrOptions);
        builder.Services.AddSingleton(_ => new ConcurrencyLimiter(new ConcurrencyLimiterOptions
        {
            PermitLimit = ocrOptions.Enabled ? ocrOptions.MaxConcurrentRequests : 1,
            QueueLimit = 0,
        }));
        builder.Services.AddTransient<PdfOcr>();
        builder.Services.AddHttpClient<OllamaPageReader>(client =>
            {
                client.BaseAddress = ocrAddress;
                client.MaxResponseContentBufferSize = 256 * 1024;
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => OllamaTransport.CreateHandler(
                ocrAddress is { Scheme: "http", IsLoopback: true } && ocrOptions.AllowPrivateHttp != true));
        var aiOptions = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new();
        var aiAddress = aiOptions.Validate();
        builder.Services.AddSingleton(aiOptions);
        builder.Services.AddSingleton(new OpenRouterBudget(TimeProvider.System));
        builder.Services.AddHttpClient<OpenRouterClient>(client =>
            {
                client.BaseAddress = aiAddress;
                client.Timeout = TimeSpan.FromSeconds(aiOptions.TimeoutSeconds);
                client.MaxResponseContentBufferSize = 256 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
            })
            .RedactLoggedHeaders(["Authorization"]);
        builder.Services.AddRequestTimeouts(timeouts =>
        {
            timeouts.AddPolicy(AnalyzeEndpoint.Policy, new RequestTimeoutPolicy
            {
                Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds),
                WriteTimeoutResponse = context => ApiErrorResponse
                    .Create("analysis_timeout", StatusCodes.Status504GatewayTimeout).ExecuteAsync(context),
            });
        });
        builder.Services.AddRateLimiter(rateLimits =>
        {
            rateLimits.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, bool>(context =>
                context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == AnalyzeEndpoint.Policy
                    ? RateLimitPartition.GetConcurrencyLimiter(true, _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = options.MaxConcurrentRequests,
                        QueueLimit = 0,
                    })
                    : RateLimitPartition.GetNoLimiter(false));
            rateLimits.AddPolicy(AnalyzeEndpoint.Policy, context =>
                RateLimitPartition.GetConcurrencyLimiter(AnalyzeEndpoint.ClientKey(context), _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = options.MaxConcurrentRequestsPerClient,
                QueueLimit = 0,
            }));
            rateLimits.OnRejected = (context, _) => new ValueTask(ApiErrorResponse
                .Create("rate_limit_exceeded", StatusCodes.Status429TooManyRequests)
                .ExecuteAsync(context.HttpContext));
        });

        var app = builder.Build();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            SuppressDiagnosticsCallback = _ => true,
            ExceptionHandler = context =>
            {
                app.Logger.LogError("Unhandled API error.");
                return ApiErrorResponse.Create("internal_error", StatusCodes.Status500InternalServerError)
                    .ExecuteAsync(context);
            },
        });
        if (forwardedHeaders is not null)
        {
            app.UseForwardedHeaders(forwardedHeaders);
        }

        app.UseRouting();
        if (!string.IsNullOrEmpty(allowedOrigin))
        {
            app.UseCors();
        }

        app.UseRequestTimeouts();
        app.UseRateLimiter();
        app.MapGet("/health", () => TypedResults.NoContent());
        app.MapPost("/api/analyze", (HttpContext context, PdfOcr pdfOcr, OpenRouterClient ai, CancellationToken cancellationToken) =>
                AnalyzeEndpoint.HandleAsync(context, options, pdfOcr, ai, cancellationToken))
            .WithRequestTimeout(AnalyzeEndpoint.Policy)
            .RequireRateLimiting(AnalyzeEndpoint.Policy);
        return app;
    }
}

namespace Pdf.Insight.Api.Contracts;

internal static class ApiErrorResponse
{
    public static IResult Create(string code, int statusCode) =>
        TypedResults.Json(new ApiError(code), ApiJsonContext.Default.ApiError, statusCode: statusCode);
}

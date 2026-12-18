using Microsoft.AspNetCore.Diagnostics;

namespace CuidadosFinanceiros.Web.Services;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError("Falha não tratada {ExceptionType}. Referência {TraceId}.",
            exception.GetType().Name, context.TraceIdentifier);
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "text/plain; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync(
            $"Não foi possível concluir a solicitação. Referência: {context.TraceIdentifier}.", cancellationToken);
        return true;
    }
}

using Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Errors;

// Додаткове завдання 3: окремий обробник винятків.
//  DomainException          -> 409 Conflict (порушено бізнес-правило, текст повідомлення — для користувача)
//  BadHttpRequestException  -> 400/415 (тіло не розібралося: кривий JSON, "quantity":"abc", порожнє тіло)
//  усе інше                 -> не обробляємо тут; UseExceptionHandler поверне 500 ProblemDetails
//                              без stack trace, шляхів і слова Exception.
public sealed partial class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainException domain => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Дію заборонено бізнес-правилом.",
                Detail = domain.Message,
                Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.10"
            },
            BadHttpRequestException bad => new ProblemDetails
            {
                Status = bad.StatusCode,
                Title = bad.StatusCode == StatusCodes.Status415UnsupportedMediaType
                    ? "Непідтримуваний тип вмісту. Додайте заголовок Content-Type: application/json."
                    : "Некоректний запит.",
                Detail = bad.StatusCode == StatusCodes.Status415UnsupportedMediaType
                    ? null
                    : "Тіло запиту відсутнє або не відповідає формату: перевірте JSON і типи полів.",
                Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.1"
            },
            _ => null
        };

        if (problem is null)
            return false;   // невідомий виняток: стандартна відповідь 500

        LogRejected(logger, problem.Status, httpContext.Request.Method, httpContext.Request.Path, exception.Message);

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        });
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Status} для {Method} {Path}: {Reason}")]
    private static partial void LogRejected(ILogger logger, int? status, string method, PathString path, string reason);
}

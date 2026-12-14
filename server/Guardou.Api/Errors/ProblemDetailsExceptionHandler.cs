using Guardou.Application.Chat;
using Guardou.Application.Files;
using Guardou.Application.Quotas;
using Guardou.Application.Search;
using Guardou.Application.Settings;
using Guardou.Application.Shares;
using Guardou.Application.Spaces;
using Guardou.Application.Tasks;
using Guardou.Application.Uploads;
using Guardou.Application.Users;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Guardou.Api.Errors;

internal sealed partial class ProblemDetailsExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ProblemDetailsExceptionHandler> logger) : IExceptionHandler
{
    private const string SpaceIdExtension = "spaceId";

    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int statusCode = StatusCodeOf(exception);
        bool isServerError = statusCode >= StatusCodes.Status500InternalServerError;
        if (isServerError)
        {
            LogUnhandledException(exception, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = statusCode;
        return problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = ProblemOf(exception, statusCode, isServerError),
        });
    }

    private static ProblemDetails ProblemOf(Exception exception, int statusCode, bool isServerError)
    {
        ProblemDetails problem = new() { Status = statusCode, Detail = isServerError ? null : exception.Message };
        if (exception is UserAccountRejectedException rejected)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = rejected.Errors.Select(error => error.Code).ToList();
        }

        if (exception is UploadInProgressException)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { UploadInProgressException.Code };
        }

        if (exception is ItemChangedException)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { ItemChangedException.Code };
        }

        if (exception is CopyPendingException)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { CopyPendingException.Code };
        }

        if (exception is QuotaExceededException)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { QuotaExceededException.Code };
        }

        if (exception is SpaceLockedException locked)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { SpaceLockedException.Code };
            problem.Extensions[SpaceIdExtension] = locked.SpaceId;
        }

        if (exception is WrongPassphraseException)
        {
            problem.Extensions[ProblemResponses.CodesExtension] = new[] { WrongPassphraseException.Code };
        }

        return problem;
    }

    private static int StatusCodeOf(Exception exception)
    {
        return exception switch
        {
            BadHttpRequestException badRequest => badRequest.StatusCode,
            InvalidItemRequestException => StatusCodes.Status400BadRequest,
            InvalidSearchQueryException => StatusCodes.Status400BadRequest,
            ItemNotFoundException => StatusCodes.Status404NotFound,
            ItemConflictException => StatusCodes.Status409Conflict,
            ItemChangedException => StatusCodes.Status409Conflict,
            CopyPendingException => StatusCodes.Status409Conflict,
            ShareNotFoundException => StatusCodes.Status404NotFound,
            UserAccountRejectedException => StatusCodes.Status400BadRequest,
            UserNotFoundException => StatusCodes.Status404NotFound,
            InvalidProfilePictureException => StatusCodes.Status400BadRequest,
            TaskNotFoundException => StatusCodes.Status404NotFound,
            TaskConflictException => StatusCodes.Status409Conflict,
            InvalidSettingsException => StatusCodes.Status400BadRequest,
            UploadNotFoundException => StatusCodes.Status404NotFound,
            UploadInProgressException => StatusCodes.Status409Conflict,
            QuotaExceededException => StatusCodes.Status413PayloadTooLarge,
            SpaceNotFoundException => StatusCodes.Status404NotFound,
            SpaceForbiddenException => StatusCodes.Status403Forbidden,
            InvalidSpaceRequestException => StatusCodes.Status400BadRequest,
            SpaceLockedException => StatusCodes.Status423Locked,
            WrongPassphraseException => StatusCodes.Status400BadRequest,
            InvalidChatRequestException => StatusCodes.Status400BadRequest,
            ChatMessageNotFoundException => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status500InternalServerError,
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The request {Method} {Path} failed.")]
    private partial void LogUnhandledException(Exception exception, string method, PathString path);
}

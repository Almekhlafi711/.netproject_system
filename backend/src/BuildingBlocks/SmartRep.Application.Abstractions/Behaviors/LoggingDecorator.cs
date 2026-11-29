using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Behaviors;

/// <summary>
/// يسجّل اسم كل أمر واستعلام ومدته ونتيجته، دون تسجيل محتواه
/// (حتى لا تتسرب كلمات مرور أو بيانات شخصية إلى السجلات).
/// </summary>
public static partial class LoggingDecorator
{
    public sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> innerHandler,
        ILogger<CommandHandler<TCommand, TResponse>> logger)
        : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var start = Stopwatch.GetTimestamp();
            var result = await innerHandler.Handle(command, cancellationToken);
            Log(logger, typeof(TCommand).Name, result, start);
            return result;
        }
    }

    public sealed class CommandBaseHandler<TCommand>(
        ICommandHandler<TCommand> innerHandler,
        ILogger<CommandBaseHandler<TCommand>> logger)
        : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var start = Stopwatch.GetTimestamp();
            var result = await innerHandler.Handle(command, cancellationToken);
            Log(logger, typeof(TCommand).Name, result, start);
            return result;
        }
    }

    public sealed class QueryHandler<TQuery, TResponse>(
        IQueryHandler<TQuery, TResponse> innerHandler,
        ILogger<QueryHandler<TQuery, TResponse>> logger)
        : IQueryHandler<TQuery, TResponse>
        where TQuery : IQuery<TResponse>
    {
        public async Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken)
        {
            var start = Stopwatch.GetTimestamp();
            var result = await innerHandler.Handle(query, cancellationToken);
            Log(logger, typeof(TQuery).Name, result, start);
            return result;
        }
    }

    private static void Log(ILogger logger, string requestName, Result result, long start)
    {
        var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (result.IsSuccess)
        {
            RequestSucceeded(logger, requestName, elapsedMs);
        }
        else
        {
            RequestFailed(logger, requestName, result.Error.Code, elapsedMs);
        }
    }

    // LoggerMessage يولّد كود تسجيل عالي الأداء وقت البناء بدل تنسيق النص وقت التشغيل
    [LoggerMessage(Level = LogLevel.Information, Message = "{RequestName} completed in {ElapsedMs} ms")]
    private static partial void RequestSucceeded(ILogger logger, string requestName, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{RequestName} failed with {ErrorCode} in {ElapsedMs} ms")]
    private static partial void RequestFailed(ILogger logger, string requestName, string errorCode, double elapsedMs);
}

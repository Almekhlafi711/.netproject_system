using FluentValidation;
using FluentValidation.Results;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Behaviors;

/// <summary>
/// مُغلِّف (Decorator) يُشغِّل قواعد FluentValidation قبل أي معالج أوامر أو استعلامات (فلاتر الاستعلام مدخلات كذلك).
/// النتيجة: المعالج نفسه يستقبل بيانات سليمة دائماً، ولا يكرر فحوص الحقول. بلا مُحقِّق للطلب لا عمل إضافياً.
/// يُسجَّل تلقائياً على كل المعالجات في <see cref="DependencyInjection.DecorateApplicationHandlers"/>.
/// </summary>
public static class ValidationDecorator
{
    public sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> innerHandler,
        IEnumerable<IValidator<TCommand>> validators)
        : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var failures = await ValidateAsync(command, validators, cancellationToken);
            return failures.Count == 0
                ? await innerHandler.Handle(command, cancellationToken)
                : Result.Failure<TResponse>(CreateValidationError(failures));
        }
    }

    public sealed class CommandBaseHandler<TCommand>(
        ICommandHandler<TCommand> innerHandler,
        IEnumerable<IValidator<TCommand>> validators)
        : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var failures = await ValidateAsync(command, validators, cancellationToken);
            return failures.Count == 0
                ? await innerHandler.Handle(command, cancellationToken)
                : Result.Failure(CreateValidationError(failures));
        }
    }

    public sealed class QueryHandler<TQuery, TResponse>(
        IQueryHandler<TQuery, TResponse> innerHandler,
        IEnumerable<IValidator<TQuery>> validators)
        : IQueryHandler<TQuery, TResponse>
        where TQuery : IQuery<TResponse>
    {
        public async Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken)
        {
            var failures = await ValidateAsync(query, validators, cancellationToken);
            return failures.Count == 0
                ? await innerHandler.Handle(query, cancellationToken)
                : Result.Failure<TResponse>(CreateValidationError(failures));
        }
    }

    private static async Task<List<ValidationFailure>> ValidateAsync<TRequest>(
        TRequest request,
        IEnumerable<IValidator<TRequest>> validators,
        CancellationToken cancellationToken)
    {
        var validatorList = validators.ToList();
        if (validatorList.Count == 0)
        {
            return [];
        }

        var context = new ValidationContext<TRequest>(request);
        var results = await Task.WhenAll(validatorList.Select(v => v.ValidateAsync(context, cancellationToken)));
        return results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();
    }

    // كل خطأ حقل يُحوَّل إلى Error رمزه اسم الحقل، فتربطه الواجهة بالحقل الصحيح في النموذج
    private static ValidationError CreateValidationError(IEnumerable<ValidationFailure> failures) =>
        new(failures.Select(f => Error.Validation(f.PropertyName, f.ErrorMessage)).ToList());
}

using System.Diagnostics.CodeAnalysis;

namespace SmartRep.SharedKernel.Results;

/// <summary>
/// نتيجة عملية: إما نجاح أو فشل مع <see cref="Error"/>.
/// نمط Result يجعل الفشل جزءاً صريحاً من توقيع الدالة، فلا ينسى المستدعي معالجته.
/// </summary>
public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        // حماية من حالتين غير منطقيتين: نجاح مع خطأ، أو فشل بلا خطأ
        if ((isSuccess && error != Error.None) || (!isSuccess && error == Error.None))
        {
            throw new ArgumentException("حالة النتيجة غير متسقة مع الخطأ.", nameof(error));
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error Error { get; }

    public static Result Success() => new(true, Error.None);

    public static Result Failure(Error error) => new(false, error);

    public static Result<TValue> Success<TValue>(TValue value) => new(value, true, Error.None);

    public static Result<TValue> Failure<TValue>(Error error) => new(default, false, error);
}

/// <summary>نتيجة تحمل قيمة عند النجاح.</summary>
public class Result<TValue> : Result
{
    private readonly TValue? _value;

    protected internal Result(TValue? value, bool isSuccess, Error error)
        : base(isSuccess, error) => _value = value;

    /// <summary>القيمة متاحة فقط عند النجاح؛ قراءتها عند الفشل خطأ برمجي.</summary>
    [NotNull]
    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("لا يمكن قراءة قيمة نتيجة فاشلة.");

    // التحويل الضمني يسمح بكتابة: return customer;  بدل return Result.Success(customer);
    public static implicit operator Result<TValue>(TValue? value) =>
        value is not null ? Success(value) : Failure<TValue>(Error.NullValue);

    // ويسمح بكتابة: return CustomerErrors.NotFound;
    public static implicit operator Result<TValue>(Error error) => Failure<TValue>(error);
}

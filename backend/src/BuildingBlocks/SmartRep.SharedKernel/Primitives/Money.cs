namespace SmartRep.SharedKernel.Primitives;

/// <summary>
/// مبلغ مالي مع عملته. كل العمليات المالية تمر عبر هذا النوع حتى تُطبَّق
/// سياسة تقريب واحدة في كل النظام (NFR-10: مجموع التفاصيل يساوي الإجمالي المعروض).
/// </summary>
public readonly record struct Money
{
    /// <summary>دقة التخزين والحساب الداخلي (decimal(18,4) في القاعدة).</summary>
    public const int StorageScale = 4;

    /// <summary>دقة العرض والمستندات الرسمية.</summary>
    public const int DisplayScale = 2;

    /// <summary>العملة الافتراضية للشركات المستهدفة (الجمهورية اليمنية).</summary>
    public const string DefaultCurrency = "YER";

    public Money(decimal amount, string currency = DefaultCurrency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        Amount = Round(amount, StorageScale);
        Currency = currency.ToUpperInvariant();
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static Money Zero(string currency = DefaultCurrency) => new(0m, currency);

    /// <summary>
    /// قاعدة التقريب الموحدة: نصف الوحدة يُقرَّب بعيداً عن الصفر (المعتاد محاسبياً)،
    /// لا التقريب البنكي الافتراضي في .NET.
    /// </summary>
    public static decimal Round(decimal value, int scale) =>
        Math.Round(value, scale, MidpointRounding.AwayFromZero);

    public Money RoundForDisplay() => new(Round(Amount, DisplayScale), Currency);

    public bool IsNegative => Amount < 0m;

    public static Money operator +(Money left, Money right) => Add(left, right);

    public static Money operator -(Money left, Money right) => Subtract(left, right);

    public static Money operator *(Money money, decimal factor) => Multiply(money, factor);

    public static Money Add(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount + right.Amount, left.Currency);
    }

    public static Money Subtract(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount - right.Amount, left.Currency);
    }

    public static Money Multiply(Money money, decimal factor) => new(money.Amount * factor, money.Currency);

    public override string ToString() => $"{RoundForDisplay().Amount:N2} {Currency}";

    // جمع عملتين مختلفتين خطأ برمجي وليس حالة عمل، لذا نرمي استثناءً
    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (!string.Equals(left.Currency, right.Currency, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"لا يمكن الجمع بين عملتين مختلفتين: {left.Currency} و {right.Currency}.");
        }
    }
}

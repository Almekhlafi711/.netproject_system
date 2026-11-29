using SmartRep.SharedKernel.Primitives;

namespace SmartRep.UnitTests.SharedKernel;

/// <summary>NFR-10: قواعد التقريب الموحدة للمبالغ.</summary>
public sealed class MoneyTests
{
    [Theory]
    [InlineData(10.005, 10.01)]   // نصف الوحدة يُقرَّب بعيداً عن الصفر (لا التقريب البنكي الذي يعطي 10.00)
    [InlineData(10.004, 10.00)]
    [InlineData(-10.005, -10.01)]
    public void RoundForDisplay_UsesAwayFromZero(decimal amount, decimal expected) =>
        new Money(amount).RoundForDisplay().Amount.ShouldBe(expected);

    [Fact]
    public void Constructor_StoresFourDecimalPlaces() =>
        new Money(1.23456m).Amount.ShouldBe(1.2346m);

    [Fact]
    public void Add_DifferentCurrencies_Throws() =>
        Should.Throw<InvalidOperationException>(() => new Money(1m, "YER") + new Money(1m, "USD"));

    [Fact]
    public void Arithmetic_KeepsCurrency()
    {
        var total = (new Money(100m) - new Money(30m)) * 2m;

        total.Amount.ShouldBe(140m);
        total.Currency.ShouldBe(Money.DefaultCurrency);
    }
}

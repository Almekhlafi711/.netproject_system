using SmartRep.Governance.Domain.Policies;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.UnitTests.Governance;

/// <summary>FR-40: السياسات تقبل فقط قيماً صالحة لنوعها وضمن حدودها.</summary>
public sealed class SystemPolicyTests
{
    private static SystemPolicy GpsInterval() =>
        SystemPolicy.Create(PolicyKeys.Defaults.Single(d => d.Key == PolicyKeys.GpsIntervalSeconds));

    [Fact]
    public void ChangeValue_WithinRange_Succeeds()
    {
        var policy = GpsInterval();

        policy.ChangeValue("120").IsSuccess.ShouldBeTrue();
        policy.Value.ShouldBe("120");
    }

    [Theory]
    [InlineData("5")]      // أقل من الحد الأدنى (تتبع كل 5 ثوانٍ يستنزف البطارية)
    [InlineData("100000")] // أكبر من الحد الأعلى
    [InlineData("abc")]    // ليس رقماً
    public void ChangeValue_Invalid_IsRejected(string value)
    {
        var policy = GpsInterval();

        policy.ChangeValue(value).IsFailure.ShouldBeTrue();
        policy.Value.ShouldBe("60");
    }

    [Fact]
    public void AllDefaults_AreValidForTheirOwnRules()
    {
        // يحمي من خطأ شائع: قيمة افتراضية خارج حدود السياسة نفسها
        foreach (var definition in PolicyKeys.Defaults)
        {
            SystemPolicy.Create(definition).ChangeValue(definition.DefaultValue).IsSuccess
                .ShouldBeTrue($"القيمة الافتراضية للسياسة {definition.Key} غير صالحة");
        }
    }
}

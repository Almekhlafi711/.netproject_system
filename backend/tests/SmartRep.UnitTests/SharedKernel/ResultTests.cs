using SmartRep.SharedKernel.Results;

namespace SmartRep.UnitTests.SharedKernel;

public sealed class ResultTests
{
    [Fact]
    public void Success_HasNoError()
    {
        var result = Result.Success(5);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(5);
        result.Error.ShouldBe(Error.None);
    }

    [Fact]
    public void Failure_ValueAccess_Throws()
    {
        Result<int> result = Error.NotFound("X.NotFound", "غير موجود");

        result.IsFailure.ShouldBeTrue();
        Should.Throw<InvalidOperationException>(() => _ = result.Value);
    }

    [Fact]
    public void ImplicitConversion_FromError_CreatesFailure()
    {
        Result<string> result = Error.Conflict("X.Conflict", "تعارض");

        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }
}

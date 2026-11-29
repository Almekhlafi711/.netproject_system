namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// جذر التجميع (Aggregate Root): الكيان الوحيد الذي يُسمح للعالم الخارجي بتعديله مباشرة.
/// مثال: الفاتورة جذر وأسطرها تابعة لها، فلا يُعدَّل سطر إلا عبر الفاتورة،
/// وبذلك تبقى قواعد العمل (كالحد الائتماني) محفوظة في مكان واحد.
/// كل جذر يحصل في قاعدة البيانات على عمود rowversion للتزامن المتفائل.
/// </summary>
public abstract class AggregateRoot : Entity
{
    protected AggregateRoot(Guid id)
        : base(id)
    {
    }

    protected AggregateRoot()
    {
    }
}

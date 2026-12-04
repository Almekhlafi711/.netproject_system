using System.Collections.Concurrent;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;

namespace SmartRep.Api.Extensions;

/// <summary>
/// اسم النموذج في عقد الـ API يُشتق من اسم النوع وحده، فنوعان بالاسم نفسه في وحدتين يُدمجان في نموذج واحد بشكل أحدهما،
/// ويرسل العميل المولَّد للآخر حقولاً لا يقرؤها الخادم (F3.11). هذا يرفض ذلك عند توليد المستند فيفشل اختبار العقد برسالة
/// تسمّي النوعين، بدل أن يمر الخطأ إلى الواجهات.
/// </summary>
public sealed class UniqueSchemaIds
{
    private readonly ConcurrentDictionary<string, Type> owners = new(StringComparer.Ordinal);

    public string? Create(JsonTypeInfo typeInfo)
    {
        var id = OpenApiOptions.CreateDefaultSchemaReferenceId(typeInfo);
        if (id is null)
        {
            return null;
        }

        var type = Nullable.GetUnderlyingType(typeInfo.Type) ?? typeInfo.Type;
        var owner = owners.GetOrAdd(id, type);
        return owner == type
            ? id
            : throw new InvalidOperationException(
                $"النموذج «{id}» في عقد الـ API يحمله نوعان: {owner.FullName} و{type.FullName}. أعد تسمية أحدهما باسم يخص وحدته.");
    }
}

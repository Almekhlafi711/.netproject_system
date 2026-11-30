using Microsoft.EntityFrameworkCore;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.Organization.Infrastructure;

/// <summary>
/// زرع التثبيت للهيكل التنظيمي: سجل الشركة برمزها في الـ ERP فقط (ADR-0007، القرار D2). بدونه لا يُنشأ أول مستخدم (لكل
/// مستخدم شركة يعمل ضمنها). اسمها ورقمها الضريبي وفروعها كلها تأتي من مزامنة مجال المحاسبة، فلا يُزرع هنا أي فرع.
/// آمن للتكرار: لا يضيف شيئاً إن كانت الشركة موجودة.
/// </summary>
public sealed class OrganizationSeeder(OrganizationDbContext db)
{
    /// <param name="companyCode">رمز الشركة في الـ ERP (<c>Seed:CompanyCode</c>)؛ أول مزامنة تشترط تطابقه.</param>
    /// <param name="provisionalName">اسم مؤقت يظهر حتى أول مزامنة.</param>
    /// <param name="cancellationToken">إلغاء العملية.</param>
    /// <returns>معرّف الشركة، لتستخدمه وحدة الهوية في زرع المسؤول الأول.</returns>
    public async Task<Guid> SeedAsync(string companyCode, string provisionalName, CancellationToken cancellationToken)
    {
        // الزرع يعمل بلا مستخدم مسجّل، فنعطّل مرشح النطاق (وإلا لن يرى أي سجل)
        // نوحّد الرمز قبل الاستعلام (لا داخله) فيُرسَل لـ SQL كمعامل جاهز ويستفيد من الفهرس
        var code = CodeFormat.Normalize(companyCode);
        var company = await db.Companies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

        if (company is null)
        {
            company = Company.Create(companyCode, provisionalName);
            db.Companies.Add(company);
            await db.SaveChangesAsync(cancellationToken);
        }

        return company.Id;
    }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Customers;
using SmartRep.Customers.Application.Partners;
using SmartRep.Customers.Application.Prospects;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Customers.Presentation;

public sealed record CustomerListRequest(
    int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null,
    CustomerStatus? Status = null, CustomerSegment? Segment = null, Guid? TerritoryId = null, Guid? RepId = null, bool? Unassigned = null);

public sealed record CreditTermsRequest(decimal CreditLimit, int PaymentTermDays, Guid? PriceListId);

public sealed record StatusRequest(CustomerStatus Status, string? Reason);

public sealed record LogRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, Guid? RepId = null);

public sealed record ProspectListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, ProspectStatus? Status = null);

public sealed record ApproveProspectRequest(decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, bool AssignToSubmitter, string? Note);

public sealed record RejectProspectRequest(string Reason);

public sealed record ActiveRequest(bool Active);

/// <summary>نقاط API وحدة العملاء تحت <c>/api/v1/crm</c>.</summary>
public static class CustomersEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var crm = api.MapGroup("crm");
        MapCustomers(crm.MapGroup("customers").WithTags("Customers"));
        MapAssignments(crm.MapGroup("assignments").WithTags("Customers - Assignments"));
        MapProspects(crm.MapGroup("prospects").WithTags("Customers - Prospects"));
        MapPartners(crm.MapGroup("partners").WithTags("Customers - Partners"));
    }

    private static void MapCustomers(RouteGroupBuilder customers)
    {
        customers.MapGet("", async ([AsParameters] CustomerListRequest r, IQueryHandler<GetCustomersQuery, PagedResult<CustomerListItem>> h, CancellationToken ct) =>
                (await h.Handle(new GetCustomersQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Status, r.Segment, r.TerritoryId, r.RepId, r.Unassigned), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("قائمة العملاء ضمن نطاقك");

        customers.MapGet("stats", async (IQueryHandler<GetCustomerStatsQuery, CustomerStats> h, CancellationToken ct) =>
                (await h.Handle(new GetCustomerStatsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("مؤشرات العملاء ضمن نطاقك");

        customers.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetCustomerQuery, CustomerDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetCustomerQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("ملف العميل الكامل مع تاريخ الإسناد");

        customers.MapPost("", async (CreateCustomerCommand c, ICommandHandler<CreateCustomerCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/crm/customers/{id}"))
            .RequirePermission(Permissions.Customers.Manage)
            .WithSummary("فتح ملف عميل (برمز متسلسل من الخادم)")
            .ProducesValidationProblem();

        customers.MapPut("{id:guid}", async (Guid id, CustomerProfileInput profile, ICommandHandler<UpdateCustomerCommand> h, CancellationToken ct) =>
                (await h.Handle(new UpdateCustomerCommand(id, profile), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.Manage)
            .WithSummary("تعديل بيانات العميل وموقعه");

        customers.MapPut("{id:guid}/credit", async (Guid id, CreditTermsRequest r, ICommandHandler<UpdateCreditTermsCommand> h, CancellationToken ct) =>
                (await h.Handle(new UpdateCreditTermsCommand(id, r.CreditLimit, r.PaymentTermDays, r.PriceListId), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.Manage)
            .WithSummary("تعديل الحد الائتماني وأجل السداد وقائمة الأسعار");

        customers.MapPut("{id:guid}/status", async (Guid id, StatusRequest r, ICommandHandler<SetCustomerStatusCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetCustomerStatusCommand(id, r.Status, r.Reason), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.Manage)
            .WithSummary("إيقاف العميل بسبب أو إعادة تفعيله (لا حذف)");
    }

    private static void MapAssignments(RouteGroupBuilder assignments)
    {
        assignments.MapPost("", async (AssignCustomersCommand c, ICommandHandler<AssignCustomersCommand, int> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToOk())
            .RequirePermission(Permissions.Customers.Assign)
            .WithSummary("إسناد عميل أو أكثر لمندوب، أو تحويلهم من مندوب لآخر (BR-04)");

        assignments.MapGet("log", async ([AsParameters] LogRequest r, IQueryHandler<GetAssignmentLogQuery, PagedResult<AssignmentLogItem>> h, CancellationToken ct) =>
                (await h.Handle(new GetAssignmentLogQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.RepId), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("سجل الإسناد والتحويل");

        assignments.MapGet("reps", async (Guid? branchId, IQueryHandler<GetRepPortfoliosQuery, IReadOnlyList<RepPortfolio>> h, CancellationToken ct) =>
                (await h.Handle(new GetRepPortfoliosQuery(branchId), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("المناديب ومحفظة عملاء كل منهم");
    }

    private static void MapProspects(RouteGroupBuilder prospects)
    {
        prospects.MapGet("", async ([AsParameters] ProspectListRequest r, IQueryHandler<GetProspectsQuery, PagedResult<ProspectResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetProspectsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Status), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("العملاء المستهدفون");

        prospects.MapGet("counts", async (IQueryHandler<GetProspectCountsQuery, ProspectCounts> h, CancellationToken ct) =>
                (await h.Handle(new GetProspectCountsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("عدد المستهدفين حسب الحالة");

        prospects.MapPost("", async (SubmitProspectCommand c, ICommandHandler<SubmitProspectCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/crm/prospects/{id}"))
            .RequirePermission(Permissions.Customers.ProspectSubmit)
            .WithSummary("رفع عميل مستهدف من الميدان")
            .ProducesValidationProblem();

        prospects.MapPost("{id:guid}/approve", async (Guid id, ApproveProspectRequest r, ICommandHandler<ApproveProspectCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new ApproveProspectCommand(id, r.CreditLimit, r.PaymentTermDays, r.PriceListId, r.AssignToSubmitter, r.Note), ct)).ToOk())
            .RequirePermission(Permissions.Customers.ProspectReview)
            .WithSummary("اعتماد المستهدف وتحويله لعميل نشط (BR-02: ليس من رفعه)");

        prospects.MapPost("{id:guid}/reject", async (Guid id, RejectProspectRequest r, ICommandHandler<RejectProspectCommand> h, CancellationToken ct) =>
                (await h.Handle(new RejectProspectCommand(id, r.Reason), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.ProspectReview)
            .WithSummary("رفض المستهدف بسبب");
    }

    private static void MapPartners(RouteGroupBuilder partners)
    {
        partners.MapGet("", async (PartnerKind? kind, string? search, IQueryHandler<GetPartnersQuery, IReadOnlyList<PartnerResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetPartnersQuery(kind, search), ct)).ToOk())
            .RequirePermission(Permissions.Customers.Read)
            .WithSummary("الموزعون والوكلاء");

        partners.MapPost("", async (CreatePartnerCommand c, ICommandHandler<CreatePartnerCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/crm/partners/{id}"))
            .RequirePermission(Permissions.Customers.PartnersManage)
            .WithSummary("إضافة موزع أو وكيل")
            .ProducesValidationProblem();

        partners.MapPut("{id:guid}", async (Guid id, PartnerInput input, ICommandHandler<UpdatePartnerCommand> h, CancellationToken ct) =>
                (await h.Handle(new UpdatePartnerCommand(id, input), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.PartnersManage)
            .WithSummary("تعديل الشروط التجارية وشرائح الحوافز");

        partners.MapPut("{id:guid}/active", async (Guid id, ActiveRequest r, ICommandHandler<SetPartnerActiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetPartnerActiveCommand(id, r.Active), ct)).ToNoContent())
            .RequirePermission(Permissions.Customers.PartnersManage)
            .WithSummary("إيقاف شريك أو إعادة تفعيله");
    }
}

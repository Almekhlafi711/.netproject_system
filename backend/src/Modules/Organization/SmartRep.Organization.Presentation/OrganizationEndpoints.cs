using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace SmartRep.Organization.Presentation;

/// <summary>نقطة الدخول الوحيدة لمسارات الوحدة: كل مساراتها تحت <c>/api/v1/org</c>.</summary>
public static class OrganizationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var org = api.MapGroup("org");
        BranchEndpoints.Map(org);
        StructureEndpoints.Map(org);
    }
}

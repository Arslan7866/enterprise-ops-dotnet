using System.Security.Claims;
using EnterpriseOps.Application.Contracts;

namespace EnterpriseOps.Api;

public class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && TenantId != Guid.Empty;

    public Guid TenantId => Guid.TryParse(Principal?.FindFirstValue("tenant_id"), out var id) ? id : Guid.Empty;

    public Guid UserId => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    public string Name => Principal?.FindFirstValue(ClaimTypes.Name) ?? "System";

    public string Role => Principal?.FindFirstValue(ClaimTypes.Role) ?? "";
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string OpsManager = "OpsManager";
    public const string WarehouseStaff = "WarehouseStaff";

    public const string ManageOrders = Admin + "," + OpsManager;
    public const string ManageStock = Admin + "," + OpsManager + "," + WarehouseStaff;
    public const string AdminOnly = Admin;
}

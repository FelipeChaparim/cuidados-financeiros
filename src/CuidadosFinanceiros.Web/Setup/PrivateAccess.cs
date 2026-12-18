using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CuidadosFinanceiros.Web.Setup;

public sealed record PrivateAccess(Guid? OwnerId)
{
    public bool Enabled => OwnerId.HasValue;

    internal static PrivateAccess FromConfiguration(string? value, bool required)
    {
        if (!required && value is null) return new(OwnerId: null);
        if (!Guid.TryParse(value, out var id) || id == Guid.Empty)
            throw new InvalidOperationException("Configure PrivateAccess:OwnerId com o UUID do proprietário.");
        return new(id);
    }

    internal async Task RestrictAsync(HttpContext context, RequestDelegate next)
    {
        var endpoint = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (endpoint is { ControllerName: "Invitations" or "Demo" }
            or { ControllerName: "Sharing", ActionName: not "History" }
            or { ControllerName: "Account", ActionName: not ("Login" or "Logout") })
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true &&
            (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id != OwnerId))
        {
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        await next(context);
    }
}

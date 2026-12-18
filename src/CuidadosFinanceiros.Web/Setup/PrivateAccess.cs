using System.Security.Claims;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CuidadosFinanceiros.Web.Setup;

public sealed record PrivateAccess(Guid? OwnerId, bool FamilyInvites = false)
{
    public bool Enabled => OwnerId.HasValue;
    public bool IsOwner(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id == OwnerId;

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
        if (endpoint is { ControllerName: "Demo" }
            or { ControllerName: "Account", ActionName: not ("Login" or "Logout") }
            || (!FamilyInvites && endpoint is { ControllerName: "Invitations" } or { ControllerName: "Sharing", ActionName: not "History" })
            || (FamilyInvites && endpoint is { ControllerName: "Invitations", ActionName: "Accept" }
                or { ControllerName: "Sharing", ActionName: "Transfer" }))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true && !IsOwner(context.User))
        {
            var allowed = FamilyInvites && Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var guest) &&
                await context.RequestServices.GetRequiredService<SpaceAccess>().IsFamilyGuestAsync(guest, context.RequestAborted);
            if (!allowed)
            {
                await context.SignOutAsync(IdentityConstants.ApplicationScheme);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (endpoint is { ControllerName: "Spaces", ActionName: "Create" })
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }
        await next(context);
    }
}

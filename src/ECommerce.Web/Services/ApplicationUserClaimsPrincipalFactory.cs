using System.Security.Claims;
using ECommerce.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ECommerce.Web.Services;

/// <summary>Agrega el nombre completo del usuario como claim, para poder mostrarlo en la UI (navbar) en vez del email/UserName por defecto.</summary>
public class ApplicationUserClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    public ApplicationUserClaimsPrincipalFactory(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IOptions<IdentityOptions> optionsAccessor)
        : base(userManager, roleManager, optionsAccessor)
    {
    }

    public override async Task<ClaimsPrincipal> CreateAsync(ApplicationUser user)
    {
        var principal = await base.CreateAsync(user);
        var identity = (ClaimsIdentity)principal.Identity!;

        var nombreCompleto = $"{user.Nombres} {user.Apellidos}".Trim();
        if (!string.IsNullOrWhiteSpace(nombreCompleto))
            identity.AddClaim(new Claim(ClaimTypes.GivenName, nombreCompleto));

        return principal;
    }
}

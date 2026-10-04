using System.Security.Claims;
using ECommerce.Domain.Entities;
using ECommerce.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

public class CuentaController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    public CuentaController(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
    }

    [HttpGet]
    public IActionResult Registro(string? returnUrl = null)
    {
        return View(new RegistroViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registro(RegistroViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var usuario = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            Nombres = model.Nombres,
            Apellidos = model.Apellidos
        };

        var resultado = await _userManager.CreateAsync(usuario, model.Password);

        if (!resultado.Succeeded)
        {
            foreach (var error in resultado.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await _signInManager.SignInAsync(usuario, isPersistent: false);
        return RedirigirDespuesDeAuth(model.ReturnUrl);
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var resultado = await _signInManager.PasswordSignInAsync(model.Email, model.Password, model.RememberMe, lockoutOnFailure: true);

        if (resultado.Succeeded)
        {
            return RedirigirDespuesDeAuth(model.ReturnUrl);
        }

        if (resultado.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Tu cuenta fue bloqueada temporalmente por varios intentos fallidos. Intenta de nuevo más tarde.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, "Correo o contraseña incorrectos.");
        return View(model);
    }

    /// <summary>Manda al usuario a la pantalla de Google/Microsoft; al volver cae en LoginExternoRetorno.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginExterno(string proveedor, string? returnUrl = null)
    {
        var esquemas = await _signInManager.GetExternalAuthenticationSchemesAsync();
        if (!esquemas.Any(e => e.Name == proveedor))
            return RedirectToAction(nameof(Login), new { returnUrl });

        var urlRetorno = Url.Action(nameof(LoginExternoRetorno), new { returnUrl });
        var propiedades = _signInManager.ConfigureExternalAuthenticationProperties(proveedor, urlRetorno);
        return Challenge(propiedades, proveedor);
    }

    [HttpGet]
    public async Task<IActionResult> LoginExternoRetorno(string? returnUrl = null, string? remoteError = null)
    {
        var info = remoteError is null ? await _signInManager.GetExternalLoginInfoAsync() : null;
        if (info is null)
            return ErrorLoginExterno("No pudimos iniciar sesión con ese proveedor. Intenta de nuevo.", returnUrl);

        // Cuenta ya vinculada a este proveedor: entra directo.
        var resultado = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);
        if (resultado.Succeeded)
            return RedirigirDespuesDeAuth(returnUrl);
        if (resultado.IsLockedOut)
            return ErrorLoginExterno("Tu cuenta está bloqueada temporalmente. Intenta de nuevo más tarde.", returnUrl);

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrEmpty(email))
            return ErrorLoginExterno($"Tu cuenta de {info.ProviderDisplayName} no compartió un correo. Regístrate con correo y contraseña.", returnUrl);

        // Primera vez con este proveedor: se vincula a la cuenta con el mismo correo, o se crea una nueva.
        // Vincular por correo es seguro porque Google y Microsoft (solo cuentas personales, ver Program.cs)
        // entregan únicamente correos que ellos ya verificaron.
        var usuario = await _userManager.FindByEmailAsync(email);
        if (usuario is null)
        {
            usuario = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                Nombres = info.Principal.FindFirstValue(ClaimTypes.GivenName) ?? string.Empty,
                Apellidos = info.Principal.FindFirstValue(ClaimTypes.Surname) ?? string.Empty
            };
            var creado = await _userManager.CreateAsync(usuario);
            if (!creado.Succeeded)
                return ErrorLoginExterno(string.Join(" ", creado.Errors.Select(e => e.Description)), returnUrl);
        }
        else if (await _userManager.IsLockedOutAsync(usuario))
        {
            return ErrorLoginExterno("Tu cuenta está bloqueada temporalmente. Intenta de nuevo más tarde.", returnUrl);
        }

        var vinculado = await _userManager.AddLoginAsync(usuario, info);
        if (!vinculado.Succeeded)
            return ErrorLoginExterno("No pudimos vincular tu cuenta. Intenta de nuevo.", returnUrl);

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        await _signInManager.SignInAsync(usuario, isPersistent: false, info.LoginProvider);
        return RedirigirDespuesDeAuth(returnUrl);
    }

    private ViewResult ErrorLoginExterno(string mensaje, string? returnUrl)
    {
        ModelState.AddModelError(string.Empty, mensaje);
        return View(nameof(Login), new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Catalogo");
    }

    private IActionResult RedirigirDespuesDeAuth(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Catalogo");
    }
}

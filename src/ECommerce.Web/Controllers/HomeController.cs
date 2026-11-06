using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ECommerce.Web.Models;

namespace ECommerce.Web.Controllers;

public class HomeController : Controller
{
    // La portada real es la tienda; /Home quedaba mostrando la página de bienvenida de la plantilla.
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Catalogo");
    }

    public IActionResult Privacy()
    {
        return View();
    }

    public IActionResult Seguridad()
    {
        return View();
    }

    public IActionResult Terminos()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

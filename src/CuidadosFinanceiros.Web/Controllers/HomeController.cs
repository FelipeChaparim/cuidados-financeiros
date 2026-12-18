using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

public sealed class HomeController(Setup.DemoAccess demo) : Controller
{
    [AllowAnonymous, HttpGet("/")]
    public IActionResult Index() => User.Identity?.IsAuthenticated == true
        ? RedirectToAction("Index", "Spaces")
        : demo.Enabled ? RedirectToAction("Index", "Demo") : RedirectToAction("Login", "Account");
}

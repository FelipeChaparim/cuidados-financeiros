using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[AllowAnonymous]
[Route("demonstracao")]
public sealed class DemoController(Setup.DemoAccess demo) : Controller
{
    [HttpGet("")]
    [HttpGet("{section}")]
    public IActionResult Index([FromRoute] string section = WorkspaceNavigation.Overview,
        [FromQuery(Name = "periodo")] string? period = null, [FromQuery(Name = "busca")] string? search = null,
        [FromQuery(Name = "tipo")] string? kind = null, [FromQuery(Name = "pagina")] int page = 1)
    {
        if (!demo.Enabled) return NotFound();
#if PRIVATE_HOST
        return NotFound();
#else
        var current = WorkspaceNavigation.Find(section);
        return current is null ? NotFound() : View(DemoCatalog.Create(current, period, search, kind, page));
#endif
    }
}

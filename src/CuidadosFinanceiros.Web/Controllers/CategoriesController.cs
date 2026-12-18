using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Controllers;

[Route("espacos/{spaceId:guid}/categorias")]
public sealed class CategoriesController(SpaceAccess access, CategoryCatalog categories) : CatalogController(access)
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] Guid spaceId, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, false, cancellationToken);
        if (context is null) return error!;
        return View(new CategoriesPage(context, await categories.ListAsync(spaceId, cancellationToken)));
    }

    [HttpGet("nova")]
    public Task<IActionResult> Create([FromRoute] Guid spaceId, CancellationToken cancellationToken) =>
        EditorAsync(spaceId, null, null, cancellationToken);

    [HttpPost("nova")]
    public Task<IActionResult> Create([FromRoute] Guid spaceId, [Bind(Prefix = "Form")] CategoryForm form,
        CancellationToken cancellationToken) => SaveAsync(spaceId, null, form, cancellationToken);

    [HttpGet("{id:guid}/editar")]
    public Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken) =>
        EditorAsync(spaceId, id, null, cancellationToken);

    [HttpPost("{id:guid}/editar")]
    public Task<IActionResult> Edit([FromRoute] Guid spaceId, [FromRoute] Guid id, [Bind(Prefix = "Form")] CategoryForm form,
        CancellationToken cancellationToken) => SaveAsync(spaceId, id, form, cancellationToken);

    [HttpGet("{id:guid}/arquivar")]
    public Task<IActionResult> ConfirmArchive([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken) =>
        ArchivePageAsync(spaceId, id, cancellationToken);

    [HttpPost("{id:guid}/arquivar")]
    public async Task<IActionResult> Archive([FromRoute] Guid spaceId, [FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        var result = await categories.ArchiveAsync(context.UserId, spaceId, id, cancellationToken);
        return result.Outcome == CatalogOutcome.Success ? RedirectToAction(nameof(Index), new { spaceId })
            : Rejection(result) ?? await ArchivePageAsync(spaceId, id, cancellationToken);
    }

    private async Task<IActionResult> SaveAsync(Guid spaceId, Guid? id, CategoryForm form, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        if (ModelState.IsValid)
        {
            var result = await categories.SaveAsync(context.UserId, spaceId, id, form.Profile(), cancellationToken);
            if (result.Outcome == CatalogOutcome.Success) return RedirectToAction(nameof(Index), new { spaceId });
            if (Rejection(result) is { } rejected) return rejected;
        }

        return await EditorAsync(spaceId, id, form, cancellationToken);
    }

    private async Task<IActionResult> EditorAsync(Guid spaceId, Guid? id, CategoryForm? form, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;

        var catalog = await categories.ListAsync(spaceId, cancellationToken);
        if (id is not null)
        {
            var current = catalog.SingleOrDefault(category => category.Id == id);
            if (current is null) return NotFound();
            if (current.Archived && form is null) return RedirectToAction(nameof(Index), new { spaceId });
            form ??= new CategoryForm { Name = current.Name, Kind = current.Kind, ParentId = current.ParentId,
                Color = current.Color, Icon = current.Icon, IsEssential = current.IsEssential };
        }
        var parents = catalog.Where(category => category.ParentId is null && !category.Archived && category.Id != id).ToArray();
        return View("Form", new CategoryFormPage(context, form ?? new CategoryForm(), id, parents));
    }

    private async Task<IActionResult> ArchivePageAsync(Guid spaceId, Guid id, CancellationToken cancellationToken)
    {
        var (context, error) = await OpenSpaceAsync(spaceId, true, cancellationToken);
        if (context is null) return error!;
        var category = (await categories.ListAsync(spaceId, cancellationToken)).SingleOrDefault(category => category.Id == id);
        if (category is null) return NotFound();
        if (category.Archived) return RedirectToAction(nameof(Index), new { spaceId });

        return View("ArchiveCatalog", new CatalogArchivePage(context, WorkspaceNavigation.Categories, id, category.Name,
            "Arquivar categoria", "A categoria deixa de estar ativa e permanece disponível para consulta. Arquive antes as subcategorias ativas.",
            Url.Action(nameof(Index), new { spaceId })));
    }
}

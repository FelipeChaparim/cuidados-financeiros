using System.ComponentModel.DataAnnotations;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Spaces;

namespace CuidadosFinanceiros.Web.Models;

public sealed class RenameSpaceForm
{
    [Display(Name = "Nome do espaço"), Required(ErrorMessage = "Informe o nome do espaço.")]
    [StringLength(FinancialSpace.MaxNameLength, ErrorMessage = "Use até 100 caracteres no nome.")]
    public string Name { get; set; } = "";
}

public sealed record SpaceDetails(SpaceSummary Space, RenameSpaceForm Rename, string Section = WorkspaceNavigation.Overview);

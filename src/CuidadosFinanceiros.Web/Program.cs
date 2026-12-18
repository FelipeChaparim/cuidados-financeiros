using CuidadosFinanceiros.Web.Setup;

var builder = WebApplication.CreateBuilder(args);
builder.AddFoundation();

var app = builder.Build();
if (args is ["owner-create" or "owner-reset"])
{
    await using var scope = app.Services.CreateAsyncScope();
    Environment.ExitCode = await OwnerCommand.RunAsync(scope.ServiceProvider, args[0] == "owner-create");
    return;
}
app.UseFoundation();
app.MapControllers();

app.Run();

public partial class Program;

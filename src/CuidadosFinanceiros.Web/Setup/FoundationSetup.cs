using System.Threading.RateLimiting;
using CuidadosFinanceiros.Infrastructure.Finance;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using CuidadosFinanceiros.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace CuidadosFinanceiros.Web.Setup;

internal static class FoundationSetup
{
    internal static void AddFoundation(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var development = builder.Environment.IsDevelopment();
        var testing = builder.Environment.IsEnvironment("Testing");
#if PRIVATE_HOST
        if (development || testing)
            throw new InvalidOperationException("O pacote privado exige ambiente de publicação.");
#endif
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();
        var access = PrivateAccess.FromConfiguration(builder.Configuration["PrivateAccess:OwnerId"], !development && !testing)
            with { FamilyInvites = builder.Configuration.GetValue<bool>("PrivateAccess:FamilyInvites") };
        services.AddSingleton(access);
        if (access.OwnerId is Guid owner && access.FamilyInvites)
            services.AddSingleton(new FamilyGuestScope(owner));
        services.AddSingleton(new DemoAccess(!access.Enabled && (testing ||
            (development && builder.Configuration.GetValue<bool>("EnableDemo")))));
        if (!development && !testing)
            Deployment.Configure(builder);

        services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser().Build());
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "__Host-CuidadosFinanceiros.Csrf";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.Path = "/";
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("convites", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "sem-ip",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("identidade", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "sem-ip",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });

        services.AddDbContext<ApplicationDbContext>((serviceProvider, options) =>
        {
            var connection = PostgresConnection.Resolve(serviceProvider.GetRequiredService<IConfiguration>(),
                !development && !testing);
            options.UseNpgsql(connection, postgres => postgres.SetPostgresVersion(18, 0));
        });

        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.User.AllowedUserNameCharacters = string.Empty;
            options.SignIn.RequireConfirmedEmail = true;
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireLowercase = false;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        }).AddErrorDescriber<PortugueseIdentityErrors>()
          .AddEntityFrameworkStores<ApplicationDbContext>()
          .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));
        services.Configure<SecurityStampValidatorOptions>(options =>
            options.ValidationInterval = access.Enabled ? TimeSpan.Zero : TimeSpan.FromMinutes(5));
        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/conta/entrar";
            options.Cookie.Name = "__Host-CuidadosFinanceiros.Sessao";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.Path = "/";
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
        });
        var protection = services.AddDataProtection().SetApplicationName("CuidadosFinanceiros");
        var keyPath = builder.Configuration["DataProtection:KeyRingPath"];
        if (string.IsNullOrWhiteSpace(keyPath) && development)
            keyPath = ".local/keys";

        if (!string.IsNullOrWhiteSpace(keyPath))
            protection.PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(keyPath, builder.Environment.ContentRootPath)));
        else if (testing)
            protection.UseEphemeralDataProtectionProvider();
        else
            throw new InvalidOperationException("Configure DataProtection:KeyRingPath.");

        services.AddOptions<EmailSettings>().BindConfiguration("Email")
            .Validate(settings => settings.HasValidOrigin, "Configure Email:PublicOrigin como uma origem HTTPS.")
            .Validate(settings => access.Enabled || settings.HasValidSender, "Configure Email:From com um endereço válido.")
            .Validate(settings => access.Enabled || settings.IsSmtpConfigured ||
                ((development || testing) && !string.IsNullOrWhiteSpace(settings.PickupDirectory)),
                "Configure SMTP com STARTTLS para envio de e-mail.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AccountActivation>();
        services.AddScoped<SpaceAccess>();
        services.AddScoped<SpaceSharing>();
        services.AddScoped<SharingQueries>();
        services.AddScoped<CatalogWrites>();
        services.AddScoped<AccountCatalog>();
        services.AddScoped<CategoryCatalog>();
        services.AddScoped<MovementEngine>();
        services.AddScoped<CashLedgerWriter>();
        services.AddScoped<CardBilling>();
        services.AddScoped<CardEngine>();
        services.AddScoped<CardQueries>();
        services.AddHostedService<CardCloseWorker>();
        services.AddOptions<RecurringOptions>().Bind(builder.Configuration.GetSection(RecurringOptions.Section))
            .Validate(o => o.HorizonDays is >= 1 and <= 365 && o.PollMinutes is >= 1 and <= 60,
                "Configure horizonte de 1 a 365 dias e processamento de 1 a 60 minutos.")
            .ValidateOnStart();
        services.AddScoped<RecurringEngine>();
        services.AddScoped<RecurringQueries>();
        services.AddScoped<ProjectionQueries>();
        services.AddScoped<RecurrenceForecastQueries>();
        services.AddScoped<CalendarQueries>();
        services.AddScoped<ReportFactsQueries>();
        services.AddScoped<ReportPositionQueries>();
        services.AddScoped<FinancialReportQueries>();
        services.AddScoped<CompetenceQueries>();
        services.AddScoped<DashboardQueries>();
        services.AddScoped<PlanningWrites>();
        services.AddScoped<ReservationJournal>();
        services.AddScoped<GoalService>();
        services.AddScoped<BudgetService>();
        services.AddHostedService<RecurringWorker>();
        services.AddScoped<MovementQueries>();
        services.AddScoped<IAccountEmail, AccountEmail>();
    }

    internal static void UseFoundation(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
        {
            if (app.Configuration.GetValue<bool>("RENDER"))
            {
                app.Use(async (context, next) =>
                {
                    // O Render encerra TLS na borda. Não consumir IP ou Host de cabeçalhos encaminhados.
                    var request = context.Request;
                    if (request.Headers["X-Forwarded-Proto"].ToString().Equals("https", StringComparison.OrdinalIgnoreCase)
                        || (HttpMethods.IsGet(request.Method) && request.Path is { Value: "/health/ready" or "/health/live" }))
                        request.Scheme = Uri.UriSchemeHttps;
                    await next(context);
                });
            }
            else
                app.UseForwardedHeaders();
            app.Use(async (context, next) =>
            {
                if (!context.Request.IsHttps)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }
                await next(context);
            });
            app.UseHsts();
        }

        app.UseRequestLocalization(new RequestLocalizationOptions()
            .SetDefaultCulture("pt-BR").AddSupportedCultures("pt-BR").AddSupportedUICultures("pt-BR"));
        app.UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => true });
        app.UseStatusCodePages(async status =>
        {
            var response = status.HttpContext.Response;
            response.ContentType = "text/plain; charset=utf-8";
            var message = response.StatusCode switch
            {
                400 => "A solicitação é inválida. Recarregue a página e tente novamente.",
                403 => "Você não tem permissão para esta operação.",
                404 => "Página não encontrada.",
                429 => "Muitas tentativas. Aguarde um momento e tente novamente.",
                _ => "A solicitação não pôde ser concluída."
            };
            await response.WriteAsync(message);
        });
        app.UseHttpsRedirection();
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["X-Frame-Options"] = "DENY";
            headers[HeaderNames.XContentTypeOptions] = "nosniff";
            headers[HeaderNames.ContentSecurityPolicy] =
                "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; form-action 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
            await next(context);
        });

        app.UseStaticFiles();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            await next(context);
        });
        app.MapGet("/health/live", () => Results.Text("OK")).AllowAnonymous();
        app.MapGet("/health/ready", Deployment.ReadyAsync).AllowAnonymous();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        var access = app.Services.GetRequiredService<PrivateAccess>();
        if (access.Enabled)
            app.Use(access.RestrictAsync);
        app.UseAuthorization();
    }
}

using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using GlowCare.Core;

namespace GlowCare.Api;

public sealed class FileEmailSender(string directory, ILogger<FileEmailSender> log) : IEmailSender
{
    public async Task SendAsync(OutboxEmail email, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{email.CreatedAt:yyyyMMddHHmmssfff}-{email.Id:N}.txt");
        await File.WriteAllTextAsync(path, $"To: {email.To}\nSubject: {email.Subject}\n\n{email.Body}\n", ct);
        log.LogInformation("Development email written to {Path}", path);
    }
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
}

/// <summary>Works with any SMTP service. Replace IEmailSender to use a provider SDK instead.</summary>
public sealed class SmtpEmailSender(SmtpOptions options) : IEmailSender
{
    public async Task SendAsync(OutboxEmail email, CancellationToken ct = default)
    {
        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(options.UserName, options.Password),
        };
        using var message = new MailMessage(options.From, email.To, email.Subject, email.Body);
        await client.SendMailAsync(message, ct);
    }
}

public sealed class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Email dispatch cycle failed");
            }
        }
    }
}

public static class Setup
{
    public static void AddGlowCare(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;
        var dev = builder.Environment.IsDevelopment();
        var appData = config["AppData"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(appData);

        services.Configure<GlowCareOptions>(config.GetSection("GlowCare"));
        services.AddSingleton(TimeProvider.System);

        var connection = config.GetConnectionString("GlowCare");
        if (!string.IsNullOrWhiteSpace(connection))
        {
#if SQLSERVER
            GlowCare.Infrastructure.SqlServer.SqlServerSetup.AddGlowCareSqlServer(services, connection);
#else
            throw new InvalidOperationException("This build has no SQL Server support (UseSqlServer=false).");
#endif
        }
        else if (dev)
        {
            var db = new JsonFileDatabase(Path.Combine(appData, "dev-data.json"));
            services.AddScoped(_ => db.Open());
            services.AddScoped<IMarketplaceData>(_ => db.OpenMarketplace());
        }
        else throw new InvalidOperationException("ConnectionStrings:GlowCare is required outside Development.");

        var keyText = config["Documents:Key"];
        if (string.IsNullOrWhiteSpace(keyText))
        {
            if (!dev) throw new InvalidOperationException("Documents:Key (base64, 32 bytes) is required outside Development.");
            var keyFile = Path.Combine(appData, "dev-document.key");
            if (!File.Exists(keyFile)) File.WriteAllText(keyFile, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            keyText = File.ReadAllText(keyFile);
        }
        var documentRoot = config["Documents:Path"] ?? Path.Combine(appData, "documents");
        services.AddSingleton<IDocumentStorage>(new EncryptedFileStorage(documentRoot, Convert.FromBase64String(keyText)));

        var smtp = config.GetSection("Email:Smtp").Get<SmtpOptions>();
        if (!string.IsNullOrWhiteSpace(smtp?.Host)) services.AddSingleton<IEmailSender>(new SmtpEmailSender(smtp));
        else if (dev) services.AddSingleton<IEmailSender>(sp =>
            new FileEmailSender(Path.Combine(appData, "emails"), sp.GetRequiredService<ILogger<FileEmailSender>>()));
        else throw new InvalidOperationException("Email:Smtp settings are required outside Development.");

        services.AddScoped<AccountService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<OutboxDispatcher>();
        services.AddHostedService<OutboxWorker>();
    }

    public static async Task InitializeAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
#if SQLSERVER
        if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup") && !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("GlowCare")))
            await GlowCare.Infrastructure.SqlServer.SqlServerSetup.MigrateAsync(scope.ServiceProvider);
#endif
        var email = app.Configuration["InitialAdmin:Email"];
        var password = app.Configuration["InitialAdmin:Password"];
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
            await accounts.EnsureAdministratorAsync(email, password);
        if (app.Environment.IsDevelopment())
        {
            await accounts.EnsureDemoRegistrationsAsync();
            await DemoMarketplaceInitializer.SeedAsync(
                scope.ServiceProvider.GetRequiredService<IGlowCareData>(),
                scope.ServiceProvider.GetRequiredService<IMarketplaceData>());
        }
    }
}

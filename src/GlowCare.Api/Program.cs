using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GlowCare.Api;
using GlowCare.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
var dev = builder.Environment.IsDevelopment();

builder.AddGlowCare();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var maxRequest = builder.Configuration.GetValue("Limits:MaxRequestBytes", 30L * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxRequest);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxRequest);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "glowcare";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = dev ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    // Re-check the stored account on every request so that account changes apply at once.
    o.Events.OnValidatePrincipal = async c =>
    {
        var data = c.HttpContext.RequestServices.GetRequiredService<IGlowCareData>();
        var account = await data.FindByIdAsync(c.Principal!.UserId(), c.HttpContext.RequestAborted);
        if (account is null || !account.EmailVerified || account.IsSuspended
            || account.Documents.Any(d => d.ExpiresAt.HasValue && d.ExpiresAt.Value <= DateTimeOffset.UtcNow)
            || !c.Principal!.IsInRole(account.Role.ToString()))
        {
            c.RejectPrincipal();
            await c.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
        else if (account.CanOperate)
        {
            ((ClaimsIdentity)c.Principal.Identity!).AddClaim(new Claim("operate", "true"));
        }
    };
});

builder.Services.AddAuthorization(o =>
{
    foreach (var role in Enum.GetNames<Role>())
        o.AddPolicy(role, p => p.RequireRole(role).RequireClaim("operate", "true"));
});

var permits = builder.Configuration.GetValue("Limits:AuthRequestsPerMinute", 20);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (c, ct) => await c.HttpContext.Response.WriteAsJsonAsync(new { errors = new[] { new Error("", "too_many_requests") } }, ct);
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler(e => e.Run(async http =>
{
    var error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, code) = error switch
    {
        ConcurrencyException => (409, "conflict"),
        BadHttpRequestException b => (b.StatusCode, b.StatusCode == 413 ? "file_too_large" : "bad_request"),
        InvalidDataException => (413, "file_too_large"),
        _ => (500, "server_error"),
    };
    http.Response.StatusCode = status;
    await http.Response.WriteAsJsonAsync(new { errors = new[] { new Error("", code) } });
}));

if (!dev)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.Use(async (http, next) =>
{
    http.Response.Headers.XContentTypeOptions = "nosniff";
    http.Response.Headers.XFrameOptions = "DENY";
    http.Response.Headers["Referrer-Policy"] = "no-referrer";
    http.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self'; img-src 'self' data:; frame-src https://www.openstreetmap.org; frame-ancestors 'none'";
    if (http.Request.Path.StartsWithSegments("/api"))
    {
        http.Response.Headers.CacheControl = "no-store";
        // Cross-site pages cannot set a custom header without CORS permission, which is not granted.
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
            && http.Request.Headers["X-GlowCare"] != "1")
        {
            http.Response.StatusCode = 400;
            await http.Response.WriteAsJsonAsync(new { errors = new[] { new Error("", "bad_request") } });
            return;
        }
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapMarketplace();
app.MapGlowCare();
app.MapFallbackToFile("index.html");

await app.InitializeAsync();
app.Run();

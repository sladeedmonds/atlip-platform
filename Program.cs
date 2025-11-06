using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;
using Microsoft.Identity.Web.UI;
using ATLIP.Services;

var builder = WebApplication.CreateBuilder(args);

// Add distributed memory cache for token persistence
// In development, tokens will persist in memory during hot reload
// For production, consider using Redis or SQL Server distributed cache
builder.Services.AddDistributedMemoryCache();

// Add session services for authentication state persistence
// Sessions persist across requests but not app restarts
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// Add Microsoft Identity Web authentication with Graph scopes
builder.Services.AddMicrosoftIdentityWebAppAuthentication(builder.Configuration, "EntraId")
    .EnableTokenAcquisitionToCallDownstreamApi(new string[] { "User.Read", "User.ReadBasic.All", "UserAuthenticationMethod.Read.All" })
    .AddDistributedTokenCaches(); // Distributed cache for tokens - persists during hot reload

// Add custom services
builder.Services.AddHttpClient<IGraphService, GraphService>();
builder.Services.AddHttpClient<IMfaService, MfaService>();

// Add services to the container
builder.Services.AddRazorPages(options =>
{
    // Require authentication for all pages except public ones
    options.Conventions.AuthorizeFolder("/");
}).AddMicrosoftIdentityUI();

// Add authorization
builder.Services.AddAuthorization();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();
app.MapControllers(); // For Microsoft Identity UI controllers

app.Run();

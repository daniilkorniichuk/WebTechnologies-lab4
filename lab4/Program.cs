using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using Lab4;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie();
builder.Services.AddAuthorization();
builder.Services.AddHttpClient();
builder.Services.AddHostedService<BinanceTracker>();

builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.ListenAnyIP(5001, listenOptions =>
    {
        listenOptions.UseHttps(httpsOptions =>
        {
            var pemCert = X509Certificate2.CreateFromPemFile(@"../../cert.pem", @"../../key.pem");
            httpsOptions.ServerCertificate = new X509Certificate2(pemCert.Export(X509ContentType.Pkcs12));
            httpsOptions.SslProtocols = SslProtocols.Tls12;
        });
    });
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseWebSockets();

const string clientId = "514b6f907e1ff8e9e24f";
const string clientSecret = "1b93acf26b5c9c41c7df325763c07c4b345cb693";
const string casdoorUrl = "http://localhost:7001";
const string redirectUri = "https://localhost:5001/signin-oidc";

app.MapGet("/login", () =>
{
    const string authUrl = $"{casdoorUrl}/login/oauth/authorize?client_id={clientId}&response_type=code&redirect_uri={redirectUri}&scope=openid profile&state=lab4";
    return Results.Redirect(authUrl);
});

app.MapGet("/signin-oidc", async (HttpContext context, IHttpClientFactory httpClientFactory) =>
{
    var code = context.Request.Query["code"].ToString();
    if (string.IsNullOrEmpty(code)) return Results.BadRequest();

    var client = httpClientFactory.CreateClient();
    var tokenResponse = await client.PostAsync($"{casdoorUrl}/api/login/oauth/access_token", new FormUrlEncodedContent(
        new[]
        {
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("client_id", clientId),
            new KeyValuePair<string, string>("client_secret", clientSecret),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", redirectUri)
        }));

    var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
    using var doc = JsonDocument.Parse(tokenJson);

    var idToken = doc.RootElement.GetProperty("id_token").GetString();

    var jwksJson = await client.GetStringAsync($"{casdoorUrl}/.well-known/jwks");
    var jwks = new JsonWebKeySet(jwksJson);

    var validationParameters = new TokenValidationParameters
    {
        ValidateIssuer = false,
        ValidateAudience = true,
        ValidAudience = clientId,
        ValidateLifetime = true,
        IssuerSigningKeys = jwks.GetSigningKeys()
    };

    var handler = new JwtSecurityTokenHandler();
    var principal = handler.ValidateToken(idToken, validationParameters, out var validatedToken);

    var username = principal.FindFirst("name")?.Value ?? "Unknown";

    var claims = new List<Claim> { new Claim(ClaimTypes.Name, username) };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

    return Results.Redirect("/index.html");
});

BinanceTracker.OnPriceUpdated += async (symbol, price) => 
{
    await WebSocketHandler.Broadcast(symbol, price);
};

app.Map("/ws", async (HttpContext context) =>
{
    await WebSocketHandler.Handle(context);
}).RequireAuthorization(); 

app.Run();
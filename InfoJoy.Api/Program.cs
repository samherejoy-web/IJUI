using FluentValidation;
using FluentValidation.AspNetCore;
using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using InfoJoy.Api.Middleware;
using InfoJoy.Api.Services;
using InfoJoy.Api.Validators;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ── Database ──────────────────────────────────────────────────────────────────
builder.Services.AddDbContext<InfoJoyContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)
    )
);

// ── Redis ─────────────────────────────────────────────────────────────────────
var redisConn = builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379";
builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<Program>>();
    try { return ConnectionMultiplexer.Connect(redisConn); }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Redis unavailable — running without cache");
        return ConnectionMultiplexer.Connect("localhost:6379,abortConnect=false");
    }
});
builder.Services.AddScoped<IRedisService, RedisService>();

// ── Email ─────────────────────────────────────────────────────────────────────
builder.Services.AddScoped<IEmailService, EmailService>();

// ── Identity ──────────────────────────────────────────────────────────────────
builder.Services.AddIdentity<AppUser, IdentityRole>(options => {
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = false;
})
.AddEntityFrameworkStores<InfoJoyContext>()
.AddDefaultTokenProviders();

// ── JWT Authentication ────────────────────────────────────────────────────────
var jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key not configured");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "InfoJoy";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "InfoJoyClient";

builder.Services.AddAuthentication(options => {
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options => {
    options.TokenValidationParameters = new TokenValidationParameters {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ClockSkew = TimeSpan.Zero
    };
    options.Events = new JwtBearerEvents {
        OnMessageReceived = ctx => {
            if (ctx.Request.Headers.TryGetValue("authorization-infojoy", out var token))
                ctx.Token = token.ToString().Trim();
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

// ── CORS ──────────────────────────────────────────────────────────────────────
builder.Services.AddCors(options => {
    options.AddPolicy("NextJs", policy => {
        var configOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
        var localOrigins = new[] {
            "http://localhost:3000", "https://localhost:3000",
            "http://localhost:3001", "https://localhost:3001",
        };
        policy.WithOrigins(configOrigins.Union(localOrigins).ToArray())
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// ── MVC + JSON ────────────────────────────────────────────────────────────────
builder.Services.AddControllers()
    .AddJsonOptions(opts => {
        opts.JsonSerializerOptions.PropertyNamingPolicy = null;
        opts.JsonSerializerOptions.DictionaryKeyPolicy = null;
    });
// ── FluentValidation ─────────────────────────────────────────────────────────
builder.Services.AddFluentValidationAutoValidation()
    .AddFluentValidationClientsideAdapters();
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services.AddEndpointsApiExplorer();

// ── HTTP clients (AI search → Elasticsearch) ──────────────────────────────────
builder.Services.AddHttpClient("elasticsearch", client => {
    var esUrl = builder.Configuration["Elasticsearch:Url"] ?? "http://localhost:9200";
    client.BaseAddress = new Uri(esUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
    var user = builder.Configuration["Elasticsearch:Username"];
    var pass = builder.Configuration["Elasticsearch:Password"];
    if (!string.IsNullOrEmpty(user) && !string.IsNullOrEmpty(pass))
    {
        var creds = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{user}:{pass}"));
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", creds);
    }
});

// ── Response compression ──────────────────────────────────────────────────────
builder.Services.AddResponseCompression(opts => {
    opts.EnableForHttps = true;
    opts.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    opts.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

// ── Swagger ───────────────────────────────────────────────────────────────────
builder.Services.AddSwaggerGen(c => {
    c.SwaggerDoc("v1", new() { Title = "InfoJoy API", Version = "v1" });
    c.AddSecurityDefinition("infojoy-token", new Microsoft.OpenApi.Models.OpenApiSecurityScheme {
        Name = "authorization-infojoy",
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
    });
    c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement {{
        new Microsoft.OpenApi.Models.OpenApiSecurityScheme {
            Reference = new Microsoft.OpenApi.Models.OpenApiReference {
                Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "infojoy-token" }
        }, Array.Empty<string>()
    }});
});

var app = builder.Build();

// ── Auto-Migrate & Seed ───────────────────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try {
        var ctx = scope.ServiceProvider.GetRequiredService<InfoJoyContext>();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await ctx.Database.EnsureCreatedAsync();
        await DataSeeder.SeedAsync(ctx, userMgr, roleMgr);
        logger.LogInformation("Database ready");
    }
    catch (Exception ex) {
        logger.LogError(ex, "Error during database initialization");
    }
}

app.UseResponseCompression();
app.UseSwagger();
app.UseSwaggerUI(c => { c.SwaggerEndpoint("/swagger/v1/swagger.json", "InfoJoy API v1"); c.RoutePrefix = "swagger"; });

app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseCors("NextJs");
app.UseMiddleware<RateLimitMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// ── Health check ──────────────────────────────────────────────────────────────
app.MapGet("/health", async (InfoJoyContext db, IConnectionMultiplexer redis, IHttpClientFactory httpFactory, IConfiguration cfg) => {
    var dbOk = false;
    try { await db.Database.ExecuteSqlRawAsync("SELECT 1"); dbOk = true; } catch { }

    var redisOk = false;
    try { redisOk = redis.IsConnected; } catch { }

    var esOk = false;
    var esUrl = cfg["Elasticsearch:Url"];
    if (!string.IsNullOrEmpty(esUrl))
    {
        try {
            var esClient = httpFactory.CreateClient("elasticsearch");
            using var resp = await esClient.GetAsync("/_cluster/health?timeout=3s");
            esOk = resp.IsSuccessStatusCode;
        } catch { }
    }

    var status = dbOk ? (redisOk ? "healthy" : "degraded") : "unhealthy";
    return Results.Ok(new {
        status, timestamp = DateTime.UtcNow,
        components = new { sql = dbOk, redis = redisOk, elasticsearch = esUrl != null ? esOk : (bool?)null }
    });
});

app.Run();

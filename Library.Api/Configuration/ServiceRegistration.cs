using System.Security.Cryptography;
using System.Text;
using Library.Integrations;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace Library.Configuration;

public static class ServiceRegistration
{
    public static void AddLibrary(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<LibraryDb>(o => o.UseSqlite(config.GetConnectionString("Library")
            ?? "Data Source=book-club.db;Foreign Keys=True"));
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IBookService, BookService>();
        services.AddScoped<ILoanService, LoanService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<ReaderPolicy>();
        services.AddScoped<ReservationQueue>();
        services.AddHttpClient<IOpenLibraryClient, OpenLibraryClient>(client =>
        {
            client.BaseAddress = new Uri("https://openlibrary.org/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BookClubApi/1.0");
        }).AddStandardResilienceHandler(options =>
        {
            options.Retry.MaxRetryAttempts = 2;
            options.Retry.Delay = TimeSpan.FromMilliseconds(250);
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(4);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(12);
        });
    }

    public static void AddDocumentation(this IServiceCollection services)
    {
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo { Title = "Книжный клуб", Version = "v1" });
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
            });
            o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
            });
        });
    }

    public static void AddJwt(this IServiceCollection services, IConfiguration config)
    {
        var secret = config["Jwt:Key"];
        var key = new SymmetricSecurityKey(secret is null
            ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(secret));
        if (key.KeySize < 256) throw new InvalidOperationException("Jwt:Key must contain at least 32 bytes.");
        services.AddSingleton(new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = "library", ValidAudience = "library-api", IssuerSigningKey = key,
                RoleClaimType = "role", ClockSkew = TimeSpan.Zero
            };
            o.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var db = context.HttpContext.RequestServices.GetRequiredService<LibraryDb>();
                    var principal = context.Principal!;
                    var id = int.Parse(principal.FindFirst("sub")!.Value);
                    var role = principal.FindFirst("role")?.Value;
                    if (!await db.Users.AnyAsync(x => x.Id == id && x.IsActive && x.Role == role,
                            context.HttpContext.RequestAborted))
                        context.Fail("Inactive or changed account");
                }
            };
        });
        services.AddAuthorization();
    }
}

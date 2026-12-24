// ============================================
// IMPORTS
// ============================================

using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.EntityFrameworkCore;

// ============================================
// CREACIÓN DEL BUILDER
// ============================================

var builder = WebApplication.CreateBuilder(args);

// 🔹 Límites y servidor: cuerpo acotado y sin la cabecera "Server"
builder.Services.Configure<LimitesOptions>(builder.Configuration.GetSection(LimitesOptions.Seccion));
builder.WebHost.ConfigureKestrel((contexto, kestrel) =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize =
        (contexto.Configuration.GetSection(LimitesOptions.Seccion).Get<LimitesOptions>() ?? new()).CuerpoMaximoBytes;
});
builder.Services.AddLimites();
builder.Services.AddProxyDeConfianza();
builder.Services.AddHttpsRedirection(options => options.HttpsPort = 443);
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

// ============================================
// CONFIGURACIÓN DE SERVICIOS (DEPENDENCY INJECTION)
// ============================================

// 🔹 Agregar soporte para Controllers (API REST)
//    - Los errores de validación salen con los nombres de campo del JSON
//      (camelCase) y en el mismo formato ProblemDetails que el resto.
builder.Services
    .AddControllers(options =>
        options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider()))
    .ConfigureApiBehaviorOptions(options =>
        options.InvalidModelStateResponseFactory = RespuestasDeError.ModeloInvalido);

// 🔹 Errores uniformes: ninguna excepción llega al cliente como traza
builder.Services.AddExceptionHandler<ManejadorGlobalDeErrores>();
builder.Services.AddProblemDetails();

// 🔹 Servicios de la aplicación (reglas de negocio)
builder.Services.AddSingleton<IReloj, RelojClinica>();
builder.Services.AddScoped<EspecialidadService>();
builder.Services.AddScoped<DoctorService>();
builder.Services.AddScoped<PacienteService>();
builder.Services.AddScoped<CitaService>();
builder.Services.AddScoped<ConsultaService>();
builder.Services.AddScoped<PanelService>();
builder.Services.AddScoped<UsuarioService>();
builder.Services.AddHttpClient<ICuentasSupabase, CuentasSupabase>(http => http.Timeout = TimeSpan.FromSeconds(10));

// 🔹 Inicio de sesión y permisos por rol (cerrado por defecto)
builder.Services.AddAutenticacion(builder.Configuration);

// 🔹 Configurar Swagger (documentación automática de la API)
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 🔹 Conexión a PostgreSQL (Supabase); ver Data/Conexion.cs
var connectionString = Conexion.Api(builder.Configuration);
builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connectionString));

// 🔹 CORS: solo los orígenes de Cors:Origenes. En producción la lista está vacía
//    porque el frontend y el API comparten dominio.
var origenes = builder.Configuration.GetSection("Cors:Origenes").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(origenes)
    .WithMethods("GET", "POST", "PUT", "DELETE")
    .WithHeaders("Content-Type", "Authorization")
    .WithExposedHeaders(PaginacionExtensions.CabeceraTotal))); // total de la paginación

// ============================================
// CREAR LA APP
// ============================================

var app = builder.Build();

// ============================================
// CONFIGURACIÓN DEL PIPELINE HTTP
// ============================================

// 🔹 IP y protocolo reales cuando hay un proxy de confianza delante
if (app.Configuration.GetValue<bool>("Proxy:Confiar"))
    app.UseForwardedHeaders();

app.UseCabecerasDeSeguridad();

// 🔹 Manejo global de errores (cubre todo lo que viene después)
app.UseExceptionHandler();
app.UseStatusCodePages(contexto =>
    RespuestasDeError.Escribir(contexto.HttpContext, contexto.HttpContext.Response.StatusCode));

// 🔹 Swagger solo en desarrollo; HTTPS obligatorio fuera de él
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// 🔹 Mapear controllers (activar endpoints)
app.MapControllers();

// 🔹 Health check: confirma que la API llega a la base de datos
app.MapGet("/api/health", async (ApplicationDbContext db, ILogger<Program> logger) =>
{
    try
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.CloseConnectionAsync();
        return Results.Ok(new { status = "ok", database = "conectada" });
    }
    catch (Exception ex)
    {
        // El motivo queda en el log; hacia fuera no se revela nada interno.
        logger.LogError(ex, "Health check: no se pudo conectar con la base de datos");
        return Results.Problem(
            title: "No se pudo conectar con la base de datos",
            detail: "La base de datos no responde. Inténtelo de nuevo en unos minutos.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

// ============================================
// EJECUTAR LA APP
// ============================================

app.Run();

// Permite que el proyecto de pruebas arranque la API en memoria
// (WebApplicationFactory<Program>).
public partial class Program { }

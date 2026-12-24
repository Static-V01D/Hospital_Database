using System.Net.Http.Headers;
using System.Security.Cryptography;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HospitalAPI.Tests;

/// <summary>
/// Firma tokens como los de Supabase Auth con una llave de prueba. Lo único que
/// cambia respecto a producción es la llave pública: el resto de la validación
/// (emisor, audiencia, vencimiento, algoritmo) es la real.
/// </summary>
public static class Sesiones
{
    public const string Emisor = "https://tlwxeoegldvwluwwqgmb.supabase.co/auth/v1";
    public static readonly Guid AdminId = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    public static readonly Guid RecepcionId = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private static readonly ECDsaSecurityKey Llave = NuevaLlave();
    public static ECDsaSecurityKey NuevaLlave() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = Guid.NewGuid().ToString() };

    public static void Configurar(IServiceCollection services)
    {
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Configuration = new OpenIdConnectConfiguration { Issuer = Emisor };
            options.Configuration.SigningKeys.Add(Llave);
        });
        services.RemoveAll<ICuentasSupabase>();
        services.AddSingleton<ICuentasSupabase, CuentasFalsas>();
    }

    public static string Token(
        Guid id, string aal = "aal2", string emisor = Emisor, string audiencia = "authenticated",
        DateTime? vence = null, SecurityKey? llave = null, Dictionary<string, object>? extra = null)
    {
        var fin = vence ?? DateTime.UtcNow.AddMinutes(30);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = emisor,
            Audience = audiencia,
            NotBefore = fin.AddHours(-1),
            IssuedAt = fin.AddHours(-1),
            Expires = fin,
            Claims = new Dictionary<string, object>(extra ?? []) { ["sub"] = id.ToString(), ["aal"] = aal, ["role"] = "authenticated" },
            SigningCredentials = new SigningCredentials(llave ?? Llave, SecurityAlgorithms.EcdsaSha256),
        });
    }

    public static HttpClient ConToken(this HttpClient cliente, string token)
    {
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return cliente;
    }
}

public class CuentasFalsas : ICuentasSupabase
{
    public List<Guid> Borradas { get; } = [];
    public Task<EnlaceSupabase> Invitar(string correo) => Task.FromResult(new EnlaceSupabase(Guid.NewGuid(), "codigo-invitacion"));
    public Task<EnlaceSupabase> Recuperar(string correo) => Task.FromResult(new EnlaceSupabase(Guid.Empty, "codigo-recuperacion"));
    public Task Borrar(Guid id) { Borradas.Add(id); return Task.CompletedTask; }
}

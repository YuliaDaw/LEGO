using LEGO.Modelo;
using Microsoft.IdentityModel.Tokens;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LEGO.Backend.Services;

// Emite JWT firmados para los dos clientes: WPF y Consola.
public sealed class JwtTokenService
{
    public const string ClaimId = "sub";
    public const string ClaimNombre = "name";
    public const string ClaimEmail = "email";
    private readonly SigningCredentials _firma;
    private readonly string _issuer;
    private readonly string _audience;

    public JwtTokenService(SecurityKey key, string issuer, string audience)
    {
        _firma = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        _issuer = issuer;
        _audience = audience;
    }

    public (string Token, DateTimeOffset ExpiresAtUtc) CrearToken(Usuario usuario)
    {
        var expira = DateTimeOffset.UtcNow.AddHours(2);
        var claims = new[]
        {
            new Claim(ClaimId, usuario.Id.ToString()),
            new Claim(ClaimNombre, usuario.NombreUsuario),
            new Claim(ClaimEmail, usuario.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var jwt = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expira.UtcDateTime,
            signingCredentials: _firma);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expira);
    }
}

// Revocación inmediata de tokens mientras el proceso Backend siga en marcha.
// Para varios servidores o revocaciones persistentes debe reemplazarse por MySQL/Redis.
public sealed class JwtRevocationService
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _revocados = new();

    public bool EstaRevocado(string jti)
    {
        if (!_revocados.TryGetValue(jti, out var fecha)) return false;
        if (fecha > DateTimeOffset.UtcNow) return true;
        _revocados.TryRemove(jti, out _);
        return false;
    }

    public void Revocar(string jti, DateTimeOffset expira)
    {
        if (expira > DateTimeOffset.UtcNow)
            _revocados[jti] = expira;
    }
}

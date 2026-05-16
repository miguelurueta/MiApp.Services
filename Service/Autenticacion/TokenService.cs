using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.Models.Account;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace MiApp.Services.Service.Autenticacion
{
    
    public interface ITokenService {
        public (string token, DateTime exp) CrearToken(
            int empresaId,
            GestorModulo modulo,
            UsuarioAutenticadoDTO usuario);
        public (string token, DateTime expiracion, string jti) CrearTokenRecovery(
       int idEmpresa,
       int idModulo,
       int usuarioId,
       Guid challengeId,
       int minutosExpira);
        public ClaimsPrincipal? ValidarToken(string token);
    }

    public class TokenService: ITokenService
    {
        private readonly IConfiguration _config;

        public TokenService(IConfiguration config)
        {
            _config = config;
        }

        public (string token, DateTime exp) CrearToken(
            int empresaId,
            GestorModulo modulo,
            UsuarioAutenticadoDTO usuario)
        {
            var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, $"{empresaId}:{modulo.ID_MODULO}:{usuario.usuarioId}"),
            new Claim(ClaimTypes.NameIdentifier, usuario.usuarioId.ToString()),
            new Claim("emp", empresaId.ToString()),
            new Claim("mod", modulo.ID_MODULO.ToString()),
            new Claim("modName", modulo.NOMBRE_MODULO),
            new Claim("uid", usuario.usuarioId.ToString()),
            new Claim("login", usuario.login),
            new Claim("name", usuario.nombre),
            new Claim("usuarioid", usuario.usuarioId.ToString()),
            new Claim("IdUsuarioWorkflow", usuario.IdUsuarioWorkflow.ToString()),
            new Claim("IdUsuarioWorkflowExt", usuario.IdUsuarioWorkflowExt.ToString()),
            new Claim("IdUsuarioRadicador", usuario.IdUsuarioRadicador.ToString()),
            new Claim("IdUsuarioDa", usuario.IdUsuarioDa.ToString())
        };

            if (!string.IsNullOrWhiteSpace(usuario.defaulaliaswf))
                claims.Add(new Claim("defaulaliaswf", usuario.defaulaliaswf));
            if (!string.IsNullOrWhiteSpace(modulo.defaultDbAlias))
                claims.Add(new Claim("defaulalias", modulo.defaultDbAlias));
            if (!string.IsNullOrWhiteSpace(usuario.email))
                claims.Add(new Claim("email", usuario.email));
            foreach (var p in usuario.permisos.Distinct())
                claims.Add(new Claim("perm", p));

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var minutes = int.Parse(_config["Jwt:Minutes"]!);
            var exp = DateTime.UtcNow.AddMinutes(minutes);

            var jwt = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: exp,
                signingCredentials: creds
            );
            

            return (new JwtSecurityTokenHandler().WriteToken(jwt), exp);
        }

        public (string token, DateTime expiracion, string jti) CrearTokenRecovery(
        int idEmpresa,
        int idModulo,
        int usuarioId,
        Guid challengeId,
        int minutosExpira 
    )
        {
            var now = DateTime.UtcNow;
            var exp = now.AddMinutes(minutosExpira);

            // 🔒 single-use id
            var jti = Guid.NewGuid().ToString("N");

            var claims = new List<Claim>
        {
            new("pur", "RECOVERY"),
            new("emp", idEmpresa.ToString()),
            new("mod", idModulo.ToString()),
            new("uid", usuarioId.ToString()),
            new("cid", challengeId.ToString()),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        };

            // 🔑 clave JWT (usa tu config real)
            var key = _config["Jwt:Key"];
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException("Jwt:Key no configurado.");

            var issuer = _config["Jwt:Issuer"];
            var audience = _config["Jwt:Audience"];

            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
            var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                notBefore: now,
                expires: exp,
                signingCredentials: creds
            );

            var jwt = new JwtSecurityTokenHandler().WriteToken(token);
            return (jwt, exp, jti);
        }

        public ClaimsPrincipal? ValidarToken(string token)
        {
            // usa tu validación existente; dejo una base típica
            var key = _config["Jwt:Key"];
            var issuer = _config["Jwt:Issuer"];
            var audience = _config["Jwt:Audience"];

            if (string.IsNullOrWhiteSpace(key)) return null;

            var handler = new JwtSecurityTokenHandler();
            var parameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                ValidateIssuer = !string.IsNullOrWhiteSpace(issuer),
                ValidIssuer = issuer,
                ValidateAudience = !string.IsNullOrWhiteSpace(audience),
                ValidAudience = audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };

            try
            {
                return handler.ValidateToken(token, parameters, out _);
            }
            catch
            {
                return null;
            }
        }
    }
}

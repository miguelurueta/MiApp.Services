using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.Models.Account;

namespace MiApp.Services.Service.Autenticacion.SecondFactor
{
    public interface ITokenIssuer
    {
        Task<(string token, DateTime exp)> IssueAsync(int idEmpresa, GestorModulo modulo, UsuarioAutenticadoDTO usuario);
    }

    public class TokenIssuer : ITokenIssuer
    {
        private readonly ITokenService _tokenService; // tu servicio real

        public TokenIssuer(ITokenService tokenService)
        {
            _tokenService = tokenService;
        }

        public Task<(string token, DateTime exp)> IssueAsync(int idEmpresa, GestorModulo modulo, UsuarioAutenticadoDTO usuario)
        {
            // ⚠️ módulo es tu tipo real (el que retorna moduloResp.Data). Ajusta el tipo del parámetro si quieres tiparlo fuerte.
            var (token, exp) = _tokenService.CrearToken(idEmpresa, modulo, usuario);
            return Task.FromResult((token, exp));
        }
    }

}

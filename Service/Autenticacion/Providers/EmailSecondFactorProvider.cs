using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Auntetnicacion;
using MiApp.Repository.Repositorio.Autenticacion;
using MiApp.Services.Service.SessionHelper;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text.Json;
namespace MiApp.Services.Service.Autenticacion.Providers
{
    public interface ISecondFactorProvider
    {
        SecondFactorProviderType Type { get; }
        Task<AppResponses<SegundoFactorResultado?>> CreateTokenSegundoFactorAutenticacion(
    UserAuthContext auth, int TiempoExpiracionMinutos,
    string defaultAlias);
        //Task<bool> ValidaTokenSegundoFactor(string authUserId, string code, string? storedHash);
    }

    public class EmailSecondFactorProvider : ISecondFactorProvider
    {
        public SecondFactorProviderType Type => SecondFactorProviderType.EMAIL;
        private readonly ILogger<EmailSecondFactorProvider> _logger;
        private readonly ISecondFactorChallengeRepository _repo;
        private readonly IEmailSender _emailSender;

        public EmailSecondFactorProvider(ISecondFactorChallengeRepository repo, IEmailSender emailSender, ILogger<EmailSecondFactorProvider> logger)
        {
            _repo = repo;
            _emailSender = emailSender;
            _logger = logger;
        }
        public async Task<AppResponses<SegundoFactorResultado?>> CreateTokenSegundoFactorAutenticacion(
    UserAuthContext auth, int TiempoExpiracionMinutos,
    string defaultAlias)
        {
            try
            {
                // Política: si no hay email, no activamos segundo factor
                if (string.IsNullOrWhiteSpace(auth.Usuario.email))
                    return new AppResponses<SegundoFactorResultado?>
                    {
                        success = false,
                        message = "El usuario no tiene un correo electrónico registrado.",
                        data = null
                    };

                // 🔐 OTP seguro
                var code = RandomNumberGenerator
                    .GetInt32(0, 1_000_000)
                    .ToString("D6");

                _logger.LogInformation(
                    "OTP generado: '{Code}' | Length: {Length}",
                    code,
                    code.Length
                );

                // 🔐 Hash consistente (user + code)
                var hash = HashHelper.Hash(auth.AuthUserId, code);

                // 📦 Snapshot del contexto de autenticación
                var authPayloadJson = JsonSerializer.Serialize(auth);

                var challenge = new AuthSecondFactorChallengeDA
                {
                    ChallengeId = Guid.NewGuid(),
                    AuthUserId = auth.AuthUserId,
                    Provider = "EMAIL",
                    CodeHash = hash,
                    AuthPayloadJson = authPayloadJson,
                    ExpiresAtUtc = DateTime.UtcNow.AddMinutes(TiempoExpiracionMinutos),
                    Consumed = false,
                    Attempts = 0,
                    CreatedAtUtc = DateTime.UtcNow
                };

                var ins = await _repo.InsertAsync(challenge, defaultAlias);
                if (!ins.Success)
                    throw new Exception(ins.Message);

                await _emailSender.SendAsync(
                    auth.Usuario.email!,
                    "Código de verificación",
                    $"Tu código de verificación es: {code}\nVence en {TiempoExpiracionMinutos} minutos."
                );

                return new AppResponses<SegundoFactorResultado?>
                {
                    success = true,
                    message = "Código enviado correctamente.",
                    data = new SegundoFactorResultado
                    {
                        RequiereSegundoFactor = true,
                        ChallengeId = challenge.ChallengeId.ToString(),
                        Proveedor = SecondFactorProviderType.EMAIL,
                        DestinoEnmascarado = MaskEmail(auth.Usuario.email!),
                        TiempoExpira = TiempoExpiracionMinutos
                    }
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al generar token de segundo factor | userId={UserId} | empresa={Empresa} | modulo={Modulo}",
                    auth?.Usuario?.usuarioId,
                    auth?.IdEmpresa,
                    auth?.IdModulo
                );

                return new AppResponses<SegundoFactorResultado?>
                {
                    success = false,
                    message = "Ocurrió un error al generar el código de verificación.",
                    data = null,
                    errors = new[]
                    {
                new AppError
                {
                    Type = "System",
                    Field = "SecondFactor",
                    Message = ex.Message
                }
            }
                };
            }
        }

       
        private static string MaskEmail(string email)
        {
            var at = email.IndexOf('@');
            if (at <= 1) return "***";
            return $"{email[0]}****{email.Substring(at)}";
        }
    }
}

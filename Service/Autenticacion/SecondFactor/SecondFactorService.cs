using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Auntetnicacion;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Autenticacion;
using MiApp.Services.Service.Account;
using MiApp.Services.Service.Autenticacion.Providers;
using MiApp.Services.Service.SessionHelper;
using System.Security.Claims;
using System.Text.Json;

namespace MiApp.Services.Service.Autenticacion.SecondFactor
{
    public interface ISecondFactorService
    {
        Task<SegundoFactorResultado?> EvaluarToken(
            UserAuthContext auth,
            string defaultAlias);
        Task<AppResponses<object>> ValidaTokenSegundoFactorL(
    Guid challengeId,
    string code,
    string defaultAlias);
    }
    public class SecondFactorService : ISecondFactorService
    {
        private const int MAX_ATTEMPTS = 5;
        private readonly IGestorModuloR _GestorModuloR;
        private readonly IEnumerable<ISecondFactorProvider> _providers;
        private readonly ISecondFactorChallengeRepository _challengeRepository;
        private readonly ITokenIssuer _tokenIssuer;
        private readonly IInicioSesionL _inicioSesion;
        public SecondFactorService(
            IEnumerable<ISecondFactorProvider> providers,
            ISecondFactorChallengeRepository challengeRepository,
            ITokenIssuer tokenIssuer,
            IInicioSesionL inicioSesion,
            IGestorModuloR gestorModuloR)
        {
            _providers = providers;
            _challengeRepository = challengeRepository;
            _tokenIssuer = tokenIssuer;
            _inicioSesion = inicioSesion;
            _GestorModuloR = gestorModuloR;
        }

        public async Task<SegundoFactorResultado?> EvaluarToken(
            UserAuthContext auth,
            string defaultAlias)
        {
            // Política actual: EMAIL
            var provider = _providers.First(p => p.Type == SecondFactorProviderType.EMAIL);
            var Result = await provider.CreateTokenSegundoFactorAutenticacion(auth, auth.Modulo.SegundoFactorTiempoExpira, defaultAlias);
            return Result.data;
        }
        public async Task<AppResponses<object>> ValidaTokenSegundoFactorL(Guid challengeId,
                                                                          string code,
                                                                          string defaultAlias)
        {
            // ===========================
            // 🧩 Validaciones de entrada
            // ===========================
            var errores = new List<AppError>();
            if (challengeId == Guid.Empty)
            {
                errores.Add(new AppError
                {
                    Type = "Validation",
                    Field = "ChallengeId",
                    Message = "ChallengeId es obligatorio."
                });
            }
            if (string.IsNullOrWhiteSpace(code))
            {
                errores.Add(new AppError
                {
                    Type = "Validation",
                    Field = "Code",
                    Message = "Debe informar el código de verificación."
                });
            }
            if (errores.Count > 0)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Error de validación",
                    errors = errores.ToArray(),
                    data = null
                };
            }
            // ===========================
            // 🔐 Obtener challenge
            // ===========================
            var challengeResp = await _challengeRepository
                .GetByChallengeIdAsync(challengeId, defaultAlias);

            if (!challengeResp.Success || challengeResp.Data == null)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Challenge inválido.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Business",
                    Field = "ChallengeId",
                    Message = "El código de verificación no existe o ya no es válido."
                }
            },
                    data = null
                };
            }
            var challenge = challengeResp.Data;
            // ===========================
            // 🔐 Validaciones de estado
            // ===========================
            if (challenge.Consumed)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Código ya utilizado.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Business",
                    Field = "Code",
                    Message = "Este código ya fue utilizado."
                }
            },
                    data = null
                };
            }

            if (challenge.ExpiresAtUtc < DateTime.UtcNow)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Código expirado.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Business",
                    Field = "Code",
                    Message = "El código de verificación ha expirado."
                }
            },
                    data = null
                };
            }

            if (challenge.Attempts >= MAX_ATTEMPTS)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Máximo de intentos superado.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Security",
                    Field = "Code",
                    Message = "Se superó el número máximo de intentos."
                }
            },
                    data = null
                };
            }

            // ===========================
            // 🔐 Validar código
            // ===========================
            var expectedHash = HashHelper.Hash(challenge.AuthUserId, code);
            if (!string.Equals(expectedHash, challenge.CodeHash, StringComparison.Ordinal))
            {
                await _challengeRepository.IncrementAttemptsAsync(
                    challenge.ChallengeId,
                    defaultAlias
                );

                return new AppResponses<object>
                {
                    success = false,
                    message = "Código incorrecto.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Business",
                    Field = "Code",
                    Message = "El código ingresado no es correcto."
                }
            },
                    data = null
                };
            }

            // ===========================
            // 🔐 Consumir challenge
            // ===========================
            await _challengeRepository.ConsumeAsync(
                challenge.ChallengeId,
                defaultAlias
            );

            // ===========================
            // 🔐 Recuperar payload
            // ===========================
            if (string.IsNullOrWhiteSpace(challenge.AuthPayloadJson))
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Payload no disponible.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "System",
                    Field = "AuthPayload",
                    Message = "No fue posible recuperar la información de autenticación."
                }
            },
                    data = null
                };
            }

            var payload = JsonSerializer.Deserialize<SecondFactorAuthPayload>(
                challenge.AuthPayloadJson
            );

            if (payload == null)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Payload inválido.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "System",
                    Field = "AuthPayload",
                    Message = "La información de autenticación es inválida."
                }
            },
                    data = null
                };
            }
            // ===========================
            // 🔑 Solicita db conexion wf
            // ===========================
            var desfaultAliasWf = "";
            if (payload.Modulo.TIPO_MODULO == "GESTOR DOCUMENTAL")
            {
                var resultModDefault = await _GestorModuloR
                              .SolicitaEstructuraModuloDefaultWorkflowGestor(payload.Modulo.ID_MODULO);

                // Validar que todo venga correcto
                if (resultModDefault == null ||
                    !resultModDefault.Success ||
                    resultModDefault.Data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = resultModDefault?.Message
                                  ?? "No se recibió respuesta válida del repositorio.",
                        errors = new[] {
                            new AppError
                            {
                                 Field = "System",
                                 Message=resultModDefault?.Message?? "No se recibió respuesta válida del repositorio.",
                                 Type = "System",

                            }
                        },
                        data = null
                    };
                }
                else {
                    desfaultAliasWf = resultModDefault.Data.defaultDbAlias;
                }
            }
            // ===========================
            // 🔑 Inicio de sesión exitoso
            // ===========================
            var RestInicioSesion = await _inicioSesion.InicioSesion(
                payload.Modulo.ID_MODULO,
                payload.Usuario.usuarioId
            );
            if (!RestInicioSesion.success)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = RestInicioSesion.message ?? "No se pudo registrar el inicio de sesión.",
                    errors = new[]
                            {
                            new AppError
                            {
                                Type = "Business",
                                Message = RestInicioSesion.message ?? "No se pudo registrar el inicio de sesión.",
                                Field = "InicioSesion"
                            }
                        },
                    data = null
                };
            }

            // ===========================
            // 🔑 Emitir token final  defaultAlias
            // ===========================
            payload.Usuario.defaulaliaswf = desfaultAliasWf;
            payload.Usuario.permisos = (List<string>)RestInicioSesion.data;
            payload.Usuario.claims = payload.Usuario.permisos
              .Select(p => new ClaimDTOs { nombre = "perm", valor = p })
              .ToList();
            var (token, exp) = await _tokenIssuer.IssueAsync(
                payload.IdEmpresa,
                payload.Modulo,
                payload.Usuario
            );
            return new AppResponses<object>
            {
                success = true,
                message = "YES",
                data = new RespuestaAutenticacionDTO
                {
                    token = token,
                    expiracion = exp,
                    usuario = payload.Usuario
                },
                errors = Array.Empty<object>()
            };
        }

    }
}

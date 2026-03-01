using AutoMapper;
using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Password;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Auntetnicacion;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Autenticacion;
using MiApp.Repository.Repositorio.Autenticacion.Recovery;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Account;
using MiApp.Services.Service.Autenticacion.Providers;
using MiApp.Services.Service.Autenticacion.SecondFactor;
using MiApp.Services.Service.Crypto;
using MiApp.Services.Service.Seguridad.PasswordPolice;
using MiApp.Services.Service.Usuario;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
namespace MiApp.Services.Service.Autenticacion.Recovery
{
   
    public interface IAuthOrchestrator
    {
        Task<AppResponses<object>> RecoveryStart(RecuperarPasswordRequestDTO dto);
        Task<AppResponses<object>> RecoveryPaswVerifyOtp(OptRecoveryPaswReguestDTO req);
        Task<AppResponses<object>> RecoveryResetPassword(PaswordResetDTO dto);
    }

    public class AuthOrchestrator : IAuthOrchestrator
    {
        private readonly ILogger<AuthOrchestrator> _logger;
        private readonly IGestorModuloR _gestorModuloR;
        private readonly IInicioSesionL _inicioSesion; // o repos existente
        private readonly ISecondFactorProvider _secondFactorProvider;
        private readonly ITokenService _tokenService;
        private readonly ISecondFactorChallengeRepository _challengeRepository;
        private readonly IMapper mapper;
        private readonly ISecondFactorService secondFactorService;
        private readonly IRecoverTokenConsumedRepository _recoverTokenConsumedRepository;
        private readonly IPasswordPolicyValidator _iPasswordPolicyValidator;
        private readonly ICryptoHelper _encryptHelper;
        private readonly IRemitenteInternoPasswordService _iRemitenteInternoPasswordService;
        private readonly IPasswordWorkflowService _passwordWorkflowService;
       private readonly IRemitDestInternoR _iRemitDestInternoR;
        private readonly IUsuarioWorkflowR _usuarioWorkflowR;
        public AuthOrchestrator(ISecondFactorChallengeRepository challengeRepository,

            IMapper mapper, ILogger<AuthOrchestrator> logger,
            IGestorModuloR gestorModuloR, IInicioSesionL inicioSesion,
            ISecondFactorProvider secondFactorProvider, ITokenService tokenService,
            ISecondFactorService secondFactorService, IRecoverTokenConsumedRepository recoverTokenConsumedRepository, IPasswordPolicyValidator iPasswordPolicyValidator, ICryptoHelper encryptHelper, IRemitenteInternoPasswordService iRemitenteInternoPasswordService, IPasswordWorkflowService passwordWorkflowService, IUsuarioWorkflowR usuarioWorkflowR, IRemitDestInternoR iRemitDestInternoR)
        {
            _challengeRepository = challengeRepository;
            this.mapper = mapper;
            _logger = logger;
            _gestorModuloR = gestorModuloR;
            _inicioSesion = inicioSesion;
            _secondFactorProvider = secondFactorProvider;
            _tokenService = tokenService;
            this.secondFactorService = secondFactorService;
            _recoverTokenConsumedRepository = recoverTokenConsumedRepository;
            _iPasswordPolicyValidator = iPasswordPolicyValidator;
            _encryptHelper = encryptHelper;
            _iRemitenteInternoPasswordService = iRemitenteInternoPasswordService;
            _passwordWorkflowService = passwordWorkflowService;

            _usuarioWorkflowR = usuarioWorkflowR;
            _iRemitDestInternoR = iRemitDestInternoR;
        }

        // Rate limit abstraction (puede ser middleware/servicio)
        //private readonly IRateLimitService _rateLimit;

        public async Task<AppResponses<object>> RecoveryStart(RecuperarPasswordRequestDTO dto)
        {
            try
            {
                // 1) Validar entrada mínima (SIN exigir Password)
                var errores = new List<ValidationError>();

                if (dto.IdEmpresa == 0)
                    errores.Add(ValidationHelper.CreateError("IdEmpresa", "Debe seleccionar una empresa", "Required", dto.IdEmpresa));
                if (dto.IdModule == 0)
                    errores.Add(ValidationHelper.CreateError("IdModulo", "Debe seleccionar el módulo", "Required", dto.IdModule));
                if (string.IsNullOrWhiteSpace(dto.User))
                    errores.Add(ValidationHelper.CreateError("User", "Debe informar el usuario", "Required", dto.User));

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

                // 2) Rate limit (IP + identidad lógica)
                //var ip = "ip"; // extrae de HttpContext si lo tienes aquí
                //var key = $"{dto.IdEmpresa}:{dto.IdModulo}:{dto.User?.Trim().ToUpperInvariant()}";
                //if (!_rateLimit.Allow("recovery_start_ip", ip, 5, TimeSpan.FromMinutes(10)) ||
                //    !_rateLimit.Allow("recovery_start_key", key, 3, TimeSpan.FromMinutes(15)))
                //{
                //    _logger.LogWarning("RecoveryStart rate-limited. key={Key}", key);
                //
                //    // Respuesta NEUTRAL (anti enumeración)
                //    return new AppResponses<object>
                //    {
                //        success = true,
                //        message = "YES",
                //        data = null,
                //        errors = Array.Empty<object>()
                //    };
                //}

                // 3) Validar módulo (reusa tu lógica)
                var moduloResp = await _gestorModuloR.SolicitaEstructuraModulo(dto.IdModule);
                if (!moduloResp.Success || moduloResp.Data == null)
                {
                    // En recovery también puedes mantener neutral (recomendado)
                    //_logger.LogWarning("RecoveryStart modulo inválido idModulo={IdModulo}", dto.IdModulo);

                    return new AppResponses<object>
                    {
                        success = false,
                        message = moduloResp.Message,
                        data = null,
                        errors = new[] {
                            new AppError
                            {
                                Type = "Business",
                                Field = "IdModulo",
                                Message = moduloResp.Message
                            }
                        }
                    };
                }

                var modulo = moduloResp.Data;
                if (modulo.ESTADO_MODULO != 1)
                {

                    return new AppResponses<object>
                    {
                        success = false,
                        message = "YES",
                        data = null,
                        errors = new[] {
                            new AppError
                            {
                                Type = "Business",
                                Field = "IdModulo",
                                Message = "Módulo no disponible."
                            } }
                    };
                }
                if (modulo.EMPRESA_GESTION_DOCUMENTAL_ID_EMPRESA != dto.IdEmpresa)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "La empresa no correspode a ninguna identiifcación en la base de datos.(" + dto.IdEmpresa + ")",
                        data = null,
                        errors = new[] {
                            new AppError
                            {
                                Type = "Business",
                                Field = "IdEmpresa",
                                Message = "La empresa no correspode a ninguna identiifcación en la base de datos.(" + dto.IdEmpresa + ")"
                            } }
                    };
                }
                // 4) Buscar usuario SIN password (reusa tu capa existente; si no existe método, usa uno ya disponible)
                var userResp = await _inicioSesion.ValidaLogin(dto.IdEmpresa, dto.IdModule, dto.User);
                if (!userResp.Success || userResp.Data == null)
                {
                    //_logger.LogInformation(
                    //    "RecoveryStart user not found (neutral). emp={Emp} mod={Mod} user={User}",
                    //    dto.IdEmpresa,
                    //    dto.IdModulo,
                    //    dto.User
                    //);

                    return new AppResponses<object>
                    {
                        success = false,
                        message = userResp.Message,
                        data = null,
                        errors = new[] {
                            new AppError
                            {
                                Type = "Business",
                                Field = "User",
                                Message = userResp.Message
                            }
                        }
                    };
                }

                var usuario = mapper.Map<UsuarioAutenticadoDTO>(userResp.Data);

                // 5) Generar challenge OTP usando SecondFactorProvider existente
                var authContext = new UserAuthContext
                {
                    AuthUserId = $"{dto.IdEmpresa}:{dto.IdModule}:{usuario.usuarioId}",
                    IdEmpresa = dto.IdEmpresa,
                    IdModulo = dto.IdModule,
                    Modulo = modulo,
                    Usuario = usuario,
                    // Si tu contexto permite, agrega una marca interna (sin DTO):
                    Purpose = "RECOVERY" // si no existe, irá en el payload JSON del challenge (ver abajo)
                };

                var secondFactorResult = await _secondFactorProvider
                    .CreateTokenSegundoFactorAutenticacion(
                        authContext,
                        modulo.SegundoFactorTiempoExpira,
                        ""
                    );

                // Respuesta neutral: si no email, retorna null
                //_logger.LogInformation(
                //    "RecoveryStart completed (neutral). challenge={(Challenge)}",
                //    secondFactorResult?.ChallengeId
                //);
                if (!secondFactorResult.success || secondFactorResult.data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = secondFactorResult.message,
                        data = null,
                        errors = new[] {
                            new AppError
                            {
                                Type = "Business",
                                Field = "SecondFactor",
                                Message = secondFactorResult.message
                             }
                        }
                    };
                }

                return new AppResponses<object>
                {
                    success = true,
                    message = "YES",
                    data = new[] { 
                        new RecuperarPasswordResponseDTO {
                            challengeId = secondFactorResult.data.ChallengeId,
                             idModule= dto.IdModule,
                             userId= usuario.usuarioId,
                             destinoEnmascarado = secondFactorResult.data.DestinoEnmascarado,
                             tiempoExpira= modulo.SegundoFactorTiempoExpira
                            // Puedes agregar más info si es necesario
                        }
                    }, // o null
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                // ⚠️ IMPORTANTE:
                // En Recovery SIEMPRE respuesta neutral (anti-enumeración)
                _logger.LogError(
                    ex,
                    "RecoveryStart unexpected error. emp={Emp} mod={Mod} user={User}",
                    dto?.IdEmpresa,
                    dto?.IdModule,
                    dto?.User
                );

                return new AppResponses<object>
                {
                    success = true,
                    message = "YES",
                    data = null,
                    errors = Array.Empty<object>()
                };
            }
        }


        public async Task<AppResponses<object>> RecoveryPaswVerifyOtp(OptRecoveryPaswReguestDTO req)
        {
            // Validaciones básicas
            var errores = new List<AppError>();
            if (string.IsNullOrWhiteSpace(req.Code))
                errores.Add(new AppError { Type = "Validation", Field = "Codigo", Message = "Debe informar el código." });
  
            if (errores.Count > 0)
            {
                return new AppResponses<object> { success = false,
                    message = "Error de validación", 
                    errors = new[]{ new AppError{
                        Type = "Validation",
                        Field = "Codigo",
                        Message = "Debe informar el código."
                    } } ,
                    data = null };
            }

            // Reusa tu ValidaTokenSegundoFactorL pero exigiendo propósito RECOVERY en payload
            var validateResp = await secondFactorService.ValidaTokenSegundoFactorL(req.ChallengeId, req.Code, "");

            if (!validateResp.success || validateResp.data == null)
            {
                _logger.LogWarning("RecoveryPaswVerifyOtp failed. challenge={Challenge}", req.ChallengeId);
                return validateResp; // ya devuelve errores correctos
            }

            // En tu implementación actual, ValidaTokenSegundoFactorL emite token FINAL de acceso.
            // Para RECOVERY NO queremos eso. Dos opciones sin DTO nuevo:
            // A) Crear un método nuevo en provider: ValidateChallengeOnly(...) que NO emita token final
            // B) O detectar "Purpose=RECOVERY" en AuthPayloadJson y emitir Recovery token aquí.

            // ✅ Recomendado: leer el challenge payload y emitir Recovery token (scope limitado)
            var challenge = await _challengeRepository.GetByChallengeIdAsync(req.ChallengeId, "");
            if (!challenge.Success || challenge.Data == null)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Challenge inválido.",
                    errors = new[] { new AppError { Type = "Business", Field = "ChallengeId", Message = "El código no es válido." } },
                    data = null
                };
            }

            var payloadJson = challenge.Data.AuthPayloadJson;
            if (string.IsNullOrWhiteSpace(payloadJson))
                return new AppResponses<object> { success = false, message = "Payload no disponible.", errors = new[] { new AppError { Type = "System", Field = "AuthPayload", Message = "No fue posible recuperar la información." } }, data = null };

            using var doc = JsonDocument.Parse(payloadJson);
            var root = doc.RootElement;

            var purpose = root.TryGetProperty("Purpose", out var p) ? p.GetString() : null;
            if (!string.Equals(purpose, "RECOVERY", StringComparison.OrdinalIgnoreCase))
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Propósito inválido.",
                    errors = new[] { new AppError { Type = "Security", Field = "Purpose", Message = "Challenge no corresponde a recuperación." } },
                    data = null
                };
            }

            // Extrae lo mínimo necesario para token recovery (usuario/empresa/modulo)
            var idEmpresa = root.GetProperty("IdEmpresa").GetInt32();
            var idModulo = root.GetProperty("IdModulo").GetInt32();
            var usuario = JsonSerializer.Deserialize<UsuarioAutenticadoDTO>(root.GetProperty("Usuario").GetRawText())!;

            var (token, exp, jti) = _tokenService.CrearTokenRecovery(idEmpresa, idModulo, usuario.usuarioId, req.ChallengeId, 1);

            _logger.LogInformation("Recovery token issued. userId={UserId} challenge={Challenge}", usuario.usuarioId, req.ChallengeId);

            return new AppResponses<object>
            {
                success = true,
                message = "YES",
                data = new OptRecoveryPaswResponseDTO
                {
                    token = token,
                    expiracion = exp,
                    idModule = idModulo,
                    usuario = usuario
                },
                errors = Array.Empty<object>()
            };
        }

        public async Task<AppResponses<object>> RecoveryResetPassword(PaswordResetDTO dto)
        {
            try
            {
                // 1) Token requerido
                var token = dto.token?.Trim();
                if (string.IsNullOrWhiteSpace(token))
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="Authorization", Message="Token requerido." }
                },
                        data = null
                    };
                }

                // 2) Validar token
                var principal = _tokenService.ValidarToken(token);
                if (principal == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="Token", Message="Token inválido o expirado." }
                },
                        data = null
                    };
                }

                // 3) Propósito RECOVERY
                var pur = principal.FindFirst("pur")?.Value;
                if (!string.Equals(pur, "RECOVERY", StringComparison.Ordinal))
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="Purpose", Message="Token no corresponde a recuperación." }
                },
                        data = null
                    };
                }

                // 4) DTO userId válido
                if (dto.userId <= 0)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="User", Message="Identidad inválida en el DTO." }
                },
                        data = null
                    };
                }

                // 5) jti requerido
                var jti = principal.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
                if (string.IsNullOrWhiteSpace(jti))
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="Token", Message="Token sin identificador." }
                },
                        data = null
                    };
                }

                // (Recomendado) Validar que el token pertenezca al usuario (si claim existe)
                var uidClaim = principal.FindFirst("uid")?.Value;
                if (!string.IsNullOrWhiteSpace(uidClaim) && int.TryParse(uidClaim, out var uidFromToken))
                {
                    if (uidFromToken != dto.userId)
                    {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = "No autorizado",
                            errors = new[]
                            {
                        new AppError { Type="Security", Field="User", Message="Token no corresponde al usuario." }
                    },
                            data = null
                        };
                    }
                }

                // 5.1) Anti-replay: verificar jti no consumido
                var coreAlias = ""; // Core DB (tokens consumidos)
                var tokenConsumidoResponse =
                    await _recoverTokenConsumedRepository.SolicitaExistenteTokenConsumido(jti, coreAlias);

                if (tokenConsumidoResponse.Success && tokenConsumidoResponse.Data != null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "No autorizado",
                        errors = new[]
                        {
                    new AppError { Type="Security", Field="Token", Message="Token ya utilizado." }
                },
                        data = null
                    };
                }

                // 6) Validar passwords
                var newPassword = dto.newPassword;
                var confirmPassword = dto.confirmNewPassword;

                var vErrors = new List<ValidationError>();

                if (string.IsNullOrWhiteSpace(newPassword))
                    vErrors.Add(ValidationHelper.CreateError("newPassword", "Debe informar la nueva contraseña.", "Required", ""));

                if (string.IsNullOrWhiteSpace(confirmPassword))
                    vErrors.Add(ValidationHelper.CreateError("confirmPassword", "Debe confirmar la nueva contraseña.", "Required", ""));

                if (!string.IsNullOrWhiteSpace(newPassword) && newPassword != confirmPassword)
                    vErrors.Add(ValidationHelper.CreateError("confirmPassword", "Las contraseñas no coinciden.", "Compare", ""));

                if (vErrors.Count > 0)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "Hay errores de validación en el formulario.",
                        errors = vErrors.ToArray(),
                        data = null
                    };
                }

                // 7) Resolver módulo → alias DB módulo
                var restModulo = await _gestorModuloR.SolicitaEstructuraModulo(dto.idModule);
                if (!restModulo.Success || restModulo.Data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = restModulo.Message,
                        errors = new[]
                        {
                    new AppError { Type="Business", Field="Module", Message=restModulo.Message ?? "Error consultando módulo." }
                },
                        data = null
                    };
                }

                var moduleAlias = restModulo.Data.defaultDbAlias;

                // 7.1) Política password (requisito)
                var policyErrors = _iPasswordPolicyValidator.Validate(newPassword!);
                if (policyErrors.Any())
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "Errores de validación",
                        errors = policyErrors.ToArray(),
                        data = null
                    };
                }
                AppResponses<object> changeResp;
                //7.1.1 Valida que la contraseña no sea igual que la anterior
                var tipoModulo = (restModulo.Data.TIPO_MODULO ?? "").Trim();
                if (tipoModulo.Equals("GESTOR DOCUMENTAL", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = await _iRemitDestInternoR.SolicitaEstructuraIdUsuarioGestion(dto.userId, moduleAlias);
                    if (!rest.success || rest.data == null)
                    {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = rest.message,
                            errors = new[]
                            {
                        new AppError { Type="Business", Field="User", Message=rest.message ?? "Usuario no encontrado." }
                    },
                            data = null
                        };
                    }
                    var paswEncript = rest.data.Pasw_Encript;
                    var   passwordDEncrypted = await _encryptHelper.DecryptOldAsync(paswEncript);
                    if (!passwordDEncrypted.Success) {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = passwordDEncrypted.Message,
                            errors = new[]
                           {
                        new AppError { Type="Business", Field="User", Message=passwordDEncrypted.Message ?? "Imposible desencriptar el pasw." }
                    },
                            data = null
                        };
                    }
                    if (passwordDEncrypted.Value == newPassword) { 
                        return new AppResponses<object>
                        {
                            success = false,
                            message = "La nueva contraseña no puede ser igual a la anterior.",
                            errors = new[]
                           {
                        new AppError { Type="Business", Field="User", Message="La nueva contraseña no puede ser igual a la anterior." }
                    },
                            data = null
                        };
                    }
                   
                }
                else if (tipoModulo.Equals("WORKFLOW DOCUMENTAL", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = await _usuarioWorkflowR.SolicitaEstructuraIdUsuarioWorkflowId(dto.userId, moduleAlias);
                    if (!rest.Success || rest.Data == null)
                    {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = rest.Message,
                            errors = new[]
                            {
                        new AppError { Type="Business", Field="User", Message=rest.Message ?? "Usuario no encontrado." }
                    },
                            data = null
                        };
                    }
                    var paswEncript = rest.Data.pasw_encript;
                    var passwordDEncrypted = await _encryptHelper.DecryptOldAsync(paswEncript);
                    if (!passwordDEncrypted.Success)
                    {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = passwordDEncrypted.Message,
                            errors = new[]
                           {
                        new AppError { Type="Business", Field="User", Message=passwordDEncrypted.Message ?? "Imposible desencriptar el pasw." }
                    },
                            data = null
                        };
                    }
                    if (passwordDEncrypted.Value == newPassword)
                    {
                        return new AppResponses<object>
                        {
                            success = false,
                            message = "La nueva contraseña no puede ser igual a la anterior.",
                            errors = new[]
                           {
                        new AppError { Type="Business", Field="User", Message="La nueva contraseña no puede ser igual a la anterior." }
                    },
                            data = null
                        };
                    }
                }
                // 7.2) Encriptar (si tu arquitectura decidió encriptar aquí)
                // ⚠️ Recomendación: esto debería vivir dentro del servicio del módulo, pero dejo tu decisión intacta.
                var encrypted = await _encryptHelper.EncryptOldAsync(newPassword!);
                if (!encrypted.Success || string.IsNullOrWhiteSpace(encrypted.Value))
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = encrypted.Message ?? "Imposible encriptar la contraseña.",
                        errors = new[]
                        {
                    new AppError { Type="Business", Field="Password", Message=encrypted.Message ?? "Imposible encriptar la contraseña." }
                },
                        data = null
                    };
                }

                var passwordEncrypted = encrypted.Value!;

                // 7.3) Ejecutar cambio por módulo SIN RETURN temprano
                if (tipoModulo.Equals("GESTOR DOCUMENTAL", StringComparison.OrdinalIgnoreCase))
                {
                    changeResp = await _iRemitenteInternoPasswordService
                        .CambiarPasswordRemitenteInterno(dto.userId, passwordEncrypted, moduleAlias);
                }
                else if (tipoModulo.Equals("WORKFLOW DOCUMENTAL", StringComparison.OrdinalIgnoreCase))
                {
                    changeResp = await _passwordWorkflowService
                        .CambiarPasswordWorkflow(dto.userId, passwordEncrypted, moduleAlias);
                }
                else
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "El módulo no está validado para cambiar password ",
                        errors = new[]
                        {
                    new AppError { Type="Business", Field="Module", Message="Módulo no soportado para cambio de contraseña" }
                },
                        data = null
                    };
                }

                if (!changeResp.success)
                {
                    // Importante: NO consumir token si el cambio falló
                    return changeResp;
                }

                // 8) Consumir token (jti) - ahora sí se ejecuta
                var registrarTokenResponse =
                    await _recoverTokenConsumedRepository.RegistraTokenCONSUMIDO(jti, "");

                if (!registrarTokenResponse.Success)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = registrarTokenResponse.Message ?? "Error registrando token consumido",
                        errors = new[]
                        {
                    new AppError
                    {
                        Type = "Persistence",
                        Field = "Token",
                        Message = registrarTokenResponse.ErrorMessage ?? "No fue posible registrar el token como consumido."
                    }
                },
                        data = null
                    };
                }

                //_logger.LogInformation("RecoveryResetPassword success | uid={UserId} | jti={Jti}", dto.userId, jti);

                return new AppResponses<object>
                {
                    success = true,
                    message = "YES",
                    data = null,
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                //_logger.LogError(ex, "Error inesperado en RecoveryResetPassword");
                return new AppResponses<object>
                {
                    success = false,
                    message = ex.Message ?? "Ocurrió un error inesperado al restablecer la contraseña.",
                    errors = new[]
                    {
                new AppError { Type="System", Field="Exception", Message=ex.Message ?? "Ocurrió un error inesperado al restablecer la contraseña." }
            },
                    data = null
                };
            }
        }


    }

}

using AutoMapper;
using Google.Protobuf;
using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Account;
using MiApp.Models.Models.Auntetnicacion;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Services.Service.Autenticacion;
using MiApp.Services.Service.Autenticacion.Providers;
using MiApp.Services.Service.Autenticacion.SecondFactor;

namespace MiApp.Services.Service.Account
{
    public interface IAutenticacionApplicationService
    {
        Task<AppResponses<object>> ValidarLogin(LoginRequestDTO dto);
    }

    public class AutenticacionApplicationService : IAutenticacionApplicationService
    {
        private readonly IGestorModuloR _gestorModuloR;
        private readonly IInicioSesionL _inicioSesion;
        private readonly ISecondFactorService _secondFactorService;
        private readonly ITokenService _tokenService;
        private readonly IMapper _mapper;
        private readonly ISecondFactorProvider SecondFactorProvider;
        
        public AutenticacionApplicationService(
            IGestorModuloR gestorModuloR,
            IInicioSesionL inicioSesion,
            ISecondFactorService secondFactorService,
            ITokenService tokenService,
            IMapper mapper,
            ISecondFactorProvider secondFactorProvider )
        {
            _gestorModuloR = gestorModuloR;
            _inicioSesion = inicioSesion;
            _secondFactorService = secondFactorService;
            _tokenService = tokenService;
            _mapper = mapper;
            SecondFactorProvider = secondFactorProvider;
        }
        public async Task<AppResponses<object>> ValidarLogin(LoginRequestDTO dto)
        {
            try
            {
                // ===========================
                // 🧩 Validaciones de entrada
                // ===========================
                var errores = new List<ValidationError>();

                if (dto.IdEmpresa == 0)
                    errores.Add(ValidationHelper.CreateError("IdEmpresa", "Debe seleccionar una empresa", "Required", dto.IdEmpresa));

                if (dto.IdModulo == 0)
                    errores.Add(ValidationHelper.CreateError("IdModulo", "Debe seleccionar el módulo", "Required", dto.IdModulo));

                if (string.IsNullOrWhiteSpace(dto.User))
                    errores.Add(ValidationHelper.CreateError("User", "Debe informar el usuario", "Required", dto.User));

                if (string.IsNullOrWhiteSpace(dto.Password))
                    errores.Add(ValidationHelper.CreateError("Password", "Debe informar la contraseña", "Required", dto.Password));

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
                // 🧩 Módulo
                // ===========================
                var moduloResp = await _gestorModuloR.SolicitaEstructuraModulo(dto.IdModulo);

                if (!moduloResp.Success || moduloResp.Data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "El módulo no existe o no se pudo obtener.",
                        errors = new[]
                                {
                            new AppError
                            {
                                Type = "Business",
                                Message = "El módulo no existe o no se pudo obtener.",
                                Field = "IdModulo"
                            }
                        },
                        data = null
                    };
                }

                var modulo = moduloResp.Data;

                if (modulo.EMPRESA_GESTION_DOCUMENTAL_ID_EMPRESA != dto.IdEmpresa)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "El módulo no pertenece a la empresa seleccionada.",
                        errors = new[]
                                {
                            new AppError
                            {
                                Type = "Business",
                                Message = "El módulo no pertenece a la empresa seleccionada.",
                                Field = "IdEmpresa"
                            }
                        },
                        data = null
                    };
                }

                if (modulo.ESTADO_MODULO != 1)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "El módulo se encuentra deshabilitado.",
                        errors = new[]
                                {
                            new AppError
                            {
                                Type = "Business",
                                Message = "El módulo se encuentra deshabilitado.",
                                Field = "IdModulo"
                            }
                        },
                        data = null
                    };
                }

                // ===========================
                // 🔐 Credenciales
                // ===========================
                var resultValidaUser = await _inicioSesion.ValidaUsuarioAplicacion(
                    dto.IdEmpresa,
                    dto.IdModulo,
                    dto.User,
                    dto.Password,
                    modulo
                );
                if (!resultValidaUser.Success || resultValidaUser.Data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = resultValidaUser.Message ?? "Usuario o contraseña incorrectos",
                        errors = new[]
                                {
                            new AppError
                            {
                                Type = "Business",
                                Message = resultValidaUser.Message ?? "Usuario o contraseña incorrectos",
                                Field = "User/Password"
                            }
                        },
                        data = null
                    };
                }

                var usuario = _mapper.Map<UsuarioAutenticadoDTO>(resultValidaUser.Data);

                // ===========================
                // 🔐 Segundo factor (opcional)
                // ===========================
                var authContext = new UserAuthContext
                {
                    AuthUserId = $"{dto.IdEmpresa}:{dto.IdModulo}:{usuario.usuarioId}",
                    IdEmpresa = dto.IdEmpresa,
                    IdModulo = dto.IdModulo,
                    Modulo = modulo,
                    Usuario = usuario
                };

                if (modulo.RequiereSegundoFactor == 1)
                {
                    var secondFactorResult = await SecondFactorProvider.CreateTokenSegundoFactorAutenticacion(authContext, modulo.SegundoFactorTiempoExpira, "");

                    if (secondFactorResult != null)
                    {
                        return new AppResponses<object>
                        {
                            success = true,
                            message = "SECOND_FACTOR_REQUIRED",
                            errors = Array.Empty<object>(),
                            data = secondFactorResult // ✅ SegundoFactorResultadoDTO
                        };
                    }
                }
                // ===========================
                // 🔑 Solicita db conexion wf
                // ===========================
                var desfaultAliasWf = "";
                if (modulo.TIPO_MODULO == "GESTOR DOCUMENTAL")
                {
                    var resultModDefault = await _gestorModuloR
                                  .SolicitaEstructuraModuloDefaultWorkflowGestor(modulo.ID_MODULO);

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
                    else
                    {
                        desfaultAliasWf = resultModDefault.Data.defaultDbAlias;
                    }
                }
                // ===========================
                // 🔑 Inicio de sesión exitoso
                // ===========================
                var RestInicioSesion = await _inicioSesion.InicioSesion(
                    dto.IdModulo,
                    usuario.usuarioId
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
                // 🔑 Token final
                // ===========================
                usuario.defaulaliaswf = desfaultAliasWf;
                usuario.permisos = (List<string>)RestInicioSesion.data;
                usuario.claims = usuario.permisos
                .Select(p => new ClaimDTOs { nombre = "perm", valor = p })
                .ToList();
                var (token, exp) = _tokenService.CrearToken(
                    dto.IdEmpresa,
                    modulo,
                    usuario
                );
               
                return new AppResponses<object>
                {
                    success = true,
                    message = "AUTH_SUCCESS",
                    data = new RespuestaAutenticacionDTO
                    {
                        token = token,
                        expiracion = exp,
                        usuario = usuario
                        

                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                // Manejo de excepción inesperada
                return new AppResponses<object>
                {
                    success = false,
                    message = "Ocurrió un error inesperado durante la validación de login.",
                    errors = new[]
                    {
                new AppError
                {
                    Type = "Exception",
                    Message = ex.Message,
                    Field = "General"
                }
            },
                    data = null
                };
            }
        }

        

    }
}

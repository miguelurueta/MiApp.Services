using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IEnviarRadicadoPendienteService
    {
        Task<AppResponses<EnviarRadicadoPendienteResponseDto>> EnviaPendiente(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            EnviarRadicadoPendienteRequestDto? request,
            string? requestId = null);
    }

    public sealed class EnviarRadicadoPendienteService : IEnviarRadicadoPendienteService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly IEnviarRadicadoPendienteRepository _enviarPendienteRepository;

        public EnviarRadicadoPendienteService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            IEnviarRadicadoPendienteRepository enviarPendienteRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _enviarPendienteRepository = enviarPendienteRepository;
        }

        /// <summary>Envía el activo propio a pendiente tras validar plantilla entrante, propietario y estado, preservando la identidad documental.</summary>
        /// <param name="idEstadoRadicado">Identidad persistida del estado activo que se intenta enviar.</param>
        /// <param name="idUsuarioGestion">Actor autenticado cuya relación determina el radicador autorizado.</param>
        /// <param name="defaultDbAlias">Alias DA de la sesión autenticada.</param>
        /// <param name="request">Motivo opcional recibido por el contrato vigente.</param>
        /// <param name="requestId">Correlación HTTP disponible; se genera si falta.</param>
        /// <returns>Transición 0 a 1 sobre exactamente una fila propia o rechazo compatible sin sustituir plantilla ni documento.</returns>
        public async Task<AppResponses<EnviarRadicadoPendienteResponseDto>> EnviaPendiente(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            EnviarRadicadoPendienteRequestDto? request,
            string? requestId = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            if (idEstadoRadicado <= 0)
            {
                return Validation("idEstadoRadicado", "IdEstadoRadicado requerido", requestId);
            }

            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido", requestId);
            }

            try
            {
                var idUsuarioRadicacion = await ResolveUsuarioRadicacion(idUsuarioGestion, defaultDbAlias, requestId);
                if (!idUsuarioRadicacion.success)
                {
                    return Failure(
                        FirstCode(idUsuarioRadicacion.errors, "RADICACION_ENVIAR_PENDIENTE_VALIDATION"),
                        "No fue posible resolver el usuario radicador relacionado.",
                        "No fue posible validar el usuario autenticado.",
                        requestId,
                        "usuarioGestion",
                        idUsuarioRadicacion.errors);
                }
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);
                if (!plantilla.success || plantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<EnviarRadicadoPendienteResponseDto>(
                        plantilla, requestId, "RADICACION_ENVIAR_PENDIENTE_VALIDATION",
                        "No fue posible resolver la plantilla default de radicacion.", campo: "plantilla", mensajeUsuario: "No fue posible validar la plantilla de radicacion.");
                }

                var registro = await _enviarPendienteRepository.SolicitaRegistro(idEstadoRadicado, defaultDbAlias);
                if (!registro.success || registro.data == null)
                {
                    return Failure(
                        FirstCode(registro.errors, "RADICACION_ENVIAR_PENDIENTE_NOT_FOUND"),
                        "Registro no encontrado",
                        "No se encontro el radicado solicitado.",
                        requestId,
                        "idEstadoRadicado",
                        registro.errors);
                }

                if (registro.data.IdUsuarioRadicador != idUsuarioRadicacion.data)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_FORBIDDEN",
                        "El radicado no pertenece al usuario radicador relacionado.",
                        "No tiene permisos para enviar este radicado a pendiente.",
                        requestId,
                        "idEstadoRadicado");
                }

                if (registro.data.IdPlantilla != plantilla.data.id_Plantilla)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_FORBIDDEN",
                        "El radicado no pertenece a la plantilla default de radicacion.",
                        "No tiene permisos para enviar este radicado a pendiente.",
                        requestId,
                        "idEstadoRadicado");
                }

                if (registro.data.Estado == 1)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_ALREADY_PENDING",
                        "El radicado ya se encuentra pendiente.",
                        "El radicado ya fue enviado a pendiente.",
                        requestId,
                        "estado");
                }

                if (registro.data.Estado != 0)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_INVALID_STATE",
                        "El radicado no esta en estado activo.",
                        "Solo se pueden enviar a pendiente radicados activos.",
                        requestId,
                        "estado");
                }

                var update = await _enviarPendienteRepository.EnviaPendiente(
                    idEstadoRadicado,
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion.data,
                    defaultDbAlias);
                if (!update.success)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_REPOSITORY_ERROR",
                        "No fue posible actualizar el estado del radicado.",
                        "No fue posible enviar el radicado a pendiente.",
                        requestId,
                        "idEstadoRadicado",
                        update.errors);
                }

                if (update.data != 1)
                {
                    return Failure(
                        "RADICACION_ENVIAR_PENDIENTE_CONCURRENCY",
                        "La transicion no afecto exactamente un registro.",
                        "El radicado cambio de estado antes de completar la operacion.",
                        requestId,
                        "idEstadoRadicado");
                }

                return Success(registro.data, requestId);
            }
            catch
            {
                return Failure(
                    "RADICACION_ENVIAR_PENDIENTE_UNEXPECTED",
                    "Error inesperado al enviar radicado a pendiente",
                    "No fue posible enviar el radicado a pendiente.",
                    requestId);
            }
        }

        private async Task<AppResponses<int>> ResolveUsuarioRadicacion(
            int idUsuarioGestion,
            string defaultDbAlias,
            string requestId)
        {
            var usuarioGestion = await _remitDestInternoRepository
                .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
            if (!usuarioGestion.success || usuarioGestion.data == null)
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = $"No fue posible resolver el usuario radicador relacionado. Code=RADICACION_ENVIAR_PENDIENTE_VALIDATION; requestId={requestId}",
                    data = 0,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Code = "RADICACION_ENVIAR_PENDIENTE_VALIDATION",
                            Message = "No fue posible resolver el usuario radicador relacionado.",
                            UserMessage = "No fue posible validar el usuario autenticado.",
                            Field = "usuarioGestion"
                        }
                    ],
                    meta = ErrorMeta(requestId)
                };
            }

            var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
            if (idUsuarioRadicacion <= 0)
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = $"El usuario radicador relacionado al usuario de gestion es null o 0. Code=RADICACION_ENVIAR_PENDIENTE_VALIDATION; requestId={requestId}",
                    data = 0,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Code = "RADICACION_ENVIAR_PENDIENTE_VALIDATION",
                            Message = "El usuario radicador relacionado al usuario de gestion es null o 0.",
                            UserMessage = "No fue posible validar el usuario autenticado.",
                            Field = "usuarioGestion.data.Relacion_Id_Usuario_Radicacion"
                        }
                    ],
                    meta = ErrorMeta(requestId)
                };
            }

            return new AppResponses<int>
            {
                success = true,
                message = "OK",
                data = idUsuarioRadicacion,
                errors = [],
                meta = SuccessMeta(requestId)
            };
        }

        private static AppResponses<EnviarRadicadoPendienteResponseDto> Success(
            EnviarRadicadoPendienteRegistroRow row,
            string requestId)
        {
            return new AppResponses<EnviarRadicadoPendienteResponseDto>
            {
                success = true,
                message = "OK",
                data = new EnviarRadicadoPendienteResponseDto
                {
                    IdEstadoRadicado = row.IdEstadoRadicado,
                    ConsecutivoRadicado = row.ConsecutivoRadicado,
                    EstadoAnterior = 0,
                    EstadoActual = 1,
                    TieneTramiteDocumentalActivoEstado0 = false,
                    DestinoPostRegistro = "resumen",
                    Mensaje = "Radicado enviado a pendiente correctamente."
                },
                errors = [],
                meta = SuccessMeta(requestId)
            };
        }

        private static AppResponses<EnviarRadicadoPendienteResponseDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure(
                "RADICACION_ENVIAR_PENDIENTE_VALIDATION",
                message,
                message,
                requestId,
                field);
        }

        private static AppResponses<EnviarRadicadoPendienteResponseDto> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            string? field = null,
            object[]? errors = null)
        {
            return new AppResponses<EnviarRadicadoPendienteResponseDto>
            {
                success = false,
                message = $"{Sanitize(message)}. Code={code}; requestId={requestId}",
                data = null!,
                errors = errors == null || errors.Length == 0
                    ?
                    [
                        new AppError
                        {
                            Type = "Error",
                            Code = code,
                            Message = Sanitize(message),
                            UserMessage = userMessage,
                            Field = field
                        }
                    ]
                    : NormalizeErrors(errors, code, userMessage),
                meta = ErrorMeta(requestId)
            };
        }

        private static object[] NormalizeErrors(object[] errors, string code, string userMessage)
        {
            return errors
                .Select(error => error is AppError appError
                    ? new AppError
                    {
                        Type = string.IsNullOrWhiteSpace(appError.Type) ? "Error" : appError.Type,
                        Code = string.IsNullOrWhiteSpace(appError.Code) ? code : appError.Code,
                        Message = Sanitize(appError.Message),
                        UserMessage = string.IsNullOrWhiteSpace(appError.UserMessage) ? userMessage : appError.UserMessage,
                        Field = appError.Field
                    }
                    : new AppError
                    {
                        Type = "Error",
                        Code = code,
                        Message = "Error sanitizado",
                        UserMessage = userMessage
                    })
                .Cast<object>()
                .ToArray();
        }

        private static string FirstCode(object[]? errors, string fallback)
        {
            return errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code))?.Code ?? fallback;
        }

        private static AppMeta SuccessMeta(string requestId) =>
            new()
            {
                Status = "ok",
                RequestId = requestId,
                ResponseVersion = "1.0"
            };

        private static AppMeta ErrorMeta(string requestId) =>
            new()
            {
                Status = "ERROR",
                RequestId = requestId,
                ResponseVersion = "1.0"
            };

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Error sanitizado";
            }

            var sanitized = value.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("password", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains(" at ", StringComparison.OrdinalIgnoreCase))
            {
                return "Error sanitizado";
            }

            return sanitized;
        }
    }
}

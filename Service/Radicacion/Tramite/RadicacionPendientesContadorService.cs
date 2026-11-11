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
    public interface IRadicacionPendientesContadorService
    {
        Task<AppResponses<RadicacionPendientesContadorDto>> SolicitaTotalPendientes(
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null);
    }

    public sealed class RadicacionPendientesContadorService : IRadicacionPendientesContadorService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly IRadicacionPendientesContadorRepository _contadorRepository;

        public RadicacionPendientesContadorService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            IRadicacionPendientesContadorRepository contadorRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _contadorRepository = contadorRepository;
        }

        /// <summary>Cuenta pendientes propios de la plantilla entrante validada sin cargar las filas del listado.</summary>
        /// <param name="idUsuarioGestion">Actor autenticado cuya relación resuelve el radicador autorizado.</param>
        /// <param name="defaultDbAlias">Alias DA de la sesión, que delimita configuración y estados.</param>
        /// <param name="requestId">Correlación HTTP disponible; se genera cuando está ausente.</param>
        /// <returns>Total propio, incluido cero legítimo, o fallo compatible con diagnóstico de selección cuando corresponde.</returns>
        public async Task<AppResponses<RadicacionPendientesContadorDto>> SolicitaTotalPendientes(
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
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
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Validation(
                        "usuarioGestion",
                        "No fue posible resolver el usuario radicador relacionado.",
                        requestId);
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation(
                        "usuarioGestion.data.Relacion_Id_Usuario_Radicacion",
                        "El usuario radicador relacionado al usuario de gestion es null o 0.",
                        requestId);
                }
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);
                if (!plantilla.success || plantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<RadicacionPendientesContadorDto>(
                        plantilla, requestId, "RADICACION_CONTADOR_VALIDATION",
                        "No fue posible resolver la plantilla default de radicacion.", campo: "plantilla");
                }

                var contador = await _contadorRepository.SolicitaTotalPendientes(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion,
                    defaultDbAlias);
                if (!contador.success)
                {
                    return Failure(
                        "RADICACION_CONTADOR_REPOSITORY_ERROR",
                        "Error al consultar contador de radicados pendientes",
                        "No fue posible consultar el contador de radicados pendientes.",
                        requestId,
                        contador.errors);
                }

                var total = contador.data < 0 ? 0 : contador.data;
                return Success(total, requestId);
            }
            catch
            {
                return Failure(
                    "RADICACION_CONTADOR_UNEXPECTED",
                    "Error inesperado al consultar contador de radicados pendientes",
                    "No fue posible consultar el contador de radicados pendientes.",
                    requestId);
            }
        }

        private static AppResponses<RadicacionPendientesContadorDto> Success(int totalPendientes, string requestId)
        {
            return new AppResponses<RadicacionPendientesContadorDto>
            {
                success = true,
                message = totalPendientes > 0 ? "YES" : "Sin pendientes",
                data = new RadicacionPendientesContadorDto
                {
                    TotalPendientes = totalPendientes
                },
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        private static AppResponses<RadicacionPendientesContadorDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure(
                "RADICACION_CONTADOR_VALIDATION",
                message,
                message,
                requestId,
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation",
                        Code = "RADICACION_CONTADOR_VALIDATION",
                        UserMessage = message
                    }
                ]);
        }

        private static AppResponses<RadicacionPendientesContadorDto> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            object[]? errors = null)
        {
            return new AppResponses<RadicacionPendientesContadorDto>
            {
                success = false,
                message = $"{message}. Code={code}; requestId={requestId}",
                data = null!,
                errors = errors == null || errors.Length == 0
                    ?
                    [
                        new AppError
                        {
                            Type = "Error",
                            Code = code,
                            Message = message,
                            UserMessage = userMessage
                        }
                    ]
                    : NormalizeErrors(errors, code, userMessage),
                meta = new AppMeta
                {
                    Status = "ERROR",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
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

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Error sanitizado";
            }

            var sanitized = value.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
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

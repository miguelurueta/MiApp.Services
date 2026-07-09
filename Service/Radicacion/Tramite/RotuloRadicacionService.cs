using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRotuloRadicacionService
    {
        Task<AppResponses<RotuloRadicacionPdfResultDto>> GeneraPdf(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null);

        Task<AppResponses<RotuloRadicacionPdfResultDto>> GeneraPdfPorConsecutivo(
            string consecutivoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null);
    }

    public sealed class RotuloRadicacionService : IRotuloRadicacionService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly IRotuloRadicacionRepository _rotuloRepository;
        private readonly IRotuloRadicacionPdfGenerator _pdfGenerator;

        public RotuloRadicacionService(
            IRemitDestInternoR remitDestInternoRepository,
            IRotuloRadicacionRepository rotuloRepository,
            IRotuloRadicacionPdfGenerator pdfGenerator)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _rotuloRepository = rotuloRepository;
            _pdfGenerator = pdfGenerator;
        }

        public async Task<AppResponses<RotuloRadicacionPdfResultDto>> GeneraPdf(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            if (idEstadoRadicado <= 0)
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "IdEstadoRadicado requerido",
                    "El identificador del radicado es obligatorio.",
                    requestId,
                    "idEstadoRadicado");
            }

            if (idUsuarioGestion <= 0)
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "IdUsuarioGestion requerido",
                    "No fue posible identificar el usuario autenticado.",
                    requestId,
                    "idUsuarioGestion");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "DefaultDbAlias requerido",
                    "No fue posible identificar la base de datos.",
                    requestId,
                    "defaultDbAlias");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
                if (!usuarioGestion.success || usuarioGestion.data == null || usuarioGestion.data.Relacion_Id_Usuario_Radicacion <= 0)
                {
                    return Failure(
                        "RADICACION_ROTULO_USER_CONTEXT",
                        "No fue posible resolver el usuario radicador relacionado.",
                        "No fue posible identificar el usuario de radicacion relacionado.",
                        requestId,
                        "usuarioGestion");
                }

                var data = await _rotuloRepository.SolicitaDatosRotulo(
                    idEstadoRadicado,
                    usuarioGestion.data.Relacion_Id_Usuario_Radicacion,
                    defaultDbAlias);
                return GeneraRespuestaPdf(data, requestId, "idEstadoRadicado");
            }
            catch
            {
                return Failure(
                    "RADICACION_ROTULO_UNEXPECTED",
                    "Error inesperado al generar rotulo de radicacion",
                    "No fue posible generar el rotulo del radicado seleccionado.",
                    requestId,
                    "rotulo",
                    type: "Exception");
            }
        }

        public async Task<AppResponses<RotuloRadicacionPdfResultDto>> GeneraPdfPorConsecutivo(
            string consecutivoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            if (string.IsNullOrWhiteSpace(consecutivoRadicado))
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "Consecutivo radicado requerido",
                    "El numero de radicado es obligatorio.",
                    requestId,
                    "consecutivoRadicado");
            }

            if (idUsuarioGestion <= 0)
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "IdUsuarioGestion requerido",
                    "No fue posible identificar el usuario autenticado.",
                    requestId,
                    "idUsuarioGestion");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Failure(
                    "RADICACION_ROTULO_VALIDATION",
                    "DefaultDbAlias requerido",
                    "No fue posible identificar la base de datos.",
                    requestId,
                    "defaultDbAlias");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
                if (!usuarioGestion.success || usuarioGestion.data == null || usuarioGestion.data.Relacion_Id_Usuario_Radicacion <= 0)
                {
                    return Failure(
                        "RADICACION_ROTULO_USER_CONTEXT",
                        "No fue posible resolver el usuario radicador relacionado.",
                        "No fue posible identificar el usuario de radicacion relacionado.",
                        requestId,
                        "usuarioGestion");
                }

                var data = await _rotuloRepository.SolicitaDatosRotuloPorConsecutivo(
                    consecutivoRadicado.Trim(),
                    usuarioGestion.data.Relacion_Id_Usuario_Radicacion,
                    defaultDbAlias);

                return GeneraRespuestaPdf(data, requestId, "consecutivoRadicado");
            }
            catch
            {
                return Failure(
                    "RADICACION_ROTULO_UNEXPECTED",
                    "Error inesperado al generar rotulo de radicacion",
                    "No fue posible generar el rotulo del radicado seleccionado.",
                    requestId,
                    "rotulo",
                    type: "Exception");
            }
        }

        private AppResponses<RotuloRadicacionPdfResultDto> GeneraRespuestaPdf(
            AppResponses<MiApp.Models.Models.Radicacion.Tramite.RotuloRadicacionData> data,
            string requestId,
            string errorField)
        {
            if (!data.success || data.data == null)
            {
                return Failure(
                    ResolveCode(data.errors, "RADICACION_ROTULO_DATA_ERROR"),
                    "No fue posible resolver los datos del rotulo.",
                    ResolveUserMessage(data.errors, "No fue posible resolver los datos del rotulo para el radicado seleccionado."),
                    requestId,
                    errorField,
                    data.errors);
            }

            var pdfBytes = _pdfGenerator.Generate(data.data);
            if (pdfBytes.Length < 4 || pdfBytes[0] != '%' || pdfBytes[1] != 'P' || pdfBytes[2] != 'D' || pdfBytes[3] != 'F')
            {
                return Failure(
                    "RADICACION_ROTULO_PDF_INVALID",
                    "PDF generado invalido",
                    "No fue posible generar un PDF valido para el rotulo.",
                    requestId,
                    "pdf");
            }

            var fileName = BuildFileName(data.data.ConsecutivoRadicado);
            return new AppResponses<RotuloRadicacionPdfResultDto>
            {
                success = true,
                message = "OK",
                data = new RotuloRadicacionPdfResultDto
                {
                    PdfBytes = pdfBytes,
                    ContentType = "application/pdf",
                    FileName = fileName,
                    ConsecutivoRadicado = data.data.ConsecutivoRadicado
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

        private static string BuildFileName(string consecutivoRadicado)
        {
            var safe = new string((consecutivoRadicado ?? string.Empty)
                .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-')
                .ToArray())
                .Trim('-');

            return string.IsNullOrWhiteSpace(safe)
                ? "rotulo-radicacion.pdf"
                : $"rotulo-{safe}.pdf";
        }

        private static string ResolveCode(object[]? errors, string fallback)
        {
            var appError = errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code));
            return appError?.Code ?? fallback;
        }

        private static string ResolveUserMessage(object[]? errors, string fallback)
        {
            var appError = errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.UserMessage));
            return appError?.UserMessage ?? fallback;
        }

        private static AppResponses<RotuloRadicacionPdfResultDto> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            string? field = null,
            object[]? sourceErrors = null,
            string type = "Validation")
        {
            return new AppResponses<RotuloRadicacionPdfResultDto>
            {
                success = false,
                message = $"{message}. Code={code}; requestId={requestId}",
                data = null!,
                errors =
                [
                    new AppError
                    {
                        Type = type,
                        Code = code,
                        Field = field,
                        Message = "Error sanitizado",
                        UserMessage = userMessage
                    }
                ],
                meta = new AppMeta
                {
                    Status = "ERROR",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };
        }
    }
}

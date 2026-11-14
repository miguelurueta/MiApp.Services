using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Query;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Detalle
{
    public sealed class ConsultaPreviaRadicadoDetalleService : IConsultaPreviaRadicadoDetalleService
    {
        private static readonly Regex SafeColumnRegex = new(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled);

        private static readonly IReadOnlyDictionary<string, string> FixedColumns =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["radicado"] = "r.Consecutivo_Rad",
                ["codigoBarras"] = "r.Consecutivo_CodBarra",
                ["fechaRadicacion"] = "r.Fecha_Radicado",
                ["remitente"] = "r.Remitente_Cor",
                ["destinatario"] = "r.Destinatario_Cor",
                ["cargoDestinatario"] = "r.CARGO_DESTINATARIO",
                ["areaDestinatario"] = "r.Area_remit_dest_interno",
                ["asunto"] = "r.Asunto",
                ["expedienteRelacionado"] = "r.Expediente",
                ["descripcionTramite"] = "r.Descripcion_Documento",
                ["idRadicado"] = "r.id_Radicado",
                ["idPlantilla"] = "r.System_Plantilla_Radicado_id_Plantilla",
                ["tipo"] = "r.TipoRadicado"
            };

        private static readonly string[] Destacados =
        [
            "radicado",
            "fechaRadicacion",
            "remitente",
            "destinatario",
            "asunto",
            "expedienteRelacionado"
        ];

        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoRepository _repository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly ILogger<ConsultaPreviaRadicadoDetalleService>? _logger;
        private readonly IResolucionDocumentoRadicacionService? _resolucion;

        /// <summary>Compone detalle histórico con resolución de identidad, estructura y errores seguros.</summary>
        /// <param name="estructuraService">Metadata de campos visibles del detalle.</param>
        /// <param name="repository">Proyección de la identidad documental ya acreditada.</param>
        /// <param name="errorFactory">Catálogo existente y diagnóstico controlado.</param>
        /// <param name="logger">Destino de eventos correlacionados sin causa cruda.</param>
        /// <param name="resolucion">Capacidad compartida que contrasta índice, configuración y documento.</param>
        public ConsultaPreviaRadicadoDetalleService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            ILogger<ConsultaPreviaRadicadoDetalleService>? logger = null,
            IResolucionDocumentoRadicacionService? resolucion = null)
        {
            _estructuraService = estructuraService;
            _repository = repository;
            _errorFactory = errorFactory;
            _logger = logger;
            _resolucion = resolucion;
        }

        /// <summary>Obtiene detalle de la identidad persistida sin depender de una consulta de listado previa.</summary>
        /// <param name="radicado">Consecutivo completo dentro del límite público de 60 caracteres.</param>
        /// <param name="idPlantilla">Plantilla explícita que debe concordar con la identidad obtenida.</param>
        /// <param name="tipo">Dirección entrante o saliente que debe concordar con la configuración.</param>
        /// <param name="defaultDbAlias">Alias autenticado del documento.</param>
        /// <param name="usuarioId">Actor positivo representable por el resolvedor.</param>
        /// <param name="requestId">Correlación HTTP que se normaliza antes de propagarla.</param>
        /// <param name="cancellationToken">Cancelación observable entre etapas de lectura.</param>
        /// <returns>Detalle PascalCase visible o error compatible; ausencia/identidad ajena no se confunden con fallo técnico.</returns>
        public async Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> GetDetalleAsync(
            string radicado, long idPlantilla, string tipo, string defaultDbAlias, long usuarioId,
            string requestId, CancellationToken cancellationToken)
        {
            requestId = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
            var normalizedRadicado = NormalizeRadicado(radicado);
            var normalizedTipo = NormalizeTipo(tipo);
            var validation = ValidarSolicitudDetalleConsultaPrevia(normalizedRadicado, idPlantilla, normalizedTipo, defaultDbAlias, usuarioId, requestId);
            if (validation is not null) return validation;
            var elapsed = Stopwatch.StartNew();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_resolucion is null) throw new InvalidOperationException("Falta la composición documental de Consulta Previa.");
                var diagnostico = new DatabaseOperationDiagnostics();
                var identidad = await _resolucion.ResolverIdentidadDocumentoRadicacionAsync(normalizedRadicado, defaultDbAlias,
                    (int)usuarioId, requestId, cancellationToken: cancellationToken, diagnostico: diagnostico);
                if (!identidad.success || identidad.data is null)
                {
                    var codigoInterno = identidad.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code;
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoDetalleDto>(
                        _errorFactory.ResolverCodigoFalloDocumentalConsultaPrevia("detalle", codigoInterno), "radicado", requestId,
                        "detalle", diagnostico.Failed ? new DatabaseOperationDiagnosticException(diagnostico) : null,
                        identidad.meta, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                }
                if (identidad.data.IdPlantilla != idPlantilla || identidad.data.Direccion !=
                    (normalizedTipo == "saliente" ? DireccionPlantillaRadicacion.Saliente : DireccionPlantillaRadicacion.Entrante))
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoDetalleDto>(
                        ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound, "radicado", requestId, "detalle",
                        logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
                var estructura = await _estructuraService.GetEstructuraAsync(idPlantilla, normalizedTipo, defaultDbAlias,
                    usuarioId, requestId, cancellationToken);
                if (!estructura.success) return PropagarFalloEstructuraConsultaPrevia(estructura, requestId, usuarioId, elapsed.ElapsedMilliseconds);
                var query = new ConsultaPreviaRadicadoDetalleQuery
                {
                    Radicado = normalizedRadicado, IdPlantilla = idPlantilla, Tipo = normalizedTipo,
                    IdentidadResuelta = identidad.data, AliasResuelto = defaultDbAlias,
                    CamposPermitidos = BuildAllowedFields(estructura.data.Campos)
                };
                var result = await _repository.GetDetalleRadicadoAsync(query, defaultDbAlias, requestId, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!result.Found) return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound, "radicado", requestId, "detalle", logger: _logger,
                    usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
                return Success(MapDetalleToDto(result, estructura.data.NombrePlantilla, requestId), requestId);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception causa)
            {
                var codigo = causa is DatabaseOperationDiagnosticException or InvalidOperationException
                    ? ConsultaPreviaRadicadoErrorCatalog.DetalleRepositoryError : ConsultaPreviaRadicadoErrorCatalog.DetalleUnexpected;
                return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoDetalleDto>(codigo, "repository", requestId,
                    "detalle", causa, logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Valida contrato público y rangos internos sin truncar el consecutivo.</summary>
        /// <param name="radicado">Consecutivo ya normalizado, máximo 60 caracteres.</param>
        /// <param name="idPlantilla">ID de plantilla positivo dentro de int.</param>
        /// <param name="tipo">Dirección normalizada de la solicitud.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido.</param>
        /// <param name="usuarioId">Actor positivo dentro de int.</param>
        /// <param name="requestId">Correlación normalizada del resultado de validación.</param>
        /// <returns>Nulo para entrada válida o error de validación del catálogo existente.</returns>
        private AppResponses<ConsultaPreviaRadicadoDetalleDto>? ValidarSolicitudDetalleConsultaPrevia(
            string radicado,
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (string.IsNullOrWhiteSpace(radicado) || radicado.Length > 60)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.DetalleRadicadoInvalido,
                    "radicado",
                    requestId);
            }

            if (idPlantilla is <= 0 or > int.MaxValue)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.DetalleIdPlantillaInvalido,
                    "idPlantilla",
                    requestId);
            }

            if (tipo is not ("entrante" or "saliente"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.DetalleTipoInvalido,
                    "tipo",
                    requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId is <= 0 or > int.MaxValue)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.DetalleClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        private static IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> BuildAllowedFields(
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos)
        {
            return campos
                .Select(MapCampoPermitido)
                .Where(c => !string.IsNullOrWhiteSpace(c.Columna))
                .GroupBy(c => c.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.Orden)
                .ToArray();
        }

        private static ConsultaPreviaRadicadoCampoPermitido MapCampoPermitido(ConsultaPreviaRadicadoCampoDto campo)
        {
            var column = FixedColumns.TryGetValue(campo.NombreCanonico, out var fixedColumn)
                ? fixedColumn
                : SafeColumnRegex.IsMatch(campo.NombreCampo ?? string.Empty)
                    ? $"r.{campo.NombreCampo.Trim()}"
                    : string.Empty;

            return new ConsultaPreviaRadicadoCampoPermitido
            {
                NombreCampo = campo.NombreCampo,
                NombreCanonico = campo.NombreCanonico,
                Columna = column,
                Etiqueta = campo.Etiqueta,
                TipoDato = campo.TipoDato,
                Orden = campo.Orden,
                Visible = campo.Visible,
                Consultable = campo.Visible,
                Sortable = false,
                Filterable = false,
                EsFijo = campo.EsFijo,
                Origen = campo.Origen
            };
        }

        private static ConsultaPreviaRadicadoDetalleDto MapDetalleToDto(
            ConsultaPreviaRadicadoDetalleResult result,
            string nombrePlantilla,
            string requestId)
        {
            return new ConsultaPreviaRadicadoDetalleDto
            {
                Radicado = result.Radicado,
                IdRadicado = result.IdRadicado,
                IdPlantilla = result.IdPlantilla,
                Tipo = result.Tipo,
                NombrePlantilla = string.IsNullOrWhiteSpace(nombrePlantilla) ? result.NombrePlantilla : nombrePlantilla,
                Campos = result.Campos
                    .Where(c => c.Visible)
                    .OrderBy(c => c.Orden)
                    .Select(c => new ConsultaPreviaRadicadoDetalleCampoDto
                    {
                        NombreCampo = c.NombreCampo,
                        NombreCanonico = c.NombreCanonico,
                        Etiqueta = c.Etiqueta,
                        Valor = c.Valor,
                        TipoDato = NormalizeTipoDato(c.TipoDato),
                        Orden = c.Orden,
                        Destacado = Destacados.Contains(c.NombreCanonico, StringComparer.OrdinalIgnoreCase),
                        Visible = true
                    })
                    .ToArray(),
                AccionesDisponibles = BuildAccionesDisponibles(result),
                RequestId = requestId
            };
        }

        private static ConsultaPreviaRadicadoAccionesDto BuildAccionesDisponibles(ConsultaPreviaRadicadoDetalleResult result)
        {
            return new ConsultaPreviaRadicadoAccionesDto
            {
                PuedeVerDocumentos = result.IdRadicado.GetValueOrDefault() > 0,
                PuedeCopiarDatos = result.IdRadicado.GetValueOrDefault() > 0,
                PuedeAnexarExpediente = result.IdRadicado.GetValueOrDefault() > 0,
                PuedeRelacionar = result.IdRadicado.GetValueOrDefault() > 0
            };
        }

        /// <summary>Conserva el diagnóstico de estructura al adaptar su código al contrato de detalle.</summary>
        /// <param name="source">Fallo de estructura cuya causa segura debe propagarse.</param>
        /// <param name="requestId">Correlación del detalle actual.</param>
        /// <param name="usuarioId">Actor autenticado del recorrido.</param>
        /// <param name="duracionMs">Duración observada antes de propagar el fallo.</param>
        /// <returns>Fallo de detalle compatible con metadata técnica preservada.</returns>
        private AppResponses<ConsultaPreviaRadicadoDetalleDto> PropagarFalloEstructuraConsultaPrevia<T>(AppResponses<T> source, string requestId, long usuarioId, long duracionMs)
        {
            var code = source.errors?
                .OfType<MiApp.DTOs.DTOs.Errors.AppError>()
                .Select(error => error.Code)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                ?? ConsultaPreviaRadicadoErrorCatalog.DetalleUnexpected;

            var detalleCode = code.Contains("_ESTRUCTURA_", StringComparison.OrdinalIgnoreCase)
                ? code.Replace("_ESTRUCTURA_", "_DETALLE_", StringComparison.OrdinalIgnoreCase)
                : code;

            return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoDetalleDto>(detalleCode, "estructura", requestId, "detalle",
                _errorFactory.ObtenerDiagnosticoLecturaConsultaPrevia(source), metaOrigen: source.meta, logger: _logger, usuarioId: usuarioId, duracionMs: duracionMs);
        }

        private static AppResponses<ConsultaPreviaRadicadoDetalleDto> Success(
            ConsultaPreviaRadicadoDetalleDto data,
            string requestId)
        {
            return new AppResponses<ConsultaPreviaRadicadoDetalleDto>
            {
                success = true,
                message = "OK",
                data = data,
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0",
                    Metadata = new Dictionary<string, object?>
                    {
                        ["camposCount"] = data.Campos.Count,
                        ["destacadosCount"] = data.Campos.Count(c => c.Destacado)
                    }
                }
            };
        }

        private static string NormalizeRadicado(string? radicado)
        {
            return (radicado ?? string.Empty).Trim();
        }

        private static string NormalizeTipo(string? tipo)
        {
            return (tipo ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static string NormalizeTipoDato(string? tipoDato)
        {
            var value = (tipoDato ?? string.Empty).Trim().ToLowerInvariant();
            return value is "date" or "number" or "boolean" ? value : "text";
        }


    }
}

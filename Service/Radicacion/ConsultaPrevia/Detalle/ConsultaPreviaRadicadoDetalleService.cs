using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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

        public ConsultaPreviaRadicadoDetalleService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            ILogger<ConsultaPreviaRadicadoDetalleService>? logger = null)
        {
            _estructuraService = estructuraService;
            _repository = repository;
            _errorFactory = errorFactory;
            _logger = logger;
        }

        public async Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> GetDetalleAsync(
            string radicado,
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            var normalizedRadicado = NormalizeRadicado(radicado);
            var normalizedTipo = NormalizeTipo(tipo);
            var validation = ValidateDetalleRequest(normalizedRadicado, idPlantilla, normalizedTipo, defaultDbAlias, usuarioId, requestId);
            if (validation != null)
            {
                _logger?.LogWarning(
                    "ConsultaPrevia detalle radicado request invalido. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} usuarioId={UsuarioId} radicadoHash={RadicadoHash}",
                    requestId,
                    idPlantilla,
                    normalizedTipo,
                    usuarioId,
                    HashRadicado(normalizedRadicado));

                return validation;
            }

            var elapsed = Stopwatch.StartNew();
            try
            {
                _logger?.LogInformation(
                    "ConsultaPrevia detalle radicado iniciado. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} usuarioId={UsuarioId} defaultAlias={DefaultAlias} radicadoHash={RadicadoHash}",
                    requestId,
                    idPlantilla,
                    normalizedTipo,
                    usuarioId,
                    defaultDbAlias,
                    HashRadicado(normalizedRadicado));

                var estructura = await _estructuraService.GetEstructuraAsync(
                    idPlantilla,
                    normalizedTipo,
                    defaultDbAlias,
                    usuarioId,
                    requestId,
                    cancellationToken);

                if (!estructura.success)
                {
                    _logger?.LogWarning(
                        "ConsultaPrevia detalle radicado estructura rechazada. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} elapsedMs={ElapsedMs}",
                        requestId,
                        idPlantilla,
                        normalizedTipo,
                        elapsed.ElapsedMilliseconds);

                    return FromFailure(estructura, requestId);
                }

                var campos = BuildAllowedFields(estructura.data.Campos);
                var query = new ConsultaPreviaRadicadoDetalleQuery
                {
                    Radicado = normalizedRadicado,
                    IdPlantilla = idPlantilla,
                    Tipo = normalizedTipo,
                    CamposPermitidos = campos
                };

                var result = await _repository.GetDetalleRadicadoAsync(query, defaultDbAlias, requestId, cancellationToken);
                if (!result.Found)
                {
                    _logger?.LogWarning(
                        "ConsultaPrevia detalle radicado no encontrado. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} radicadoHash={RadicadoHash} camposPermitidos={CamposPermitidos} elapsedMs={ElapsedMs}",
                        requestId,
                        idPlantilla,
                        normalizedTipo,
                        HashRadicado(normalizedRadicado),
                        campos.Count,
                        elapsed.ElapsedMilliseconds);

                    return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoDetalleDto>(
                        ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.DetalleNotFound),
                        "radicado",
                        requestId,
                        "not-found");
                }

                var dto = MapDetalleToDto(result, estructura.data.NombrePlantilla, requestId);
                _logger?.LogInformation(
                    "ConsultaPrevia detalle radicado exitoso. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} idRadicado={IdRadicado} campos={Campos} destacados={Destacados} elapsedMs={ElapsedMs}",
                    requestId,
                    idPlantilla,
                    normalizedTipo,
                    dto.IdRadicado,
                    dto.Campos.Count,
                    dto.Campos.Count(c => c.Destacado),
                    elapsed.ElapsedMilliseconds);

                return Success(dto, requestId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                _logger?.LogError(
                    ex,
                    "ConsultaPrevia detalle radicado error repositorio. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} radicadoHash={RadicadoHash} elapsedMs={ElapsedMs}",
                    requestId,
                    idPlantilla,
                    normalizedTipo,
                    HashRadicado(normalizedRadicado),
                    elapsed.ElapsedMilliseconds);

                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.DetalleRepositoryError),
                    "repository",
                    requestId,
                    ex.Message);
            }
            catch (Exception ex)
            {
                _logger?.LogError(
                    ex,
                    "ConsultaPrevia detalle radicado error inesperado. requestId={RequestId} idPlantilla={IdPlantilla} tipo={Tipo} radicadoHash={RadicadoHash} elapsedMs={ElapsedMs}",
                    requestId,
                    idPlantilla,
                    normalizedTipo,
                    HashRadicado(normalizedRadicado),
                    elapsed.ElapsedMilliseconds);

                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoDetalleDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.DetalleUnexpected),
                    "unexpected",
                    requestId,
                    ex.Message);
            }
        }

        private AppResponses<ConsultaPreviaRadicadoDetalleDto>? ValidateDetalleRequest(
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

            if (idPlantilla <= 0)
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

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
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

        private AppResponses<ConsultaPreviaRadicadoDetalleDto> FromFailure<T>(AppResponses<T> source, string requestId)
        {
            var code = source.errors?
                .OfType<MiApp.DTOs.DTOs.Errors.AppError>()
                .Select(error => error.Code)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                ?? ConsultaPreviaRadicadoErrorCatalog.DetalleUnexpected;

            var detalleCode = code.Contains("_ESTRUCTURA_", StringComparison.OrdinalIgnoreCase)
                ? code.Replace("_ESTRUCTURA_", "_DETALLE_", StringComparison.OrdinalIgnoreCase)
                : code;

            return _errorFactory.Validation<ConsultaPreviaRadicadoDetalleDto>(detalleCode, "estructura", requestId);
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

        private static string HashRadicado(string radicado)
        {
            if (string.IsNullOrWhiteSpace(radicado))
            {
                return string.Empty;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(radicado.Trim()));
            return Convert.ToHexString(hash)[..12].ToLowerInvariant();
        }
    }
}

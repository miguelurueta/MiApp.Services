using System.Diagnostics;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Estructura;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Autocomplete;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura
{
    public sealed class ConsultaPreviaRadicadoEstructuraService : IConsultaPreviaRadicadoEstructuraService
    {
        private const int MaxCampos = 100;

        private static readonly IReadOnlyDictionary<string, string> CanonicalNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CONSECUTIVO_RADICADO"] = "radicado",
                ["CONSECUTIVO RADICADO"] = "radicado",
                ["CODIGO_BARRAS"] = "codigoBarras",
                ["CODIGO BARRAS"] = "codigoBarras",
                ["FECHA_RADICACION"] = "fechaRadicacion",
                ["FECHA RADICACION"] = "fechaRadicacion",
                ["REMITENTE"] = "remitente",
                ["REMITENTE_COR"] = "remitente",
                ["DESTINATARIO"] = "destinatario",
                ["Destinatario_Cor"] = "destinatario",
                ["CARGO_DESTINATARIO"] = "cargoDestinatario",
                ["AREA_DESTINATARIO"] = "areaDestinatario",
                ["ASUNTO"] = "asunto",
                ["EXPEDIENTE_RELACIONADO"] = "expedienteRelacionado",
                ["DESCRIPCION_TRAMITE"] = "descripcionTramite",
                ["IDENTIFICACION_REMITENTE"] = "identificacionRemitente",
                ["CITARADICADO"] = "citaRadicado",
                ["FECHALIMITERESPUESTA"] = "fechaLimiteRespuesta",
                ["GRUPOSOCIAL"] = "tipoPoblacion",
                ["MEDIORECEPCION"] = "tipoRecepcion",
                ["Tipo_de_Poblacion"] = "tipoPoblacion",
                ["Tipo de Poblacion"] = "tipoPoblacion",
                ["Tipo_de_Recepcion"] = "tipoRecepcion",
                ["Tipo de Recepcion"] = "tipoRecepcion",
                ["CODIGOCLIENTE"] = "codigoCliente",
                ["CAMPO_PLACA"] = "placa",
                ["CAMPO PLACA"] = "placa"
            };

        private static readonly IReadOnlyList<ConsultaPreviaRadicadoCampoNormalizado> CamposFijos =
        [
            FixedCampo("CONSECUTIVO_RADICADO", "CONSECUTIVO RADICADO", "radicado", "text", 0),
            FixedCampo("CODIGO_BARRAS", "CODIGO BARRAS", "codigoBarras", "text", 1),
            FixedCampo("FECHA_RADICACION", "FECHA RADICACION", "fechaRadicacion", "date", 2),
            FixedCampo("REMITENTE", "REMITENTE", "remitente", "text", 3),
            FixedCampo("DESTINATARIO", "DESTINATARIO", "destinatario", "text", 4),
            FixedCampo("CARGO_DESTINATARIO", "CARGO DESTINATARIO", "cargoDestinatario", "text", 5),
            FixedCampo("AREA_DESTINATARIO", "AREA DESTINATARIO", "areaDestinatario", "text", 6),
            FixedCampo("ASUNTO", "ASUNTO", "asunto", "text", 7),
            FixedCampo("EXPEDIENTE_RELACIONADO", "EXPEDIENTE RELACIONADO", "expedienteRelacionado", "text", 8),
            FixedCampo("DESCRIPCION_TRAMITE", "DESCRIPCION TRAMITE", "descripcionTramite", "text", 9)
        ];

        private readonly ISeleccionConsultaPreviaService? _seleccion;
        private readonly IConsultaPreviaRadicadoEstructuraRepository _repository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly IConsultaPreviaRadicadoAutocompleteCatalog? _autocompleteCatalog;
        private readonly HashSet<string> _availableAutocompleteStrategies;
        private readonly ILogger<ConsultaPreviaRadicadoEstructuraService>? _logger;

        /// <summary>Compone metadata de estructura con estrategias existentes y diagnóstico seguro de dependencia.</summary>
        /// <param name="repository">Lectura de configuración de campos de plantilla.</param>
        /// <param name="errorFactory">Catálogo y diagnóstico de errores compatibles.</param>
        /// <param name="autocompleteCatalog">Catálogo opcional de estrategias por campo.</param>
        /// <param name="autocompleteProviders">Proveedores disponibles que determinan habilitación real.</param>
        /// <param name="logger">Registro estructurado seguro de fallos de estructura.</param>
        /// <param name="seleccion">Catálogo y equivalencias acreditados de las selecciones soportadas.</param>
        public ConsultaPreviaRadicadoEstructuraService(
            IConsultaPreviaRadicadoEstructuraRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            IConsultaPreviaRadicadoAutocompleteCatalog? autocompleteCatalog = null,
            IEnumerable<IConsultaPreviaRadicadoAutocompleteProvider>? autocompleteProviders = null,
            ILogger<ConsultaPreviaRadicadoEstructuraService>? logger = null,
            ISeleccionConsultaPreviaService? seleccion = null)
        {
            _seleccion = seleccion;
            _repository = repository;
            _errorFactory = errorFactory;
            _logger = logger;
            _autocompleteCatalog = autocompleteCatalog;
            _availableAutocompleteStrategies = (autocompleteProviders ?? [])
                .Select(provider => provider.Strategy)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Obtiene estructura visible con campos fijos pertinentes a la dirección y causa de errores conservada.</summary>
        /// <param name="idPlantilla">Plantilla explícita positiva representable por la capacidad documental.</param>
        /// <param name="tipo">Dirección normalizable entrante o saliente.</param>
        /// <param name="defaultDbAlias">Alias del contexto autenticado.</param>
        /// <param name="usuarioId">Actor positivo dentro del rango interno.</param>
        /// <param name="requestId">Correlación que se normaliza antes de propagarla.</param>
        /// <param name="cancellationToken">Cancelación de etapas compatibles y lectura de configuración.</param>
        /// <returns>Metadata visible/configuración existente o error seguro del catálogo de estructura.</returns>
        public async Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> GetEstructuraAsync(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            requestId = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
            var elapsed = Stopwatch.StartNew();
            var normalizedTipo = NormalizeTipo(tipo);
            var validation = ValidarSolicitudEstructuraConsultaPrevia(idPlantilla, normalizedTipo, defaultDbAlias, usuarioId, requestId);
            if (validation != null)
            {
                return validation;
            }

            try
            {
                var campos = await _repository.GetCamposEstructuraAsync(
                    new ConsultaPreviaRadicadoEstructuraQuery
                    {
                        IdPlantilla = idPlantilla,
                        Tipo = normalizedTipo
                    },
                    defaultDbAlias,
                    requestId,
                    cancellationToken);

                if (campos.Count == 0)
                {
                    return BuildEmptyOrNotConfiguredResponse(idPlantilla, normalizedTipo, requestId);
                }

                var respuesta = CrearEstructuraConsultaPrevia(idPlantilla, normalizedTipo, campos, requestId);
                await CompletarControlesSeleccionConsultaPreviaAsync(respuesta.data.Campos, idPlantilla, defaultDbAlias, cancellationToken);
                return respuesta;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoEstructuraDto>(ConsultaPreviaRadicadoErrorCatalog.RepositoryError, "estructura", requestId, "estructura", ex, logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoEstructuraDto>(ex is DatabaseOperationDiagnosticException ? ConsultaPreviaRadicadoErrorCatalog.RepositoryError : ConsultaPreviaRadicadoErrorCatalog.Unexpected, "estructura", requestId, "estructura", ex, logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Completa sólo las selecciones configuradas con opciones del catálogo autenticado.</summary>
        /// <param name="campos">Campos visibles ya normalizados para la estructura.</param>
        /// <param name="idPlantilla">ID de la plantilla de esas opciones.</param>
        /// <param name="alias">Alias autenticado compartido con la metadata.</param>
        /// <param name="cancellationToken">Cancelación antes y después de cada lectura.</param>
        /// <returns>Tarea completada con select/equals/opciones; fallos de catálogo se propagan al manejo de estructura.</returns>
        private async Task CompletarControlesSeleccionConsultaPreviaAsync(IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos,
            long idPlantilla, string alias, CancellationToken cancellationToken)
        {
            foreach (var campo in campos.Where(c => !c.EsFijo && c.Visible && c.CampoSistema == 0
                && SeleccionConsultaPreviaService.EsCampoSeleccionConsultaPrevia(c.NombreCampo, c.ComportamientoCampo)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_seleccion is null) throw new InvalidOperationException("Falta la composición de selección de Consulta Previa.");
                var opciones = await _seleccion.ConsultarOpcionesSeleccionConsultaPreviaAsync(idPlantilla,
                    campo.NombreCampo.ToUpperInvariant(), alias, cancellationToken);
                campo.Control = "select";
                campo.Operador = "equals";
                campo.Autocomplete = null;
                campo.Opciones = opciones.Select(o => new ConsultaPreviaRadicadoSelectOptionDto
                    { Value = o.Valor, Label = o.Etiqueta }).ToArray();
            }
        }

        private string NormalizeTipo(string? tipo)
        {
            return (tipo ?? string.Empty).Trim().ToLowerInvariant();
        }

        /// <summary>Rechaza IDs, dirección o contexto inválidos antes de acceder a configuración.</summary>
        /// <param name="idPlantilla">ID explícito dentro de int.</param>
        /// <param name="tipo">Dirección ya normalizada.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido.</param>
        /// <param name="usuarioId">Actor positivo dentro de int.</param>
        /// <param name="requestId">Correlación normalizada del resultado.</param>
        /// <returns>Nulo para entrada válida o error de validación existente.</returns>
        private AppResponses<ConsultaPreviaRadicadoEstructuraDto>? ValidarSolicitudEstructuraConsultaPrevia(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (idPlantilla is <= 0 or > int.MaxValue)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoEstructuraDto>(
                    ConsultaPreviaRadicadoErrorCatalog.IdPlantillaInvalido,
                    "idPlantilla",
                    requestId);
            }

            if (tipo is not ("entrante" or "saliente"))
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoEstructuraDto>(
                    ConsultaPreviaRadicadoErrorCatalog.TipoInvalido,
                    "tipo",
                    requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId is <= 0 or > int.MaxValue)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoEstructuraDto>(
                    ConsultaPreviaRadicadoErrorCatalog.ClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        /// <summary>Combina campos fijos aplicables y configuración visible conservando límites y estrategias existentes.</summary>
        /// <param name="idPlantilla">Plantilla solicitada para la metadata.</param>
        /// <param name="tipo">Dirección normalizada que delimita los campos fijos.</param>
        /// <param name="campos">Configuración persistida de los campos de plantilla.</param>
        /// <param name="requestId">Correlación normalizada del resultado.</param>
        /// <returns>Estructura pública compatible con visibilidad, orden y habilitación de autocomplete existentes.</returns>
        private AppResponses<ConsultaPreviaRadicadoEstructuraDto> CrearEstructuraConsultaPrevia(
            long idPlantilla,
            string tipo,
            IReadOnlyList<ConsultaPreviaRadicadoCampoMetadata> campos,
            string requestId)
        {
            var configurados = campos
                .Select(NormalizeCampoLegacy)
                .Where(campo => campo.Visible)
                .OrderBy(campo => campo.Orden);

            var mapped = SeleccionarCamposFijosConsultaPrevia(tipo)
                .Concat(configurados)
                .GroupBy(campo => campo.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(campo => campo.Orden)
                .Take(MaxCampos)
                .Select(MapToDto)
                .ToArray();

            ApplyAutocompleteMetadata(mapped);

            return new AppResponses<ConsultaPreviaRadicadoEstructuraDto>
            {
                success = true,
                message = "OK",
                data = new ConsultaPreviaRadicadoEstructuraDto
                {
                    IdPlantilla = idPlantilla,
                    NombrePlantilla = $"Plantilla {idPlantilla}",
                    Tipo = tipo,
                    Campos = mapped,
                    Limits = new ConsultaPreviaRadicadoLimitsDto
                    {
                        MaxCampos = MaxCampos,
                        Truncated = campos.Count > MaxCampos
                    }
                },
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0",
                    Metadata = new Dictionary<string, object?>
                    {
                        ["cantidadCampos"] = mapped.Length
                    }
                }
            };
        }

        /// <summary>Selecciona campos fijos pertinentes a la dirección sin equiparar cargo de remitente y destinatario.</summary>
        /// <param name="tipo">Dirección normalizada de la estructura solicitada.</param>
        /// <returns>Campos fijos existentes; cargoDestinatario sólo aplica a entrante.</returns>
        private static IEnumerable<ConsultaPreviaRadicadoCampoNormalizado> SeleccionarCamposFijosConsultaPrevia(string tipo)
            => CamposFijos.Where(campo => tipo == "entrante" || campo.NombreCanonico != "cargoDestinatario");

        private static ConsultaPreviaRadicadoCampoNormalizado FixedCampo(
            string nombreCampo,
            string etiqueta,
            string nombreCanonico,
            string tipoDato,
            int orden)
        {
            return new ConsultaPreviaRadicadoCampoNormalizado
            {
                NombreCampo = nombreCampo,
                NombreCanonico = nombreCanonico,
                Etiqueta = etiqueta,
                TipoDato = tipoDato,
                Operador = tipoDato == "date" ? "range" : "contains",
                Orden = orden,
                Visible = true,
                Requerido = false,
                PermiteRango = tipoDato == "date",
                EsFijo = true,
                Origen = "constante",
                LongitudMaxima = null,
                CampoSistema = 1,
                ComportamientoCampo = string.Empty
            };
        }

        private AppResponses<ConsultaPreviaRadicadoEstructuraDto> BuildEmptyOrNotConfiguredResponse(
            long idPlantilla,
            string tipo,
            string requestId)
        {
            return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoEstructuraDto>(
                ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.NoConfigurada),
                "campos",
                requestId,
                $"idPlantilla={idPlantilla}; tipo={tipo}");
        }

        private static ConsultaPreviaRadicadoCampoNormalizado NormalizeCampoLegacy(
            ConsultaPreviaRadicadoCampoMetadata campo)
        {
            var nombreCampo = campo.NombreCampo?.Trim() ?? string.Empty;
            var tipoDato = NormalizeTipoDato(campo.TipoCampo);

            return new ConsultaPreviaRadicadoCampoNormalizado
            {
                NombreCampo = nombreCampo,
                NombreCanonico = CanonicalNames.TryGetValue(nombreCampo, out var canonical)
                    ? canonical
                    : ToCamelCase(nombreCampo),
                Etiqueta = string.IsNullOrWhiteSpace(campo.Etiqueta) ? nombreCampo : campo.Etiqueta.Trim(),
                TipoDato = tipoDato,
                Operador = tipoDato == "date" ? "range" : "contains",
                Orden = 100 + campo.Orden,
                Visible = campo.Visible,
                Requerido = campo.Visible && campo.Requerido,
                PermiteRango = tipoDato == "date" || tipoDato == "number",
                EsFijo = false,
                Origen = "plantilla",
                LongitudMaxima = campo.LongitudMaxima,
                CampoSistema = campo.CampoSistema,
                ComportamientoCampo = campo.ComportamientoCampo?.Trim() ?? string.Empty
            };
        }

        private static ConsultaPreviaRadicadoCampoDto MapToDto(ConsultaPreviaRadicadoCampoNormalizado campo)
        {
            return new ConsultaPreviaRadicadoCampoDto
            {
                NombreCampo = campo.NombreCampo,
                NombreCanonico = campo.NombreCanonico,
                Etiqueta = campo.Etiqueta,
                TipoDato = campo.TipoDato,
                Control = string.Equals(campo.TipoDato, "date", StringComparison.OrdinalIgnoreCase)
                    ? "date"
                    : "text",
                Operador = campo.Operador,
                Orden = campo.Orden,
                Visible = campo.Visible,
                Requerido = campo.Requerido,
                PermiteRango = campo.PermiteRango,
                EsFijo = campo.EsFijo,
                Origen = campo.Origen,
                LongitudMaxima = campo.LongitudMaxima,
                CampoSistema = campo.CampoSistema,
                ComportamientoCampo = campo.ComportamientoCampo,
                Opciones = []
            };
        }

        private void ApplyAutocompleteMetadata(ConsultaPreviaRadicadoCampoDto[] campos)
        {
            if (_autocompleteCatalog == null || _availableAutocompleteStrategies.Count == 0)
            {
                return;
            }

            foreach (var campo in campos)
            {
                var policy = _autocompleteCatalog.Resolve(campo.NombreCanonico, campos);
                if (policy == null || !_availableAutocompleteStrategies.Contains(policy.Strategy))
                {
                    continue;
                }

                campo.Control = "autocomplete";
                campo.Autocomplete = new ConsultaPreviaRadicadoAutocompleteConfigDto
                {
                    Enabled = true,
                    MinSearchLength = policy.MinSearchLength,
                    MaxResults = policy.MaxResults
                };
            }
        }

        private static string NormalizeTipoDato(string? tipoCampo)
        {
            var normalized = (tipoCampo ?? string.Empty).Trim().ToUpperInvariant();
            if (normalized.Contains("DATE", StringComparison.OrdinalIgnoreCase))
            {
                return "date";
            }

            if (normalized.Contains("INT", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("NUMBER", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("DECIMAL", StringComparison.OrdinalIgnoreCase))
            {
                return "number";
            }

            return "text";
        }

        private static string ToCamelCase(string value)
        {
            var parts = value
                .Replace('-', '_')
                .Replace(' ', '_')
                .Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                return "campo";
            }

            var first = parts[0].ToLowerInvariant();
            var rest = parts.Skip(1).Select(part => char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant());
            return first + string.Concat(rest);
        }
    }
}

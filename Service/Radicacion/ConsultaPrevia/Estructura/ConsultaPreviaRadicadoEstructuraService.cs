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

        private readonly IConsultaPreviaRadicadoEstructuraRepository _repository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly IConsultaPreviaRadicadoAutocompleteCatalog? _autocompleteCatalog;
        private readonly HashSet<string> _availableAutocompleteStrategies;

        public ConsultaPreviaRadicadoEstructuraService(
            IConsultaPreviaRadicadoEstructuraRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            IConsultaPreviaRadicadoAutocompleteCatalog? autocompleteCatalog = null,
            IEnumerable<IConsultaPreviaRadicadoAutocompleteProvider>? autocompleteProviders = null)
        {
            _repository = repository;
            _errorFactory = errorFactory;
            _autocompleteCatalog = autocompleteCatalog;
            _availableAutocompleteStrategies = (autocompleteProviders ?? [])
                .Select(provider => provider.Strategy)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public async Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> GetEstructuraAsync(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            var normalizedTipo = NormalizeTipo(tipo);
            var validation = ValidateEstructuraRequest(idPlantilla, normalizedTipo, defaultDbAlias, usuarioId, requestId);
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

                return Success(idPlantilla, normalizedTipo, campos, requestId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                return _errorFactory.Repository<ConsultaPreviaRadicadoEstructuraDto>(requestId, ex.Message);
            }
            catch (Exception ex)
            {
                return _errorFactory.Unexpected<ConsultaPreviaRadicadoEstructuraDto>(requestId, ex.Message);
            }
        }

        private string NormalizeTipo(string? tipo)
        {
            return (tipo ?? string.Empty).Trim().ToLowerInvariant();
        }

        private AppResponses<ConsultaPreviaRadicadoEstructuraDto>? ValidateEstructuraRequest(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (idPlantilla <= 0)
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

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
            {
                return _errorFactory.Validation<ConsultaPreviaRadicadoEstructuraDto>(
                    ConsultaPreviaRadicadoErrorCatalog.ClaimRequired,
                    string.IsNullOrWhiteSpace(defaultDbAlias) ? "defaulalias" : "usuarioid",
                    requestId);
            }

            return null;
        }

        private AppResponses<ConsultaPreviaRadicadoEstructuraDto> Success(
            long idPlantilla,
            string tipo,
            IReadOnlyList<ConsultaPreviaRadicadoCampoMetadata> campos,
            string requestId)
        {
            var configurados = campos
                .Select(NormalizeCampoLegacy)
                .Where(campo => campo.Visible)
                .OrderBy(campo => campo.Orden);

            var mapped = CamposFijos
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

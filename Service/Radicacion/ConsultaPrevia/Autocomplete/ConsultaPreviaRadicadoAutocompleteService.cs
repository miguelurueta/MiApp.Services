using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Autocomplete
{
    public sealed class ConsultaPreviaRadicadoAutocompleteService : IConsultaPreviaRadicadoAutocompleteService
    {
        private const int DefaultLimit = 20;
        private const int AbsoluteMaxLimit = 50;
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoAutocompleteCatalog _catalog;
        private readonly IReadOnlyDictionary<string, IConsultaPreviaRadicadoAutocompleteProvider> _providers;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly IResolucionDocumentoRadicacionService? _resolucion;
        private readonly ILogger<ConsultaPreviaRadicadoAutocompleteService>? _logger;

        /// <summary>Compone sugerencias configuradas con resolución de tabla y errores de lectura seguros.</summary>
        /// <param name="estructuraService">Metadata de visibilidad y configuración del campo.</param>
        /// <param name="catalog">Política de estrategias existentes por campo.</param>
        /// <param name="providers">Proveedores que conservan sus guardias y reciben contexto documental.</param>
        /// <param name="errorFactory">Catálogo público y proyección segura de errores.</param>
        /// <param name="resolucion">Capacidad de SCRUM-491 para la plantilla explícita.</param>
        /// <param name="logger">Registro seguro de fallos correlacionados.</param>
        public ConsultaPreviaRadicadoAutocompleteService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoAutocompleteCatalog catalog,
            IEnumerable<IConsultaPreviaRadicadoAutocompleteProvider> providers,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            IResolucionDocumentoRadicacionService? resolucion = null,
            ILogger<ConsultaPreviaRadicadoAutocompleteService>? logger = null)
        {
            _estructuraService = estructuraService;
            _catalog = catalog;
            _providers = providers.GroupBy(provider => provider.Strategy, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);
            _errorFactory = errorFactory;
            _resolucion = resolucion;
            _logger = logger;
        }

        /// <summary>Busca sugerencias del campo configurado en la fuente acreditada, sin resolver identidad por fila.</summary>
        /// <param name="idPlantilla">Plantilla explícita dentro del rango admitido por la resolución.</param>
        /// <param name="nombreCanonico">Campo publicado por la estructura, sometido al catálogo.</param>
        /// <param name="request">Texto, tipo, límite y contexto vacío del contrato existente.</param>
        /// <param name="defaultDbAlias">Alias autenticado correspondiente a la fuente.</param>
        /// <param name="usuarioId">Actor autenticado positivo y representable internamente.</param>
        /// <param name="requestId">Correlación válida preservada o normalizada antes de propagar.</param>
        /// <param name="cancellationToken">Cancelación observable entre etapas y después del motor.</param>
        /// <returns>Sugerencias Value/Label/HasMore o error catalogado; un fallo técnico de estructura no se degrada a campo inválido.</returns>
        public async Task<AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>> GetAutocompleteAsync(
            long idPlantilla, string nombreCanonico, ConsultaPreviaRadicadoAutocompleteRequestDto request,
            string defaultDbAlias, long usuarioId, string requestId, CancellationToken cancellationToken)
        {
            requestId = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
            var validation = ValidarSolicitudAutocompleteConsultaPrevia(idPlantilla, nombreCanonico, request, defaultDbAlias, usuarioId, requestId);
            if (validation is not null) return validation;
            var elapsed = Stopwatch.StartNew();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_resolucion is null) throw new InvalidOperationException("Falta la composición documental de Consulta Previa.");
                var tipo = request.Tipo.Trim().ToLowerInvariant();
                var diagnostico = new DatabaseOperationDiagnostics();
                var tabla = await _resolucion.ResolverTablaPlantillaRadicacionAsync((int)idPlantilla,
                    defaultDbAlias, (int)usuarioId, requestId, cancellationToken: cancellationToken, diagnostico: diagnostico);
                if (!tabla.success || tabla.data is null)
                {
                    var codigoInterno = tabla.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code;
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoAutocompleteResponseDto>(
                        _errorFactory.ResolverCodigoFalloDocumentalConsultaPrevia("autocomplete", codigoInterno), "plantilla", requestId,
                        "autocomplete", diagnostico.Failed ? new DatabaseOperationDiagnosticException(diagnostico) : null,
                        tabla.meta, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                }
                if (tabla.data.Direccion != (tipo == "saliente" ? DireccionPlantillaRadicacion.Saliente : DireccionPlantillaRadicacion.Entrante))
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoAutocompleteResponseDto>(
                        ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "tipo", requestId, "autocomplete", logger: _logger,
                        usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
                var estructura = await _estructuraService.GetEstructuraAsync(idPlantilla, tipo, defaultDbAlias, usuarioId, requestId, cancellationToken);
                if (!estructura.success)
                {
                    var codigo = estructura.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code;
                    var falloTecnico = codigo is ConsultaPreviaRadicadoErrorCatalog.RepositoryError or ConsultaPreviaRadicadoErrorCatalog.Unexpected;
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoAutocompleteResponseDto>(
                        falloTecnico ? ConsultaPreviaRadicadoErrorCatalog.AutocompleteRepositoryError : ConsultaPreviaRadicadoErrorCatalog.AutocompleteCampoNoPermitido,
                        "estructura", requestId, "autocomplete", _errorFactory.ObtenerDiagnosticoLecturaConsultaPrevia(estructura),
                        estructura.meta, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                }
                var policy = _catalog.Resolve(nombreCanonico.Trim(), estructura.data.Campos);
                if (policy is null) return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteNoHabilitado, "nombreCanonico", requestId);
                var texto = (request.Texto ?? string.Empty).Trim();
                if (texto.Length < policy.MinSearchLength) return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "texto", requestId);
                if (!_providers.TryGetValue(policy.Strategy, out var provider))
                    return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteNoHabilitado, "provider", requestId);
                var result = await provider.GetValuesAsync(new ConsultaPreviaRadicadoAutocompleteQuery
                {
                    IdPlantilla = idPlantilla, Tipo = tipo, Texto = texto, Limite = Math.Min(request.Limite ?? DefaultLimit, policy.MaxResults),
                    Campo = policy.Campo, PlantillaResuelta = tabla.data, AliasResuelto = defaultDbAlias
                }, defaultDbAlias, requestId, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return new AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>
                {
                    success = true, message = result.Values.Count == 0 ? "Sin resultados" : "OK",
                    data = new ConsultaPreviaRadicadoAutocompleteResponseDto
                    {
                        NombreCanonico = policy.Campo.NombreCanonico,
                        Items = result.Values.Select(value => new ConsultaPreviaRadicadoAutocompleteItemDto { Value = value, Label = value }).ToArray(),
                        HasMore = result.HasMore
                    },
                    errors = [], meta = new AppMeta { Status = result.Values.Count == 0 ? "empty" : "ok", RequestId = requestId,
                        ResponseVersion = "1.0", Metadata = new Dictionary<string, object?> { ["catalogVersion"] = ConsultaPreviaRadicadoAutocompletePolicy.Version } }
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception causa)
            {
                var codigo = causa is DatabaseOperationDiagnosticException or InvalidOperationException
                    ? ConsultaPreviaRadicadoErrorCatalog.AutocompleteRepositoryError : ConsultaPreviaRadicadoErrorCatalog.AutocompleteUnexpected;
                return _errorFactory.CrearFalloLecturaConsultaPrevia<ConsultaPreviaRadicadoAutocompleteResponseDto>(codigo,
                    "repository", requestId, "autocomplete", causa, logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Valida campo, contexto, límites y rangos antes de convertir IDs del contrato público.</summary>
        /// <param name="idPlantilla">Plantilla explícita positiva representable en int.</param>
        /// <param name="nombreCanonico">Nombre canónico solicitado, no una columna física.</param>
        /// <param name="request">Entrada del cliente o nula.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido.</param>
        /// <param name="usuarioId">Actor autenticado positivo dentro de int.</param>
        /// <param name="requestId">Correlación normalizada para rechazos de entrada.</param>
        /// <returns>Nulo si es válida o error compatible antes de leer documentos.</returns>
        private AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>? ValidarSolicitudAutocompleteConsultaPrevia(
            long idPlantilla,
            string nombreCanonico,
            ConsultaPreviaRadicadoAutocompleteRequestDto? request,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (request == null || idPlantilla is <= 0 or > int.MaxValue || string.IsNullOrWhiteSpace(nombreCanonico))
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "request", requestId);
            }

            var tipo = (request.Tipo ?? string.Empty).Trim().ToLowerInvariant();
            if (tipo is not ("entrante" or "saliente"))
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "tipo", requestId);
            }

            if (request.Contexto == null || request.Contexto.Count != 0)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "contexto", requestId);
            }

            if (request.Limite is < 1 or > AbsoluteMaxLimit)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "limite", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId is <= 0 or > int.MaxValue)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteClaimRequired, "claims", requestId);
            }

            return null;
        }

        private AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto> Failure(
            string code,
            string field,
            string requestId)
        {
            return _errorFactory.Validation<ConsultaPreviaRadicadoAutocompleteResponseDto>(code, field, requestId);
        }
    }
}

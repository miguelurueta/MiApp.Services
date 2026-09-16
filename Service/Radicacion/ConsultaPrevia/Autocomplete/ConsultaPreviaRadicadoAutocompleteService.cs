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

        public ConsultaPreviaRadicadoAutocompleteService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoAutocompleteCatalog catalog,
            IEnumerable<IConsultaPreviaRadicadoAutocompleteProvider> providers,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory)
        {
            _estructuraService = estructuraService;
            _catalog = catalog;
            _providers = providers.GroupBy(provider => provider.Strategy, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);
            _errorFactory = errorFactory;
        }

        public async Task<AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>> GetAutocompleteAsync(
            long idPlantilla,
            string nombreCanonico,
            ConsultaPreviaRadicadoAutocompleteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            var validation = Validate(idPlantilla, nombreCanonico, request, defaultDbAlias, usuarioId, requestId);
            if (validation != null)
            {
                return validation;
            }

            var tipo = request.Tipo.Trim().ToLowerInvariant();
            var estructura = await _estructuraService.GetEstructuraAsync(
                idPlantilla, tipo, defaultDbAlias, usuarioId, requestId, cancellationToken);
            if (!estructura.success)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteCampoNoPermitido, "nombreCanonico", requestId);
            }

            var policy = _catalog.Resolve(nombreCanonico.Trim(), estructura.data.Campos);
            if (policy == null)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteNoHabilitado, "nombreCanonico", requestId);
            }

            var texto = (request.Texto ?? string.Empty).Trim();
            if (texto.Length < policy.MinSearchLength)
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRequestInvalido, "texto", requestId);
            }

            if (!_providers.TryGetValue(policy.Strategy, out var provider))
            {
                return Failure(ConsultaPreviaRadicadoErrorCatalog.AutocompleteNoHabilitado, "provider", requestId);
            }

            try
            {
                var limit = request.Limite ?? DefaultLimit;
                var result = await provider.GetValuesAsync(
                    new ConsultaPreviaRadicadoAutocompleteQuery
                    {
                        IdPlantilla = idPlantilla,
                        Tipo = tipo,
                        Texto = texto,
                        Limite = Math.Min(limit, policy.MaxResults),
                        Campo = policy.Campo
                    },
                    defaultDbAlias,
                    requestId,
                    cancellationToken);

                return new AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>
                {
                    success = true,
                    message = result.Values.Count == 0 ? "Sin resultados" : "OK",
                    data = new ConsultaPreviaRadicadoAutocompleteResponseDto
                    {
                        NombreCanonico = policy.Campo.NombreCanonico,
                        Items = result.Values.Select(value => new ConsultaPreviaRadicadoAutocompleteItemDto
                        {
                            Value = value,
                            Label = value
                        }).ToArray(),
                        HasMore = result.HasMore
                    },
                    errors = [],
                    meta = new AppMeta
                    {
                        Status = result.Values.Count == 0 ? "empty" : "ok",
                        RequestId = requestId,
                        ResponseVersion = "1.0",
                        Metadata = new Dictionary<string, object?>
                        {
                            ["catalogVersion"] = ConsultaPreviaRadicadoAutocompletePolicy.Version
                        }
                    }
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAutocompleteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.AutocompleteRepositoryError),
                    "repository", requestId, ex.Message);
            }
            catch (Exception ex)
            {
                return _errorFactory.FromDescriptor<ConsultaPreviaRadicadoAutocompleteResponseDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.AutocompleteUnexpected),
                    "unexpected", requestId, ex.Message);
            }
        }

        private AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>? Validate(
            long idPlantilla,
            string nombreCanonico,
            ConsultaPreviaRadicadoAutocompleteRequestDto? request,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (request == null || idPlantilla <= 0 || string.IsNullOrWhiteSpace(nombreCanonico))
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

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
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

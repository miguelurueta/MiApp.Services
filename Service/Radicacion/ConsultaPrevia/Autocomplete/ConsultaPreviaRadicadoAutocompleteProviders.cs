using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Autocomplete;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Autocomplete
{
    public sealed class ConsultaPreviaRadicadoDistinctValuesProvider : IConsultaPreviaRadicadoAutocompleteProvider
    {
        private readonly IConsultaPreviaRadicadoAutocompleteRepository _repository;

        public ConsultaPreviaRadicadoDistinctValuesProvider(
            IConsultaPreviaRadicadoAutocompleteRepository repository)
        {
            _repository = repository;
        }

        public string Strategy => ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues;

        public Task<ConsultaPreviaRadicadoAutocompleteResult> GetValuesAsync(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string defaultDbAlias,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _repository.GetDistinctValuesAsync(
                query, defaultDbAlias, requestId, cancellationToken);
        }
    }

    public sealed class ConsultaPreviaRadicadoNumberProvider : IConsultaPreviaRadicadoAutocompleteProvider
    {
        private const string RadicadoCanonicalName = "radicado";
        private const string RadicadoColumn = "r.Consecutivo_Rad";
        private readonly IConsultaPreviaRadicadoAutocompleteRepository _repository;

        public ConsultaPreviaRadicadoNumberProvider(
            IConsultaPreviaRadicadoAutocompleteRepository repository)
        {
            _repository = repository;
        }

        public string Strategy => ConsultaPreviaRadicadoAutocompletePolicy.Radicado;

        public Task<ConsultaPreviaRadicadoAutocompleteResult> GetValuesAsync(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string defaultDbAlias,
            string requestId,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(query);
            if (!string.Equals(query.Campo.NombreCanonico, RadicadoCanonicalName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(query.Campo.Columna, RadicadoColumn, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("El proveedor de radicado recibió un campo no autorizado.", nameof(query));
            }

            return _repository.GetDistinctValuesAsync(
                query, defaultDbAlias, requestId, cancellationToken);
        }
    }

    public sealed class ConsultaPreviaRadicadoRemitenteProvider : IConsultaPreviaRadicadoAutocompleteProvider
    {
        private readonly IConsultaPreviaRadicadoAutocompleteRepository _repository;

        public ConsultaPreviaRadicadoRemitenteProvider(
            IConsultaPreviaRadicadoAutocompleteRepository repository)
        {
            _repository = repository;
        }

        public string Strategy => ConsultaPreviaRadicadoAutocompletePolicy.Remitente;

        public Task<ConsultaPreviaRadicadoAutocompleteResult> GetValuesAsync(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string defaultDbAlias,
            string requestId,
            CancellationToken cancellationToken)
        {
            ConsultaPreviaRadicadoSpecializedProviderGuard.Validate(
                query, "remitente", "r.Remitente_Cor", "remitente");
            return _repository.GetDistinctValuesAsync(
                query, defaultDbAlias, requestId, cancellationToken);
        }
    }

    public sealed class ConsultaPreviaRadicadoDestinatarioProvider : IConsultaPreviaRadicadoAutocompleteProvider
    {
        private readonly IConsultaPreviaRadicadoAutocompleteRepository _repository;

        public ConsultaPreviaRadicadoDestinatarioProvider(
            IConsultaPreviaRadicadoAutocompleteRepository repository)
        {
            _repository = repository;
        }

        public string Strategy => ConsultaPreviaRadicadoAutocompletePolicy.Destinatario;

        public Task<ConsultaPreviaRadicadoAutocompleteResult> GetValuesAsync(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string defaultDbAlias,
            string requestId,
            CancellationToken cancellationToken)
        {
            ConsultaPreviaRadicadoSpecializedProviderGuard.Validate(
                query, "destinatario", "r.Destinatario_Cor", "destinatario");
            return _repository.GetDistinctValuesAsync(
                query, defaultDbAlias, requestId, cancellationToken);
        }
    }

    internal static class ConsultaPreviaRadicadoSpecializedProviderGuard
    {
        public static void Validate(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string expectedCanonicalName,
            string expectedColumn,
            string providerName)
        {
            ArgumentNullException.ThrowIfNull(query);
            if (!string.Equals(query.Campo.NombreCanonico, expectedCanonicalName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(query.Campo.Columna, expectedColumn, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"El proveedor de {providerName} recibió un campo no autorizado.", nameof(query));
            }
        }
    }
}

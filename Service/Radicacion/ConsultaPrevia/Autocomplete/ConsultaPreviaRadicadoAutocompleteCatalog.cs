using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Autocomplete
{
    public sealed class ConsultaPreviaRadicadoAutocompletePolicy
    {
        public const string Version = "1";
        public const string DistinctValues = "distinct_values";
        public const string Radicado = "radicado";
        public const string Remitente = "remitente";
        public const string Destinatario = "destinatario";

        public string Strategy { get; init; } = string.Empty;
        public int MinSearchLength { get; init; } = 2;
        public int MaxResults { get; init; } = 50;
        public ConsultaPreviaRadicadoCampoPermitido Campo { get; init; } = new();
    }

    public interface IConsultaPreviaRadicadoAutocompleteCatalog
    {
        ConsultaPreviaRadicadoAutocompletePolicy? Resolve(
            string nombreCanonico,
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos);
    }

    public sealed class ConsultaPreviaRadicadoAutocompleteCatalog : IConsultaPreviaRadicadoAutocompleteCatalog
    {
        private static readonly IReadOnlyDictionary<string, string?> FixedStrategies =
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["radicado"] = ConsultaPreviaRadicadoAutocompletePolicy.Radicado,
                ["codigoBarras"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues,
                ["fechaRadicacion"] = null,
                ["remitente"] = ConsultaPreviaRadicadoAutocompletePolicy.Remitente,
                ["destinatario"] = ConsultaPreviaRadicadoAutocompletePolicy.Destinatario,
                ["cargoDestinatario"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues,
                ["areaDestinatario"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues,
                ["asunto"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues,
                ["expedienteRelacionado"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues,
                ["descripcionTramite"] = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues
            };

        private readonly IConsultaPreviaRadicadoFieldResolver _fieldResolver;

        public ConsultaPreviaRadicadoAutocompleteCatalog(IConsultaPreviaRadicadoFieldResolver fieldResolver)
        {
            _fieldResolver = fieldResolver;
        }

        public ConsultaPreviaRadicadoAutocompletePolicy? Resolve(
            string nombreCanonico,
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos)
        {
            var metadata = campos.FirstOrDefault(campo =>
                string.Equals(campo.NombreCanonico, nombreCanonico, StringComparison.OrdinalIgnoreCase));
            if (metadata == null || !metadata.Visible)
            {
                return null;
            }

            var resolved = _fieldResolver.ResolveAllowedFields([metadata]).SingleOrDefault();
            if (resolved == null)
            {
                return null;
            }

            string? strategy;
            if (metadata.EsFijo)
            {
                if (!FixedStrategies.TryGetValue(metadata.NombreCanonico, out strategy) || strategy == null)
                {
                    return null;
                }
            }
            else
            {
                // Política v1: el grupo dinámico autorizado es exclusivamente DIGITACION,
                // campo_sistema=0 y visible; el resolver vuelve verificable esa decisión.
                strategy = ConsultaPreviaRadicadoAutocompletePolicy.DistinctValues;
            }

            return new ConsultaPreviaRadicadoAutocompletePolicy
            {
                Strategy = strategy,
                Campo = resolved
            };
        }
    }
}

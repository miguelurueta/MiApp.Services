using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.Radicacion.Tramite.Configuracion
{
    /// <summary>
    /// Politica de campos fijos de radicacion basada en configuracion externa con defaults seguros.
    /// </summary>
    public sealed class RadicacionCampoFijoPolicyService : IRadicacionCampoFijoPolicyService
    {
        private const int DefaultAsuntoMaxLength = 60;
        private const int DefaultAnexosMaxLength = 60;

        private static readonly IReadOnlyDictionary<string, RadicacionCampoFijoOptions> Defaults =
            new Dictionary<string, RadicacionCampoFijoOptions>(StringComparer.OrdinalIgnoreCase)
            {
                ["Asunto"] = new()
                {
                    Alias = "Asunto",
                    MaxLength = DefaultAsuntoMaxLength,
                    Equivalentes = ["ASUNTO"]
                },
                ["Anexos_Cor"] = new()
                {
                    Alias = "Anexos del Radicado",
                    MaxLength = DefaultAnexosMaxLength,
                    Equivalentes = ["ANEXOS_COR"]
                }
            };

        private readonly IOptionsMonitor<RadicacionCamposFijosOptions>? _options;

        public RadicacionCampoFijoPolicyService(
            IOptionsMonitor<RadicacionCamposFijosOptions>? options = null)
        {
            _options = options;
        }

        /// <inheritdoc />
        public string Canonicalizar(string nombreCampo)
        {
            var raw = nombreCampo?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var resolved = ResolveEntry(raw);
            return resolved.CanonicalName ?? raw;
        }

        /// <inheritdoc />
        public string ResolverAlias(string nombreCampo)
        {
            var raw = nombreCampo?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var resolved = ResolveEntry(raw);
            return FirstNonEmpty(
                resolved.Configured?.Alias,
                resolved.Default?.Alias,
                resolved.CanonicalName,
                raw);
        }

        /// <inheritdoc />
        public int? ResolverMaxLengthFuncional(string nombreCampo)
        {
            var resolved = ResolveEntry(nombreCampo);
            return ResolvePositive(resolved.Configured?.MaxLength)
                ?? ResolvePositive(resolved.Default?.MaxLength);
        }

        /// <inheritdoc />
        public int ResolverMaxLengthOrDefault(string nombreCampo, int defaultMaxLength)
        {
            return ResolverMaxLengthFuncional(nombreCampo) ?? defaultMaxLength;
        }

        private ResolvedCampoFijo ResolveEntry(string? nombreCampo)
        {
            var raw = nombreCampo?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new ResolvedCampoFijo(null, null, null);
            }

            var configured = _options?.CurrentValue ?? [];
            var canonical = FindCanonical(raw, configured) ?? FindCanonical(raw, Defaults);
            if (canonical == null)
            {
                return new ResolvedCampoFijo(null, null, null);
            }

            configured.TryGetValue(canonical, out var configuredEntry);
            Defaults.TryGetValue(canonical, out var defaultEntry);
            return new ResolvedCampoFijo(canonical, configuredEntry, defaultEntry);
        }

        private static string? FindCanonical(
            string raw,
            IReadOnlyDictionary<string, RadicacionCampoFijoOptions> source)
        {
            foreach (var item in source)
            {
                if (string.Equals(item.Key, raw, StringComparison.OrdinalIgnoreCase))
                {
                    return item.Key;
                }

                if (item.Value.Equivalentes.Any(x =>
                        string.Equals(x?.Trim(), raw, StringComparison.OrdinalIgnoreCase)))
                {
                    return item.Key;
                }
            }

            return null;
        }

        private static int? ResolvePositive(int? value)
        {
            return value.HasValue && value.Value > 0 ? value.Value : null;
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            return values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim() ?? string.Empty;
        }

        private sealed record ResolvedCampoFijo(
            string? CanonicalName,
            RadicacionCampoFijoOptions? Configured,
            RadicacionCampoFijoOptions? Default);
    }
}

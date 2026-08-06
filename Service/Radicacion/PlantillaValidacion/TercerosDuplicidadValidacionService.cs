using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.Models.Models.Radicacion.PlantillaValidacion;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
using MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
    public interface ITercerosDuplicidadValidacionService
    {
        Task<TercerosDuplicidadEvaluacionResult> EvaluarAsync(
            long idPlantillaValidacion,
            string nombrePlantillaValidacion,
            string campoPrimaryKey,
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string defaultDbAlias,
            int? excluirIdRegistro,
            IReadOnlyCollection<string>? camposModificados,
            string requestId);
        Task<TercerosDuplicidadEvaluacionResult> EvaluarAsync(
            long idPlantillaValidacion,
            string nombrePlantillaValidacion,
            string campoPrimaryKey,
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string defaultDbAlias,
            int? excluirIdRegistro,
            IReadOnlyCollection<string>? camposConfirmados,
            string requestId);
    }

    public sealed class TercerosDuplicidadValidacionService : ITercerosDuplicidadValidacionService
    {
        private static readonly HashSet<string> EvaluatedActions = new(StringComparer.OrdinalIgnoreCase)
        {
            "BLOQUEAR",
            "ADVERTIR",
            "PERMITIR_CON_CONFIRMACION"
        };

        private readonly ITercerosDuplicidadReglasRepository _repository;

        public TercerosDuplicidadValidacionService(ITercerosDuplicidadReglasRepository repository)
        {
            _repository = repository;
        }

        public async Task<TercerosDuplicidadEvaluacionResult> EvaluarAsync(
            long idPlantillaValidacion,
            string nombrePlantillaValidacion,
            string campoPrimaryKey,
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string defaultDbAlias,
            int? excluirIdRegistro,
            IReadOnlyCollection<string>? camposModificados,
            string requestId)
        {
            var reglasResult = await _repository.ObtenerReglasActivasAsync(
                idPlantillaValidacion,
                defaultDbAlias,
                requestId);

            if (!reglasResult.Success)
            {
                return TercerosDuplicidadEvaluacionResult.Error(
                    TercerosPlantillaValidacionErrorCatalog.DuplicidadEvaluacionError,
                    reglasResult.ErrorMessage ?? reglasResult.Message);
            }

            var reglas = reglasResult.Data ?? Array.Empty<TerceroReglaDuplicidad>();
            if (reglas.Count == 0)
            {
                return TercerosDuplicidadEvaluacionResult.Ok();
            }

            var metadataByField = metadata
                .Where(x => !string.IsNullOrWhiteSpace(x.Nombre_Campo))
                .ToDictionary(x => x.Nombre_Campo.Trim(), StringComparer.OrdinalIgnoreCase);
            var modifiedFields = camposModificados == null
                ? null
                : new HashSet<string>(
                    camposModificados.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()),
                    StringComparer.OrdinalIgnoreCase);

            var applicableRules = new List<TerceroReglaDuplicidad>();
            foreach (var regla in reglas.OrderBy(x => x.Prioridad).ThenBy(x => x.IdReglaDuplicidad))
            {
                if (regla.Campos.Count == 0)
                {
                    continue;
                }

                foreach (var campoRegla in regla.Campos)
                {
                    if (!metadataByField.TryGetValue(campoRegla.NombreCampo, out var campoMetadata))
                    {
                        return TercerosDuplicidadEvaluacionResult.Error(
                            TercerosPlantillaValidacionErrorCatalog.DuplicidadReglasConfigInvalida,
                            $"La regla {regla.CodigoRegla} referencia un campo que no pertenece a la plantilla.");
                    }

                    if (campoRegla.RequiereUnicoCampo == 1 && campoMetadata.Unico_campo != 1)
                    {
                        continue;
                    }
                }

                if (regla.Campos.Any(campoRegla =>
                    campoRegla.RequiereUnicoCampo == 1 &&
                    metadataByField.TryGetValue(campoRegla.NombreCampo, out var campoMetadata) &&
                    campoMetadata.Unico_campo != 1))
                {
                    continue;
                }

                if (modifiedFields != null &&
                    !regla.Campos.Any(campoRegla => modifiedFields.Contains(campoRegla.NombreCampo)))
                {
                    continue;
                }

                var hasAllValues = regla.Campos.All(campo =>
                    campos.TryGetValue(campo.NombreCampo, out var value) &&
                    !IsNullOrWhiteSpace(value));

                if (hasAllValues)
                {
                    applicableRules.Add(regla);
                }
            }

            if (applicableRules.Count == 0)
            {
                return TercerosDuplicidadEvaluacionResult.Ok();
            }

            var consultaCampos = applicableRules
                .SelectMany(x => x.Campos)
                .Select(x => x.NombreCampo)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(x => campos.ContainsKey(x))
                .Select(x => new TerceroDuplicidadConsultaCampo
                {
                    NombreCampo = x,
                    Valor = campos[x]
                })
                .ToList();

            var candidatosResult = await _repository.BuscarCandidatosAsync(
                nombrePlantillaValidacion,
                campoPrimaryKey,
                metadata,
                consultaCampos,
                defaultDbAlias,
                excluirIdRegistro,
                requestId);

            if (!candidatosResult.Success)
            {
                return TercerosDuplicidadEvaluacionResult.Error(
                    TercerosPlantillaValidacionErrorCatalog.DuplicidadEvaluacionError,
                    candidatosResult.ErrorMessage ?? candidatosResult.Message);
            }

            var candidatos = candidatosResult.Data ?? Array.Empty<TerceroDuplicidadCandidateRow>();
            foreach (var regla in applicableRules)
            {
                foreach (var candidato in candidatos)
                {
                    if (RuleMatches(regla, campos, candidato))
                    {
                        var response = BuildDuplicidad(regla, campos, candidato);
                        var code = ResolveBusinessCode(regla);

                        return TercerosDuplicidadEvaluacionResult.Duplicated(code, response);
                    }
                }
            }

            return TercerosDuplicidadEvaluacionResult.Ok();
        }

        public Task<TercerosDuplicidadEvaluacionResult> EvaluarAsync(
            long idPlantillaValidacion,
            string nombrePlantillaValidacion,
            string campoPrimaryKey,
            IReadOnlyDictionary<string, object?> campos,
            IReadOnlyCollection<CAMPOS_PLANTILLA_VALIDACION_PQR> metadata,
            string defaultDbAlias,
            int? excluirIdRegistro,
            IReadOnlyCollection<string>? camposConfirmados,
            string requestId)
        {
            return EvaluarAsync(
                idPlantillaValidacion,
                nombrePlantillaValidacion,
                campoPrimaryKey,
                campos,
                metadata,
                defaultDbAlias,
                excluirIdRegistro,
                requestId);
        }

        private static string ResolveBusinessCode(TerceroReglaDuplicidad regla)
        {
            if (string.Equals(regla.Accion, "BLOQUEAR", StringComparison.OrdinalIgnoreCase))
            {
                return TercerosPlantillaValidacionErrorCatalog.DuplicidadDetectada;
            }

            if (EsHomonimiaConfirmable(regla))
            {
                return TercerosPlantillaValidacionErrorCatalog.HomonimiaRequiereRevision;
            }

            return TercerosPlantillaValidacionErrorCatalog.DuplicidadCandidatoRequiereRevision;
        }

        private static bool EsHomonimiaConfirmable(TerceroReglaDuplicidad regla)
        {
            return string.Equals(regla.TipoRegla, "HOMONIMIA", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(regla.Accion, "PERMITIR_CON_CONFIRMACION", StringComparison.OrdinalIgnoreCase);
        }

        private static bool RuleMatches(
            TerceroReglaDuplicidad regla,
            IReadOnlyDictionary<string, object?> campos,
            TerceroDuplicidadCandidateRow candidato)
        {
            foreach (var campoRegla in regla.Campos)
            {
                var requestValue = campos.TryGetValue(campoRegla.NombreCampo, out var requestRaw)
                    ? Normalize(requestRaw, campoRegla.CodigoNormalizador)
                    : string.Empty;

                var candidateValue = candidato.Valores.TryGetValue(campoRegla.NombreCampo, out var candidateRaw)
                    ? Normalize(candidateRaw, campoRegla.CodigoNormalizador)
                    : string.Empty;

                if (!Compare(requestValue, candidateValue, campoRegla.CodigoComparador))
                {
                    return false;
                }
            }

            return true;
        }

        private static TerceroDuplicidadResultadoDto BuildDuplicidad(
            TerceroReglaDuplicidad regla,
            IReadOnlyDictionary<string, object?> campos,
            TerceroDuplicidadCandidateRow candidato)
        {
            return new TerceroDuplicidadResultadoDto
            {
                CodigoRegla = regla.CodigoRegla,
                NombreRegla = regla.NombreRegla,
                Accion = regla.Accion,
                Comparador = string.Join("+", regla.Campos.Select(x => x.CodigoComparador).Distinct(StringComparer.OrdinalIgnoreCase)),
                Campos = regla.Campos
                    .Select(campo => new TerceroDuplicidadCampoDto
                    {
                        NombreCampo = campo.NombreCampo,
                        Normalizador = campo.CodigoNormalizador,
                        ValorNormalizado = campos.TryGetValue(campo.NombreCampo, out var value)
                            ? Normalize(value, campo.CodigoNormalizador)
                            : string.Empty,
                        RequiereUnicoCampo = campo.RequiereUnicoCampo == 1
                    })
                    .ToList(),
                Candidatos = new List<TerceroDuplicidadCandidatoDto>
                {
                    new()
                    {
                        IdRegistro = candidato.IdRegistro,
                        Texto = string.Join(" | ", candidato.Valores.Values.Select(x => x?.ToString()?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x))),
                        Valores = new Dictionary<string, object?>(candidato.Valores, StringComparer.OrdinalIgnoreCase)
                    }
                }
            };
        }

        private static bool Compare(string left, string right, string comparador)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            return (comparador ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "TOKENS" => SortTokens(left) == SortTokens(right),
                "BASE_IGUAL" => left == right,
                _ => left == right
            };
        }

        private static string Normalize(object? value, string normalizador)
        {
            var text = value?.ToString()?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            return (normalizador ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "EMAIL" => text.Trim().ToLowerInvariant(),
                "DOCUMENTO_COLOMBIA" => DigitsOnly(text),
                "NIT_BASE_DV" => NormalizeNitBase(text),
                "NOMBRE_TERCERO" => NormalizeName(text, removeLegalSuffix: false),
                "NOMBRE_SIN_SUFIJO_JURIDICO" => NormalizeName(text, removeLegalSuffix: true),
                _ => NormalizeBasicText(text)
            };
        }

        private static string NormalizeNitBase(string value)
        {
            var digits = DigitsOnly(value);
            return Regex.IsMatch(value, @"-\s*\d\s*$") && digits.Length > 1
                ? digits[..^1]
                : digits;
        }

        private static string NormalizeName(string value, bool removeLegalSuffix)
        {
            var text = NormalizeBasicText(value);
            if (!removeLegalSuffix)
            {
                return text;
            }

            var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SA",
                "SAS",
                "LTDA",
                "LTD",
                "ESP",
                "E.S.P",
                "INC",
                "CIA",
                "COMPANIA",
                "EMPRESA"
            };

            var tokens = RemoveLegalSuffixTokenSequences(
                text.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                blocked);

            return string.Join(" ", tokens);
        }

        private static string[] RemoveLegalSuffixTokenSequences(
            string[] tokens,
            ISet<string> blocked)
        {
            var filtered = new List<string>();
            for (var index = 0; index < tokens.Length; index++)
            {
                var token = tokens[index];
                var next = index + 1 < tokens.Length ? tokens[index + 1] : string.Empty;
                var afterNext = index + 2 < tokens.Length ? tokens[index + 2] : string.Empty;

                if (blocked.Contains(token))
                {
                    continue;
                }

                if (string.Equals(token, "S", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(next, "A", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(afterNext, "S", StringComparison.OrdinalIgnoreCase))
                    {
                        index += 2;
                    }
                    else
                    {
                        index += 1;
                    }

                    continue;
                }

                if (string.Equals(token, "E", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(next, "S", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(afterNext, "P", StringComparison.OrdinalIgnoreCase))
                {
                    index += 2;
                    continue;
                }

                filtered.Add(token);
            }

            return filtered.ToArray();
        }

        private static string NormalizeBasicText(string value)
        {
            var withoutDiacritics = RemoveDiacritics(value).ToUpperInvariant();
            var alnum = Regex.Replace(withoutDiacritics, @"[^A-Z0-9]+", " ");
            return Regex.Replace(alnum, @"\s+", " ").Trim();
        }

        private static string DigitsOnly(string value)
        {
            return Regex.Replace(value, @"\D+", string.Empty);
        }

        private static string SortTokens(string value)
        {
            return string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal));
        }

        private static string RemoveDiacritics(string value)
        {
            var normalized = value.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(normalized.Length);

            foreach (var character in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(character);
                }
            }

            return builder.ToString().Normalize(NormalizationForm.FormC);
        }

        private static bool IsNullOrWhiteSpace(object? value)
        {
            return string.IsNullOrWhiteSpace(value?.ToString());
        }
    }

    public sealed class TercerosDuplicidadEvaluacionResult
    {
        public bool Success { get; private init; }
        public string? ErrorCode { get; private init; }
        public string? ErrorMessage { get; private init; }
        public TerceroDuplicidadResultadoDto? Duplicidad { get; private init; }

        public static TercerosDuplicidadEvaluacionResult Ok()
        {
            return new TercerosDuplicidadEvaluacionResult { Success = true };
        }

        public static TercerosDuplicidadEvaluacionResult Error(string code, string? message)
        {
            return new TercerosDuplicidadEvaluacionResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }

        public static TercerosDuplicidadEvaluacionResult Duplicated(string code, TerceroDuplicidadResultadoDto duplicidad)
        {
            return new TercerosDuplicidadEvaluacionResult
            {
                Success = false,
                ErrorCode = code,
                Duplicidad = duplicidad,
                ErrorMessage = duplicidad.NombreRegla
            };
        }
    }
}

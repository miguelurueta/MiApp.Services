using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.Core;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceInitialContentEditor
    {
        Task<AppResponses<EditorInitialContentResponseDto?>> GetInitialContentAsync(long idTareaWf, string contextCode, long entityId, string defaultDbAlias, long? templateDefinitionId = null, string? templateCode = null);
    }

    public sealed class ServiceInitialContentEditor : IServiceInitialContentEditor
    {
        private static readonly Regex TokenRegex = new(@"\{\{(?<name>[A-Za-z0-9_]+)\}\}", RegexOptions.Compiled);

        private readonly IServiceSolicitaEstructuraRespuesta _estructuraService;
        private readonly ISolicitaEditorContextDefinitionRepository _contextCatalog;
        private readonly ITemplateDefinitionsRepository _templatesRepo;
        private readonly ITemplateTokensRepository _tokensRepo;
        private readonly ITemplateContextRulesRepository _templateRulesRepo;

        public ServiceInitialContentEditor(
            IServiceSolicitaEstructuraRespuesta estructuraService,
            ISolicitaEditorContextDefinitionRepository contextCatalog,
            ITemplateDefinitionsRepository templatesRepo,
            ITemplateTokensRepository tokensRepo,
            ITemplateContextRulesRepository templateRulesRepo)
        {
            _estructuraService = estructuraService;
            _contextCatalog = contextCatalog;
            _templatesRepo = templatesRepo;
            _tokensRepo = tokensRepo;
            _templateRulesRepo = templateRulesRepo;
        }

        public async Task<AppResponses<EditorInitialContentResponseDto?>> GetInitialContentAsync(long idTareaWf, string contextCode, long entityId, string defaultDbAlias, long? templateDefinitionId = null, string? templateCode = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                if (idTareaWf <= 0) return Validation("idTareaWf", "IdTareaWf requerido");
                if (string.IsNullOrWhiteSpace(contextCode)) return Validation("contextCode", "ContextCode requerido");
                if (entityId <= 0) return Validation("entityId", "EntityId requerido");

                var alias = defaultDbAlias.Trim();
                var normalizedContextCode = contextCode.Trim().ToUpperInvariant();
                var normalizedTemplateCode = string.IsNullOrWhiteSpace(templateCode)
                    ? null
                    : templateCode.Trim().ToUpperInvariant();

                // Validar ContextCode activo (catálogo)
                var ctxDef = await _contextCatalog.SolicitaPorContextCodeAsync(normalizedContextCode, alias);
                if (ctxDef == null || !ctxDef.success || ctxDef.data == null)
                {
                    return new AppResponses<EditorInitialContentResponseDto?>
                    {
                        success = false,
                        message = ctxDef?.message ?? "ContextCode no existe o está inactivo",
                        data = null,
                        errors = ctxDef?.errors ?? [new AppError { Type = "Validation", Field = "contextCode", Message = "ContextCode no existe o está inactivo" }]
                    };
                }

                // Selección de plantilla (orden de prioridad):
                // 1) templateDefinitionId (más preciso y estable)
                // 2) templateCode (override explícito por código)
                // 3) Regla por contexto: ra_editor_template_context_rules (priority_order)
                // 4) No fallback implícito: si no hay regla, se retorna Validation (evita "primera activa").
                AppResponses<TemplateDefinitionDto?> defRes;
                if (templateDefinitionId.HasValue && templateDefinitionId.Value > 0)
                {
                    defRes = await _templatesRepo.GetDefinitionByIdAsync(templateDefinitionId.Value, alias);
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(normalizedTemplateCode))
                    {
                        defRes = await _templatesRepo.GetDefinitionByCodeAsync(normalizedTemplateCode, alias);
                    }
                    else
                    {
                        var rule = await _templateRulesRepo.TryGetTemplateDefinitionIdForContextAsync(ctxDef.data.ContextDefinitionId, alias);
                        if (rule == null || !rule.success)
                        {
                            return new AppResponses<EditorInitialContentResponseDto?>
                            {
                                success = false,
                                message = rule?.message ?? "Error resolviendo plantilla por contexto",
                                data = null,
                                errors = rule?.errors ?? []
                            };
                        }

                        if (!rule.data.HasValue || rule.data.Value <= 0)
                        {
                            return new AppResponses<EditorInitialContentResponseDto?>
                            {
                                success = false,
                                message = "No hay plantilla configurada para el ContextCode",
                                data = null,
                                errors = [new AppError { Type = "Validation", Field = "contextCode", Message = $"No existe regla activa en ra_editor_template_context_rules para contextCode={normalizedContextCode}" }]
                            };
                        }

                        defRes = await _templatesRepo.GetDefinitionByIdAsync(rule.data.Value, alias);
                    }
                }
                if (defRes == null || !defRes.success)
                {
                    return new AppResponses<EditorInitialContentResponseDto?> { success = false, message = defRes?.message ?? "Error consultando plantilla", data = null, errors = defRes?.errors ?? [] };
                }

                if (defRes.data == null)
                {
                    return new AppResponses<EditorInitialContentResponseDto?>
                    {
                        success = false,
                        message = "Plantilla no encontrada para el ContextCode",
                        data = null,
                        errors = [new AppError { Type = "Validation", Field = "templateDefinitionId", Message = "Plantilla no encontrada" }]
                    };
                }

                // Obtener versiones y elegir vigente (por definition_id)
                var versionsRes = await _templatesRepo.GetVersionsByDefinitionIdAsync(defRes.data.TemplateDefinitionId, alias);
                if (versionsRes == null || !versionsRes.success)
                {
                    return new AppResponses<EditorInitialContentResponseDto?> { success = false, message = versionsRes?.message ?? "Error consultando versiones", data = null, errors = versionsRes?.errors ?? [] };
                }

                var versions = versionsRes.data?.ToList() ?? new List<TemplateVersionDto>();
                var chosen = versions
                    .Where(v => v.IsActive)
                    .OrderByDescending(v => v.IsPublished)
                    .ThenByDescending(v => v.VersionNumber)
                    .ThenByDescending(v => v.TemplateVersionId)
                    .FirstOrDefault();

                if (chosen == null)
                {
                    return new AppResponses<EditorInitialContentResponseDto?>
                    {
                        success = false,
                        message = "No existe versión activa para la plantilla",
                        data = null,
                        errors = [new AppError { Type = "Validation", Field = "templateVersion", Message = "No hay versiones activas" }]
                    };
                }

                // Consultar catálogo de tokens configurados para la definición seleccionada
                var tokensRes = await _tokensRepo.GetTokensByDefinitionIdAsync(defRes.data.TemplateDefinitionId, alias);
                if (tokensRes == null || !tokensRes.success)
                {
                    return new AppResponses<EditorInitialContentResponseDto?>
                    {
                        success = false,
                        message = tokensRes?.message ?? "Error consultando tokens de plantilla",
                        data = null,
                        errors = tokensRes?.errors ?? []
                    };
                }

                var tokenCatalog = (tokensRes.data ?? Array.Empty<TemplateTokenDto>())
                    .Where(t => !string.IsNullOrWhiteSpace(t.TokenCode))
                    .GroupBy(t => t.TokenCode.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                // Consultar estructura del negocio
                var estructura = await _estructuraService.SolicitaEstructuraRespuestaIdTareaAsync(idTareaWf, alias);
                if (estructura == null || !estructura.success)
                {
                    return new AppResponses<EditorInitialContentResponseDto?> { success = false, message = estructura?.message ?? "Error consultando estructura", data = null, errors = estructura?.errors ?? [] };
                }

                var row = estructura.data?.FirstOrDefault();
                var tokenMap = row == null ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) : BuildTokenMapFromObject(row);

                var templateHtml = chosen.TemplateHtml;
                var tokensInTemplate = ExtractTokens(templateHtml);

                var resolved = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                var missing = new List<string>();

                foreach (var tokenCode in tokensInTemplate.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!tokenCatalog.TryGetValue(tokenCode, out var tokenDef) || tokenDef == null)
                    {
                        // Token presente en el HTML pero no configurado en catálogo => se considera faltante.
                        missing.Add(tokenCode);
                        continue;
                    }

                    var value = ResolveTokenValue(tokenDef, tokenMap);
                    resolved[tokenCode] = value;

                    if (tokenDef.IsRequired && string.IsNullOrWhiteSpace(value))
                    {
                        missing.Add(tokenCode);
                    }
                }

                if (missing.Count > 0)
                {
                    return new AppResponses<EditorInitialContentResponseDto?>
                    {
                        success = false,
                        message = "Faltan tokens requeridos para hidratar la plantilla",
                        data = null,
                        errors = [new AppError { Type = "Validation", Field = "tokens", Message = "Faltantes: " + string.Join(",", missing) }]
                    };
                }

                var rendered = TokenRegex.Replace(templateHtml, m =>
                {
                    var name = m.Groups["name"].Value;
                    return resolved.TryGetValue(name, out var value) ? (value ?? string.Empty) : string.Empty;
                });

                var response = new EditorInitialContentResponseDto
                {
                    IdTareaWf = idTareaWf,
                    EntityId = entityId,
                    ContextCode = normalizedContextCode,
                    TemplateDefinitionId = defRes.data.TemplateDefinitionId,
                    TemplateCode = defRes.data.TemplateCode,
                    TemplateVersion = chosen.VersionNumber,
                    HtmlInicial = rendered,
                    TokensResueltos = resolved
                };

                return new AppResponses<EditorInitialContentResponseDto?> { success = true, message = "OK", data = response, errors = [] };
            }
            catch (Exception ex)
            {
                return new AppResponses<EditorInitialContentResponseDto?>
                {
                    success = false,
                    message = "Inconsistencia generando contenido inicial: " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "initial-content", Message = ex.Message }]
                };
            }
        }

        private static IReadOnlyCollection<string> ExtractTokens(string html)
        {
            return TokenRegex.Matches(html)
                .Select(m => m.Groups["name"].Value)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static Dictionary<string, string?> BuildTokenMapFromObject(object row)
        {
            var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in row.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                object? val = null;
                try { val = p.GetValue(row); } catch { }

                dict[p.Name] = val?.ToString();
            }

            return dict;
        }

        private static string? ResolveTokenValue(TemplateTokenDto tokenDef, Dictionary<string, string?> apiMap)
        {
            var sourceType = (tokenDef.SourceType ?? string.Empty).Trim().ToLowerInvariant();
            var key = (tokenDef.SourceKey ?? string.Empty).Trim();

            if (sourceType == "respuesta_api")
            {
                if (apiMap.TryGetValue(key, out var v)) return v;
                if (apiMap.TryGetValue(tokenDef.TokenCode, out v)) return v;
                return tokenDef.DefaultValue;
            }

            if (sourceType == "static")
            {
                return tokenDef.DefaultValue;
            }

            if (sourceType == "editable")
            {
                return tokenDef.DefaultValue ?? string.Empty;
            }

            if (sourceType == "system")
            {
                if (key.Equals("FechaActual", StringComparison.OrdinalIgnoreCase))
                {
                    return DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("es-CO"));
                }

                return tokenDef.DefaultValue;
            }

            if (!string.IsNullOrWhiteSpace(key) && apiMap.TryGetValue(key, out var any)) return any;
            if (apiMap.TryGetValue(tokenDef.TokenCode, out any)) return any;
            return tokenDef.DefaultValue;
        }

        private static AppResponses<EditorInitialContentResponseDto?> Validation(string field, string message)
            => new AppResponses<EditorInitialContentResponseDto?> { success = false, message = message, data = null, errors = [new AppError { Type = "Validation", Field = field, Message = message }] };
    }
}



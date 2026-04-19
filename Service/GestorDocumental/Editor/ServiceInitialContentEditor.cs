using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using MiApp.Services.Service.GestorDocumental;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceInitialContentEditor
    {
        Task<AppResponses<EditorInitialContentResponseDto?>> GetInitialContentAsync(long idTareaWf, string contextCode, long entityId, string defaultDbAlias);
    }

    public sealed class ServiceInitialContentEditor : IServiceInitialContentEditor
    {
        private static readonly Regex TokenRegex = new(@"\{\{(?<name>[A-Za-z0-9_]+)\}\}", RegexOptions.Compiled);

        private readonly IServiceSolicitaEstructuraRespuesta _estructuraService;
        private readonly ISolicitaEditorContextDefinitionRepository _contextCatalog;
        private readonly ITemplateDefinitionsRepository _templatesRepo;

        public ServiceInitialContentEditor(
            IServiceSolicitaEstructuraRespuesta estructuraService,
            ISolicitaEditorContextDefinitionRepository contextCatalog,
            ITemplateDefinitionsRepository templatesRepo)
        {
            _estructuraService = estructuraService;
            _contextCatalog = contextCatalog;
            _templatesRepo = templatesRepo;
        }

        public async Task<AppResponses<EditorInitialContentResponseDto?>> GetInitialContentAsync(long idTareaWf, string contextCode, long entityId, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                if (idTareaWf <= 0) return Validation("idTareaWf", "IdTareaWf requerido");
                if (string.IsNullOrWhiteSpace(contextCode)) return Validation("contextCode", "ContextCode requerido");
                if (entityId <= 0) return Validation("entityId", "EntityId requerido");

                var alias = defaultDbAlias.Trim();
                var normalizedContextCode = contextCode.Trim().ToUpperInvariant();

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

                // Selección de plantilla (MVP): templateCode == contextCode
                var templateCode = normalizedContextCode;

                // Obtener definición
                var defRes = await _templatesRepo.GetDefinitionByCodeAsync(templateCode, alias);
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
                        errors = [new AppError { Type = "Validation", Field = "templateCode", Message = "No existe plantilla para templateCode=" + templateCode }]
                    };
                }

                // Obtener versiones y elegir vigente
                var versionsRes = await _templatesRepo.GetVersionsByCodeAsync(templateCode, alias);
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

                var missing = tokensInTemplate
                    .Where(t => !tokenMap.ContainsKey(t) || string.IsNullOrWhiteSpace(tokenMap[t]))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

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
                    return tokenMap.TryGetValue(name, out var value) ? (value ?? string.Empty) : string.Empty;
                });

                var response = new EditorInitialContentResponseDto
                {
                    IdTareaWf = idTareaWf,
                    EntityId = entityId,
                    ContextCode = normalizedContextCode,
                    TemplateCode = templateCode,
                    TemplateVersion = chosen.VersionNumber,
                    HtmlInicial = rendered,
                    TokensResueltos = tokenMap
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

        private static AppResponses<EditorInitialContentResponseDto?> Validation(string field, string message)
            => new AppResponses<EditorInitialContentResponseDto?> { success = false, message = message, data = null, errors = [new AppError { Type = "Validation", Field = field, Message = message }] };
    }
}

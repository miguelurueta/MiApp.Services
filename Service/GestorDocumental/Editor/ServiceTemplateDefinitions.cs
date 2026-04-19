using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceTemplateDefinitions
    {
        Task<AppResponses<TemplateDefinitionDto?>> CreateDefinitionAsync(CreateTemplateDefinitionDto request, string defaultDbAlias);
        Task<AppResponses<TemplateVersionDto?>> CreateVersionAsync(CreateTemplateVersionDto request, string defaultDbAlias);
        Task<AppResponses<TemplateDefinitionDetailDto?>> GetDefinitionDetailAsync(string templateCode, string defaultDbAlias);
    }

    public sealed class ServiceTemplateDefinitions : IServiceTemplateDefinitions
    {
        private readonly ITemplateDefinitionsRepository _repo;

        public ServiceTemplateDefinitions(ITemplateDefinitionsRepository repo)
        {
            _repo = repo;
        }

        public async Task<AppResponses<TemplateDefinitionDto?>> CreateDefinitionAsync(CreateTemplateDefinitionDto request, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return ValidationDef("defaultDbAlias", "DefaultDbAlias requerido");
                if (request == null) return ValidationDef("request", "Request requerido");
                if (string.IsNullOrWhiteSpace(request.TemplateCode)) return ValidationDef("templateCode", "TemplateCode requerido");
                if (string.IsNullOrWhiteSpace(request.TemplateName)) return ValidationDef("templateName", "TemplateName requerido");

                request.TemplateCode = request.TemplateCode.Trim();
                request.TemplateName = request.TemplateName.Trim();
                request.ModuleName = string.IsNullOrWhiteSpace(request.ModuleName) ? null : request.ModuleName.Trim();
                request.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

                return await _repo.CreateDefinitionAsync(request, defaultDbAlias.Trim());
            }
            catch (Exception ex)
            {
                return new AppResponses<TemplateDefinitionDto?>
                {
                    success = false,
                    message = "Inconsistencia general creando plantilla: " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "templateCode", Message = ex.Message }]
                };
            }
        }

        public async Task<AppResponses<TemplateVersionDto?>> CreateVersionAsync(CreateTemplateVersionDto request, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return ValidationVer("defaultDbAlias", "DefaultDbAlias requerido");
                if (request == null) return ValidationVer("request", "Request requerido");
                if (string.IsNullOrWhiteSpace(request.TemplateCode)) return ValidationVer("templateCode", "TemplateCode requerido");
                if (request.VersionNumber <= 0) return ValidationVer("versionNumber", "VersionNumber requerido");
                if (string.IsNullOrWhiteSpace(request.TemplateHtml)) return ValidationVer("templateHtml", "TemplateHtml requerido");

                var alias = defaultDbAlias.Trim();
                var code = request.TemplateCode.Trim().ToUpperInvariant();

                var defRes = await _repo.GetDefinitionByCodeAsync(code, alias);
                if (defRes == null || !defRes.success || defRes.data == null)
                {
                    return new AppResponses<TemplateVersionDto?>
                    {
                        success = false,
                        message = defRes?.message ?? "Plantilla no encontrada",
                        data = null,
                        errors = defRes?.errors ?? [new AppError { Type = "Validation", Field = "templateCode", Message = "Plantilla no encontrada" }]
                    };
                }

                request.TemplateCode = code;
                return await _repo.CreateVersionAsync(defRes.data.TemplateDefinitionId, request, alias);
            }
            catch (Exception ex)
            {
                return new AppResponses<TemplateVersionDto?>
                {
                    success = false,
                    message = "Inconsistencia general creando versión: " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "templateCode", Message = ex.Message }]
                };
            }
        }

        public async Task<AppResponses<TemplateDefinitionDetailDto?>> GetDefinitionDetailAsync(string templateCode, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return ValidationDetail("defaultDbAlias", "DefaultDbAlias requerido");
                if (string.IsNullOrWhiteSpace(templateCode)) return ValidationDetail("templateCode", "TemplateCode requerido");

                var alias = defaultDbAlias.Trim();
                var code = templateCode.Trim().ToUpperInvariant();

                var defRes = await _repo.GetDefinitionByCodeAsync(code, alias);
                if (defRes == null || !defRes.success)
                {
                    return new AppResponses<TemplateDefinitionDetailDto?> { success = false, message = defRes?.message ?? "Error consultando plantilla", data = null, errors = defRes?.errors ?? [] };
                }

                if (defRes.data == null)
                {
                    return new AppResponses<TemplateDefinitionDetailDto?> { success = true, message = "Sin resultados", data = null, errors = [] };
                }

                var versionsRes = await _repo.GetVersionsByCodeAsync(code, alias);
                if (versionsRes == null || !versionsRes.success)
                {
                    return new AppResponses<TemplateDefinitionDetailDto?> { success = false, message = versionsRes?.message ?? "Error consultando versiones", data = null, errors = versionsRes?.errors ?? [] };
                }

                var detail = new TemplateDefinitionDetailDto
                {
                    Definition = defRes.data,
                    Versions = versionsRes.data ?? Array.Empty<TemplateVersionDto>()
                };

                return new AppResponses<TemplateDefinitionDetailDto?> { success = true, message = "OK", data = detail, errors = [] };
            }
            catch (Exception ex)
            {
                return new AppResponses<TemplateDefinitionDetailDto?>
                {
                    success = false,
                    message = "Inconsistencia general consultando plantillas: " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "templateCode", Message = ex.Message }]
                };
            }
        }

        private static AppResponses<TemplateDefinitionDto?> ValidationDef(string field, string message)
            => new AppResponses<TemplateDefinitionDto?> { success = false, message = message, data = null, errors = [new AppError { Type = "Validation", Field = field, Message = message }] };

        private static AppResponses<TemplateVersionDto?> ValidationVer(string field, string message)
            => new AppResponses<TemplateVersionDto?> { success = false, message = message, data = null, errors = [new AppError { Type = "Validation", Field = field, Message = message }] };

        private static AppResponses<TemplateDefinitionDetailDto?> ValidationDetail(string field, string message)
            => new AppResponses<TemplateDefinitionDetailDto?> { success = false, message = message, data = null, errors = [new AppError { Type = "Validation", Field = field, Message = message }] };
    }
}

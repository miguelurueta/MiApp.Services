using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceFullSaveEditorDocument
    {
        Task<AppResponses<RaEditorDocument?>> FullSaveAsync(FullSaveEditorDocumentRequestDto request, string defaultDbAlias);
    }

    public sealed class ServiceFullSaveEditorDocument : IServiceFullSaveEditorDocument
    {
        private readonly IGuardaEditorDocumentRepository _guardaRepo;
        private readonly ISolicitaEditorContextDefinitionRepository _catalogRepo;
        private readonly IGuardaEditorDocumentContextRepository _contextRepo;
        private readonly ISincronizaEditorDocumentImagesRepository _sincronizaRepo;
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public ServiceFullSaveEditorDocument(
            IGuardaEditorDocumentRepository guardaRepo,
            ISolicitaEditorContextDefinitionRepository catalogRepo,
            IGuardaEditorDocumentContextRepository contextRepo,
            ISincronizaEditorDocumentImagesRepository sincronizaRepo,
            IDbConnectionFactory dbConnectionFactory)
        {
            _guardaRepo = guardaRepo;
            _catalogRepo = catalogRepo;
            _contextRepo = contextRepo;
            _sincronizaRepo = sincronizaRepo;
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<AppResponses<RaEditorDocument?>> FullSaveAsync(FullSaveEditorDocumentRequestDto request, string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "Alias de base de datos requerido");
            if (request == null) return Validation("request", "Request requerido");
            if (string.IsNullOrWhiteSpace(request.DocumentHtml)) return Validation("documentHtml", "Contenido HTML requerido");
            if (string.IsNullOrWhiteSpace(request.ContextCode)) return Validation("contextCode", "ContextCode requerido");
            if (request.EntityId <= 0) return Validation("entityId", "EntityId requerido");
            if (request.ImageUids == null) return Validation("imageUids", "ImageUids requerido");

            IDbConnection? conn = null;
            IDbTransaction? trans = null;
            var pasoActual = "Inicio";

            try
            {
                var alias = defaultDbAlias.Trim();
                var contextCode = NormalizeContextCode(request.ContextCode);
                var imageUids = NormalizeImageUids(request.ImageUids);

                conn = await _dbConnectionFactory.GetOpenConnectionAsync(alias);
                trans = conn.BeginTransaction();

                pasoActual = "Q01: Guardar Documento";
                var guardaResult = await _guardaRepo.GuardaEditorDocumentAsync(
                    new GuardaEditorDocumentRequestDto
                    {
                        DocumentId = request.DocumentId,
                        TemplateId = request.TemplateId,
                        TemplateVersion = request.TemplateVersion,
                        DocumentTitle = request.DocumentTitle,
                        DocumentHtml = request.DocumentHtml,
                        StatusCode = request.StatusCode,
                        CreatedBy = request.CreatedBy,
                        UpdatedBy = request.UpdatedBy
                    },
                    alias,
                    conn,
                    trans
                );

                if (guardaResult == null || !guardaResult.success || guardaResult.data == null)
                {
                    trans.Rollback();
                    return guardaResult ?? Error("fullSave", "Sin respuesta al guardar documento");
                }

                var documentId = guardaResult.data.DocumentId;
                if (documentId <= 0)
                {
                    trans.Rollback();
                    return Error("documentId", "No se obtuvo DocumentId");
                }

                pasoActual = "Q02: Resolver Catálogo de Contexto";
                var defRes = await _catalogRepo.SolicitaPorContextCodeAsync(contextCode, alias, conn, trans);
                if (defRes == null || !defRes.success || defRes.data == null)
                {
                    trans.Rollback();
                    return new AppResponses<RaEditorDocument?>
                    {
                        success = false,
                        message = defRes?.message ?? "ContextCode no existe o está inactivo",
                        data = null,
                        errors = defRes?.errors ?? [new AppError { Type = "Validation", Field = "contextCode", Message = "ContextCode no existe o está inactivo" }]
                    };
                }

                var definition = defRes.data;

                pasoActual = "Q03: Guardar Contexto";
                // Regla mínima: requires_unique_entity (o allow_multiple_documents = false)
                if (definition.RequiresUniqueEntity || !definition.AllowMultipleDocuments)
                {
                    var activeByEntity = await _contextRepo.TryGetActiveByEntityAsync(definition.ContextDefinitionId, request.EntityId, alias, conn, trans);
                    if (activeByEntity == null || !activeByEntity.success)
                    {
                        trans.Rollback();
                        return Error("context", activeByEntity?.message ?? "Error validando unicidad por entidad");
                    }

                    if (activeByEntity.data != null && activeByEntity.data.DocumentId != documentId)
                    {
                        trans.Rollback();
                        return Validation("entityId", "Este EntityId ya tiene un documento asociado para este ContextCode");
                    }
                }

                if (!definition.AllowMultipleContextsPerDocument)
                {
                    var activeByDoc = await _contextRepo.TryGetActiveByDocumentAndDefinitionAsync(documentId, definition.ContextDefinitionId, alias, conn, trans);
                    if (activeByDoc == null || !activeByDoc.success)
                    {
                        trans.Rollback();
                        return Error("context", activeByDoc?.message ?? "Error validando unicidad por documento");
                    }

                    if (activeByDoc.data != null && activeByDoc.data.EntityId != request.EntityId)
                    {
                        trans.Rollback();
                        return Validation("documentId", "Este DocumentId ya tiene un contexto activo para este ContextCode");
                    }
                }

                var ctxRes = await _contextRepo.GuardaEditorDocumentContextAsync(
                    documentId,
                    definition.ContextDefinitionId,
                    request.EntityId,
                    request.CreatedBy,
                    alias,
                    conn,
                    trans);

                if (ctxRes == null || !ctxRes.success || ctxRes.data == null)
                {
                    trans.Rollback();
                    return new AppResponses<RaEditorDocument?>
                    {
                        success = false,
                        message = ctxRes?.message ?? "Fallo guardando contexto",
                        data = null,
                        errors = ctxRes?.errors ?? [new AppError { Type = "Error", Field = "context", Message = "Fallo guardando contexto" }]
                    };
                }

                pasoActual = "Q04: Sincronizar Imágenes";
                var syncResult = await _sincronizaRepo.SincronizaAsync(
                    documentId,
                    imageUids,
                    alias,
                    conn,
                    trans
                );

                if (syncResult == null || !syncResult.success)
                {
                    trans.Rollback();
                    return new AppResponses<RaEditorDocument?>
                    {
                        success = false,
                        message = "Fallo en la sincronización de imágenes: " + (syncResult?.message ?? "Sin detalle"),
                        data = null,
                        errors = syncResult?.errors ?? []
                    };
                }

                trans.Commit();
                return guardaResult;
            }
            catch (Exception ex)
            {
                try { trans?.Rollback(); } catch { }
                return new AppResponses<RaEditorDocument?>
                {
                    success = false,
                    message = "Error atómico en " + pasoActual + ": " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "FullSave", Message = ex.Message }]
                };
            }
            finally
            {
                trans?.Dispose();
                conn?.Dispose();
            }
        }

        private static string NormalizeContextCode(string contextCode)
            => contextCode.Trim().ToUpperInvariant();

        private static IReadOnlyCollection<string> NormalizeImageUids(IEnumerable<string> imageUids)
            => imageUids
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static AppResponses<RaEditorDocument?> Validation(string field, string message)
            => new AppResponses<RaEditorDocument?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Validation", Field = field, Message = message }]
            };

        private static AppResponses<RaEditorDocument?> Error(string field, string message)
            => new AppResponses<RaEditorDocument?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Error", Field = field, Message = message }]
            };
    }
}

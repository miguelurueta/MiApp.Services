using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Data;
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
        private readonly ISincronizaEditorDocumentImagesRepository _sincronizaRepo;
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public ServiceFullSaveEditorDocument(
            IGuardaEditorDocumentRepository guardaRepo,
            ISincronizaEditorDocumentImagesRepository sincronizaRepo,
            IDbConnectionFactory dbConnectionFactory)
        {
            _guardaRepo = guardaRepo;
            _sincronizaRepo = sincronizaRepo;
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<AppResponses<RaEditorDocument?>> FullSaveAsync(FullSaveEditorDocumentRequestDto request, string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Error("defaultDbAlias", "Alias de base de datos requerido");
            if (request == null) return Error("request", "Request requerido");
            if (string.IsNullOrWhiteSpace(request.DocumentHtml)) return Error("documentHtml", "Contenido HTML requerido");

            IDbConnection? conn = null;
            IDbTransaction? trans = null;
            var pasoActual = "Inicio";

            try
            {
                conn = await _dbConnectionFactory.GetOpenConnectionAsync(defaultDbAlias.Trim());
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
                    defaultDbAlias, 
                    conn, 
                    trans
                );

                if (guardaResult == null || !guardaResult.success || guardaResult.data == null)
                {
                    trans.Rollback();
                    return guardaResult;
                }

                pasoActual = "Q02: Sincronizar Imágenes";
                var syncResult = await _sincronizaRepo.SincronizaAsync(
                    guardaResult.data.DocumentId, 
                    request.ImageUids, 
                    defaultDbAlias, 
                    conn, 
                    trans
                );

                if (syncResult == null || !syncResult.success)
                {
                    trans.Rollback();
                    return new AppResponses<RaEditorDocument?>
                    {
                        success = false,
                        message = "Fallo en la sincronización de imágenes: " + syncResult?.message,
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

        private static AppResponses<RaEditorDocument?> Error(string campo, string mensaje) => new AppResponses<RaEditorDocument?> { success = false, message = mensaje, errors = [new AppError { Type = "Validation", Field = campo, Message = mensaje }] };
    }
}

using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;

namespace MiApp.Services.Service.DocumentProcessing.Core;

public sealed record DocumentProcessingErrorDescriptor(string Code, string Message, int HttpStatus);

public static class DocumentProcessingErrorCatalog
{
    public static DocumentProcessingErrorDescriptor Resolve(string code) => code switch {
        "DOCPROC_ALIAS_REQUIRED" => new(code,"Claim defaulalias requerido.",400),
        "DOCPROC_JOB_NOT_FOUND" => new(code,"Job de procesamiento documental no encontrado.",404),
        "DOCPROC_GET_FAILED" => new(code,"No fue posible consultar el job de procesamiento documental.",500),
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}

// Reuse the existing controlled-cause projection and sanitizer. This factory
// preserves the GET's original message/code/status rather than adopting the
// storage endpoint's different technical-message contract.
public static class DocumentProcessingErrorResponseFactory
{
    /// <summary>Conserva el contrato de errores histórico de jobs y delega la proyección segura al mecanismo compartido.</summary>
    /// <typeparam name="T">Tipo de dato del envelope existente.</typeparam>
    /// <param name="code">Código del catálogo histórico de jobs.</param>
    /// <param name="requestId">Correlación de la petición.</param>
    /// <param name="error">Causa interna opcional que no se serializa directamente.</param>
    /// <returns>Respuesta compatible con message/Code/status previos y diagnóstico seguro.</returns>
    /// <remarks>Build conserva su nombre público por compatibilidad con controladores existentes.</remarks>
    public static AppResponses<T> Build<T>(string code,string requestId,Exception? error=null) =>
        CrearErrorDesdeDescriptor<T>(DocumentProcessingErrorCatalog.Resolve(code), requestId, error);

    /// <summary>Reutiliza descriptor, diagnóstico controlado, sanitización y detección de fallos secundarios del módulo.</summary>
    /// <typeparam name="T">Tipo del dato de respuesta.</typeparam>
    /// <param name="descriptor">Descriptor controlado del catálogo de la superficie revisada.</param>
    /// <param name="requestId">Correlación de la petición.</param>
    /// <param name="error">Causa interna opcional, excluida del envelope.</param>
    /// <returns>Envelope de error sin mensajes crudos del proveedor.</returns>
    public static AppResponses<T> CrearErrorDesdeDescriptor<T>(DocumentProcessingErrorDescriptor descriptor, string requestId, Exception? error = null)
    {
        var meta=Metadata(requestId);
        meta.Status="error";
        if(error is not null) {
            var cause=StorageErrorResponseFactory.KnownCause(error);
            meta.Metadata!["TechnicalCode"]=cause.Code;
            meta.Metadata["TechnicalDetail"]=cause.Detail is null?null:StorageErrorResponseFactory.Sanitize(cause.Detail);
            meta.Metadata["SecondaryFailure"]=HasSecondary(error);
        }
        return new(){success=false,message=descriptor.Message,data=default!,meta=meta,
            errors=[new {Code=descriptor.Code,UserMessage=descriptor.Message}]};
    }

    public static AppMeta Metadata(string requestId,DocumentProcessingJobStatus? job=null)
    {
        string? technicalCode=null;string? detail=null;
        var code=job?.Errors.FirstOrDefault()?.Code;
        detail=code switch {
            "OCR_TIMEOUT" or "OCR_JOB_TIMEOUT" or "OCR_PROCESSING_TIMEOUT" or "CTX_HIST_OCR_TIMEOUT" => "La extracción OCR agotó su tiempo de ejecución.",
            "CTX_HIST_OCR_ENGINE_NOT_FOUND" => "El motor OCR configurado no está disponible.",
            "CTX_HIST_OCR_PDF_PROVIDER_REQUIRED" => "El proveedor configurado no permite extraer este PDF.",
            "OFFICE_TIMEOUT" or "OFFICE_JOB_TIMEOUT" => "La extracción Office agotó su tiempo de ejecución.",
            "STORAGE_PROCESSING_ARTIFACT_MISSING" => "El artefacto requerido no está disponible.",
            _ => null
        };
        if(detail is not null)technicalCode=code;
        return new(){RequestId=requestId,Status="success",Metadata=new(){
            ["Stage"]="lookup",["Operation"]="GetJob",["TechnicalCode"]=technicalCode,
            ["TechnicalDetail"]=detail is null?null:StorageErrorResponseFactory.Sanitize(detail),["JobStatus"]=job?.Status
        }};
    }
    private static bool HasSecondary(Exception error)
    {
        for(Exception? current=error;current is not null;current=current.InnerException)
            if(current is DatabaseOperationDiagnosticException database && database.Diagnostic.Secondary.Count>0)return true;
        return false;
    }
}

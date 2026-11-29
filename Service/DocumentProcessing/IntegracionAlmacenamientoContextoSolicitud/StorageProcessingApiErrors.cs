using System.Security;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Catálogo de las rutas storage; utiliza el descriptor y factory existentes de DocumentProcessing.</summary>
public static class StorageProcessingApiErrors
{
    private static readonly IReadOnlyDictionary<string, (string Message, int Status)> Catalog = new Dictionary<string, (string, int)>
    {
        ["STORAGE_PROCESSING_REQUEST_FAILED"] = ("No fue posible completar la operación. Inténtalo nuevamente y, si persiste, comparte el identificador de solicitud.", 500),
        ["STORAGE_PROCESSING_ADMIN_REQUIRED"] = ("No tienes permiso para administrar el procesamiento documental.", 403),
        ["STORAGE_PROCESSING_CLAIMS_REQUIRED"] = ("No se pudo acreditar tu sesión. Vuelve a iniciar sesión.", 400),
        ["STORAGE_PROCESSING_PAUSE_INVALID"] = ("Indica si deseas pausar el procesamiento y envía la revisión actual de la política.", 400),
        ["STORAGE_PROCESSING_POLICY_INVALID"] = ("Revisa el modo, el perfil y los límites de la política.", 400),
        ["STORAGE_PROCESSING_BASE_POLICY_INVALID"] = ("La política base no puede heredar de otro nivel. Selecciona habilitada o deshabilitada.", 400),
        ["STORAGE_PROCESSING_PROFILE_INVALID"] = ("El perfil o motor seleccionado no está disponible o no admite esos límites.", 400),
        ["STORAGE_PROCESSING_REVISION_CONFLICT"] = ("La configuración u operación cambió. Actualiza la información antes de intentarlo nuevamente.", 409),
        ["STORAGE_PROCESSING_OPERATION_CONFLICT"] = ("La clave de repetición ya corresponde a una solicitud diferente. Usa una clave nueva para cambiar la operación.", 409),
        ["STORAGE_PROCESSING_OPERATION_INVALID"] = ("Revisa el identificador, la revisión y los datos de la operación solicitada.", 400),
        ["STORAGE_PROCESSING_OPERATION_NOT_FOUND"] = ("La operación no está disponible en tu ámbito actual.", 404),
        ["STORAGE_PROCESSING_BACKFILL_NOT_FOUND"] = ("El recorrido solicitado no está disponible en tu ámbito actual.", 404),
        ["STORAGE_PROCESSING_BACKFILL_INVALID"] = ("Revisa el gabinete y el tamaño de lote; debe estar entre 1 y 100.", 400),
        ["STORAGE_PROCESSING_BACKFILL_CONFLICT"] = ("Ya existe una solicitud diferente con esa clave de repetición.", 409),
        ["STORAGE_PROCESSING_RETRY_NOT_RECOVERABLE"] = ("Esta extracción no admite el reintento solicitado. Revisa su estado, versión y diagnóstico antes de continuar.", 409),
        ["STORAGE_PROCESSING_INTENT_NOT_FOUND"] = ("La intención no está disponible en tu ámbito actual.", 404),
        ["STORAGE_PROCESSING_INTENT_INVALID"] = ("El identificador de intención no es válido.", 400),
        ["STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE"] = ("El documento o gabinete no está disponible para tu sesión.", 404),
        ["STORAGE_PROCESSING_FILE_NOT_FOUND"] = ("El archivo solicitado no está disponible en la extracción autorizada.", 404),
        ["STORAGE_PROCESSING_QUERY_INVALID"] = ("Revisa el gabinete, los filtros y la consulta; el texto debe tener entre 3 y 200 caracteres.", 400),
        ["STORAGE_PROCESSING_PAGE_INVALID"] = ("Revisa la página y su tamaño; se permiten entre 1 y 100 elementos.", 400),
        ["STORAGE_PROCESSING_QUERY_BUDGET"] = ("La consulta supera el presupuesto permitido. Restringe el documento o reduce el alcance e inténtalo nuevamente.", 400),
        ["STORAGE_PROCESSING_SCOPE_MISSING"] = ("La base no tiene configurado el ámbito de procesamiento documental. Contacta al administrador con el identificador de solicitud.", 500),
        ["STORAGE_PROCESSING_QUERY_CONFIGURATION_INVALID"] = ("La configuración de consulta no está disponible. Contacta al administrador con el identificador de solicitud.", 500),
        ["STORAGE_PROCESSING_CABINET_UNRESOLVED"] = ("El gabinete no está disponible en tu ámbito actual.", 404),
        ["STORAGE_PROCESSING_IDENTITY_INVALID"] = ("Revisa el gabinete y el identificador documental.", 400),
        ["STORAGE_PROCESSING_IDENTITY_CONFLICT"] = ("La identidad o versión del recurso cambió. Actualiza la información y vuelve a intentarlo.", 409),
        ["STORAGE_PROCESSING_PHYSICAL_CHANGED"] = ("El conjunto de archivos cambió. Actualiza la información antes de solicitar un reintento.", 409),
        ["STORAGE_PROCESSING_PHYSICAL_INCOMPLETE"] = ("El conjunto de archivos aún no está confirmado. Espera su recuperación antes de reintentar.", 409),
        ["STORAGE_PROCESSING_RECOVERY_PLAN_INVALID"] = ("La información de recuperación no está disponible. Contacta al administrador con el identificador de solicitud.", 500),
        ["STORAGE_PROCESSING_AUTHORIZATION_FAILED"] = ("No fue posible comprobar el acceso documental. Inténtalo nuevamente.", 500),
        ["STORAGE_PROCESSING_DATABASE_FAILED"] = ("No fue posible consultar o registrar la información. Inténtalo nuevamente.", 500),
        ["STORAGE_PROCESSING_DUPLICATE"] = ("Otra operación registró la misma identidad. Actualiza la información antes de continuar.", 409)
    };

    /// <summary>Proyecta solo códigos conocidos; una excepción desconocida no se convierte en causa precisa inventada.</summary>
    /// <param name="error">Cadena interna del fallo principal.</param>
    /// <returns>Código público del catálogo; nunca deriva mensajes del texto crudo de una excepción.</returns>
    public static string ResolverCodigoPublico(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
            if (current is StorageProcessingException known && Catalog.ContainsKey(known.Code)) return known.Code;
        return error is SecurityException ? "STORAGE_PROCESSING_CLAIMS_REQUIRED" : "STORAGE_PROCESSING_REQUEST_FAILED";
    }

    /// <summary>Devuelve descriptor del módulo sin cambiar el catálogo histórico de jobs.</summary>
    /// <param name="code">Código público conocido o fallback controlado.</param>
    /// <returns>Mensaje funcional seguro y HTTP status de esta superficie.</returns>
    public static DocumentProcessingErrorDescriptor ResolverDescriptor(string code)
    {
        if (!Catalog.TryGetValue(code, out var item)) { code = "STORAGE_PROCESSING_REQUEST_FAILED"; item = Catalog[code]; }
        return new(code, item.Message, item.Status);
    }

    /// <summary>Reutiliza la proyección segura existente y agrega etapa/operación conocidas de la ruta nueva.</summary>
    /// <typeparam name="T">Tipo del dato de respuesta.</typeparam>
    /// <param name="code">Código público controlado.</param>
    /// <param name="requestId">Correlación de la petición.</param>
    /// <param name="stage">Etapa conocida del caso de uso.</param>
    /// <param name="operation">Operación conocida del controlador.</param>
    /// <param name="error">Causa principal interna, nunca serializada directamente.</param>
    /// <returns>Envelope seguro de error también en Production, conservando causa reconocida y fallo secundario.</returns>
    public static AppResponses<T> CrearError<T>(string code, string requestId, string stage, string operation, Exception? error = null)
    {
        var response = DocumentProcessingErrorResponseFactory.CrearErrorDesdeDescriptor<T>(ResolverDescriptor(code), requestId, error);
        response.meta!.Metadata!["Stage"] = stage;
        response.meta.Metadata["Operation"] = operation;
        response.meta.Metadata.Remove("JobStatus");
        if (response.meta.Metadata["TechnicalCode"] is null)
        {
            for (Exception? current = error; current is not null; current = current.InnerException)
            {
                if (current is not StorageProcessingException known) continue;
                var detail = known.Code switch
                {
                    "STORAGE_PROCESSING_OPERATION_CONFLICT" => "La clave administrativa identifica un payload canónico diferente.",
                    "STORAGE_PROCESSING_RETRY_NOT_RECOVERABLE" => "La revisión, versión, lease o estado no acredita una recuperación válida.",
                    "STORAGE_PROCESSING_QUERY_BUDGET" => "Se excedió el presupuesto de documentos, fragmentos, bytes o cancelación cooperativa de consulta.",
                    "STORAGE_PROCESSING_BASE_POLICY_INVALID" => "La política base no tiene un nivel superior del cual heredar.",
                    _ => null
                };
                if (detail is null) continue;
                response.meta.Metadata["TechnicalCode"] = known.Code;
                response.meta.Metadata["TechnicalDetail"] = StorageErrorResponseFactory.Sanitize(detail);
                break;
            }
        }
        return response;
    }
}

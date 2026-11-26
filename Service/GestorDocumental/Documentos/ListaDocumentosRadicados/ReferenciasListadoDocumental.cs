using System.Globalization;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.GestorDocumental.ContextoDocumental;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

/// <summary>Valida referencias técnicas por origen y conserva un predicado de lectura exclusivo del servidor.</summary>
public static class ReferenciasListadoDocumental
{
    /// <summary>Reconoce los orígenes que utilizan un documento persistido en lugar de una relación por radicado.</summary>
    /// <param name="origen">Discriminante público del resolutor.</param>
    /// <returns>True exclusivamente para Producción, DocuArchi y Migración por nombre.</returns>
    public static bool EsOrigenPorDocumento(string? origen) => origen?.Trim().ToUpperInvariant() is
        "PRODUCCION" or "DOCUARCHI" or "MIGRACION";

    /// <summary>Exige nombres explícitos del catálogo, rechazando números y valores desconocidos.</summary>
    /// <param name="origen">Nombre público recibido.</param>
    /// <returns>True si identifica un resolutor del catálogo por su nombre.</returns>
    public static bool EsNombreOrigenValido(string? origen) =>
        Enum.TryParse<ContextoDocumentalResolutionSource>(origen, true, out var valor) && Enum.IsDefined(valor) &&
        string.Equals(valor.ToString(), origen?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Construye referencias de origen sin autoridad, identidad o capacidades enviadas por el cliente.</summary>
    /// <param name="solicitud">Solicitud de listado con referencias opcionales de su origen.</param>
    /// <returns>Referencias propias cuando existen o null para la compatibilidad WF/RA sin campos nuevos.</returns>
    public static ReferenciaOrigenDocumental? CrearReferenciaOrigen(ListaDocumentosRadicadosTreeQueryRequestDto solicitud) =>
        EsOrigenPorDocumento(solicitud.ResolutionSource) || solicitud.IdDocumento.HasValue ||
        solicitud.IdRegistroProduccionDocumental is not null || solicitud.IdRegistroMigracion is not null ||
        solicitud.IdExpediente.HasValue
            ? new(string.IsNullOrWhiteSpace(solicitud.NombreGabinete) ? null : solicitud.NombreGabinete.Trim(), solicitud.IdDocumento, solicitud.IdRegistroProduccionDocumental,
                solicitud.IdRegistroMigracion, solicitud.IdExpediente) : null;

    /// <summary>Comprueba forma, rangos y referencias ajenas al discriminante antes de leer persistencia.</summary>
    /// <param name="origen">Origen del catálogo ya interpretado.</param>
    /// <param name="referencia">Referencias de encaminamiento, nunca permisos.</param>
    /// <returns>True si las referencias técnicas corresponden a ese origen; no valida reglas de negocio de módulos.</returns>
    public static bool SonReferenciasValidas(ContextoDocumentalResolutionSource origen, ReferenciaOrigenDocumental? referencia)
    {
        if (referencia is null) return false;
        if (referencia.IdDocumento is <= 0 || referencia.IdExpediente is <= 0) return false;
        if (referencia.NombreGabinete is not null &&
            !Regex.IsMatch(referencia.NombreGabinete.Trim(), "^[a-zA-Z0-9_]+$", RegexOptions.CultureInvariant)) return false;
        return origen switch
        {
            ContextoDocumentalResolutionSource.Produccion => EsIdentificadorUnsignedValido(referencia.IdRegistroProduccionDocumental) &&
                referencia.IdRegistroMigracion is null,
            ContextoDocumentalResolutionSource.Docuarchi => !string.IsNullOrWhiteSpace(referencia.NombreGabinete) &&
                referencia.IdDocumento is > 0 && referencia.IdRegistroProduccionDocumental is null &&
                referencia.IdRegistroMigracion is null && referencia.IdExpediente is null,
            ContextoDocumentalResolutionSource.Migracion => EsIdentificadorUnsignedValido(referencia.IdRegistroMigracion) &&
                referencia.IdRegistroProduccionDocumental is null && referencia.IdExpediente is null,
            _ => false
        };
    }

    /// <summary>Valida una referencia unsigned decimal conservando su precisión y sin aceptar signos o espacios.</summary>
    /// <param name="valor">Identificador de registro expresado como cadena decimal.</param>
    /// <returns>True cuando representa un ulong positivo.</returns>
    private static bool EsIdentificadorUnsignedValido(string? valor) =>
        !string.IsNullOrEmpty(valor) && ulong.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;

    /// <summary>Valida la combinación de referencias públicas sin evaluar permisos o estados de acciones.</summary>
    /// <param name="solicitud">Petición del listado con origen explícito.</param>
    /// <returns>True para la combinación técnica válida del discriminante.</returns>
    public static bool EsSolicitudDeOrigenValida(ListaDocumentosRadicadosTreeQueryRequestDto solicitud)
    {
        if (!EsNombreOrigenValido(solicitud.ResolutionSource)) return false;
        var referencia = CrearReferenciaOrigen(solicitud);
        if (!EsOrigenPorDocumento(solicitud.ResolutionSource)) return referencia is null;
        return SonReferenciasValidas(Enum.Parse<ContextoDocumentalResolutionSource>(solicitud.ResolutionSource, true), referencia) &&
            string.IsNullOrWhiteSpace(solicitud.Radicado) && solicitud.Tipo is null &&
            solicitud.IdRutaWorkflow is null && solicitud.IdTareaWorkflow is null && solicitud.WorkflowAccessMode is null;
    }

    /// <summary>Descarta cualquier predicado interno de una instancia reutilizada antes de resolver el contexto.</summary>
    /// <param name="solicitud">Solicitud que todavía no posee un contexto acreditado para esta ejecución.</param>
    public static void LimpiarAmbitoResuelto(ListaDocumentosRadicadosTreeQueryRequestDto solicitud)
    {
        solicitud.IdDocumentoResuelto = null;
        solicitud.CamposGabineteResueltos = null;
    }

    /// <summary>Aplica exclusivamente referencias devueltas por el resolutor de persistencia.</summary>
    /// <param name="solicitud">Petición cuya selección queda fijada para filas y total.</param>
    /// <param name="contexto">Contexto persistido, no un payload público de autorización.</param>
    public static void AplicarContextoResuelto(ListaDocumentosRadicadosTreeQueryRequestDto solicitud, ContextoDocumentalRadicadoDto contexto)
    {
        solicitud.NombreGabinete = contexto.NombreGabinete;
        solicitud.CampoRadicado = contexto.CampoRadicado;
        if (!EsOrigenPorDocumento(solicitud.ResolutionSource)) return;
        solicitud.IdDocumento = contexto.IdDocumento;
        solicitud.IdDocumentoResuelto = contexto.IdDocumento;
        solicitud.CamposGabineteResueltos = contexto.CamposGabinete;
        solicitud.IdExpediente = contexto.IdExpediente;
        solicitud.IdRegistroProduccionDocumental = contexto.IdRegistroProduccionDocumental;
        solicitud.IdRegistroMigracion = contexto.IdRegistroMigracion;
    }
}

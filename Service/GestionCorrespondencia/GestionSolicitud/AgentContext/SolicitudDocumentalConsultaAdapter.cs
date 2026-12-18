using System.Text.Json.Serialization;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Services.Service.GestorDocumental.ContextoDocumental;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Resultado interno de resolución y listado; sus dependencias y causas no forman un contrato HTTP.</summary>
/// <param name="Exitoso">Indica resolución autorizada y listado disponible, sin certificar ACL de cada fila ni contexto preparado.</param>
/// <param name="Etapa">Etapa controlada de validación, resolución o lectura.</param>
/// <param name="Contexto">Resultado original de contexto o rechazo controlado de configuración; solo se conserva en memoria.</param>
/// <param name="Listado">Misma instancia legacy, incluidos sus diagnósticos internos, para la traducción posterior.</param>
/// <param name="Causa">Excepción original cuando una dependencia falla; nunca se serializa.</param>
public sealed record ResultadoConsultaDocumentosSolicitud(
    bool Exitoso,
    string Etapa,
    [property: JsonIgnore] ContextoDocumentalServiceResult? Contexto = null,
    [property: JsonIgnore] AppResponses<ListaDocumentosRadicadosQueryResultDto>? Listado = null,
    [property: JsonIgnore] Exception? Causa = null);

/// <summary>Adapta contextos internos acreditados al listado existente sin decidir la identidad del request público.</summary>
public interface ISolicitudDocumentalConsultaAdapter
{
    /// <summary>Resuelve y autoriza el contexto antes de consultar una página documental, sin preparación ni lectura física.</summary>
    /// <param name="contexto">Actor, alias y referencias internas del resolutor existente para Radicación o Workflow.</param>
    /// <param name="pagina">Página positiva que solicita el consumidor interno.</param>
    /// <param name="tamanoPagina">Tamaño positivo; el repositorio mantiene sus límites y la futura API añadirá su presupuesto.</param>
    /// <param name="cancelacion">Cancelación de resolución y de admisión a la lectura legacy.</param>
    /// <returns>Resultado interno con contexto/listado originales o causa preservada; nunca una respuesta HTTP.</returns>
    Task<ResultadoConsultaDocumentosSolicitud> ConsultarDocumentosRelacionadosSolicitudAsync(
        ContextoDocumentalRequest? contexto, int pagina, int tamanoPagina,
        CancellationToken cancelacion = default);
}

/// <summary>Reutiliza autorización canónica y listado documental sin SQL, OCR, originales ni escrituras.</summary>
/// <param name="contextos">Servicio existente que acredita identidad, pertenencia y gabinete/campo/radicado efectivos.</param>
/// <param name="documentos">Repositorio legacy con consultas y diagnósticos propios; no es autorización de la futura respuesta.</param>
public sealed class SolicitudDocumentalConsultaAdapter(
    IContextoDocumentalRadicadoService contextos,
    IListaDocumentosRadicadosRepository documentos) : ISolicitudDocumentalConsultaAdapter
{
    /// <summary>Construye una consulta nueva exclusivamente con los valores del contexto autorizado y conserva el resultado legacy.</summary>
    /// <param name="contexto">Contexto interno de Radicación o Workflow; no acepta un idSolicitud ni datos de un body público.</param>
    /// <param name="pagina">Número positivo de página.</param>
    /// <param name="tamanoPagina">Cantidad positiva solicitada al listado existente.</param>
    /// <param name="cancelacion">Token propagado al resolutor; el listado legacy no admite token y se comprueba antes/después.</param>
    /// <returns>Resultado de la etapa, sin transformar un fallo o data null en listado vacío exitoso.</returns>
    public async Task<ResultadoConsultaDocumentosSolicitud> ConsultarDocumentosRelacionadosSolicitudAsync(
        ContextoDocumentalRequest? contexto, int pagina, int tamanoPagina,
        CancellationToken cancelacion = default)
    {
        var etapa = "validate";
        ContextoDocumentalServiceResult? resuelto = null;
        AppResponses<ListaDocumentosRadicadosQueryResultDto>? listado = null;
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            if (contexto is null || contexto.UsuarioId <= 0 ||
                string.IsNullOrWhiteSpace(contexto.DefaultAlias) ||
                string.IsNullOrWhiteSpace(contexto.Radicado) || pagina <= 0 || tamanoPagina <= 0 ||
                !(string.Equals(contexto.ResolutionSource, "RADICACION", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(contexto.ResolutionSource, "WORKFLOW", StringComparison.OrdinalIgnoreCase)))
                return new(false, etapa, new(false, 400, ContextoDocumentalErrorCatalog.InvalidRequest, null));

            etapa = "context";
            resuelto = await contextos.ResolveAsync(contexto, cancelacion).ConfigureAwait(false);
            cancelacion.ThrowIfCancellationRequested();
            if (resuelto is null || !resuelto.Success || resuelto.Data is null)
                return new(false, etapa, resuelto, Causa: resuelto?.Causa);

            var datos = resuelto.Data;
            if (string.IsNullOrWhiteSpace(datos.NombreGabinete) || string.IsNullOrWhiteSpace(datos.Radicado) ||
                !(string.Equals(datos.CampoRadicado, "RADICADO", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(datos.CampoRadicado, "ENLASE", StringComparison.OrdinalIgnoreCase)))
                return new(false, etapa,
                    new(false, 500, ContextoDocumentalErrorCatalog.ConfigurationInvalid, null, resuelto.Causa),
                    Causa: resuelto.Causa);

            var consulta = new ListaDocumentosRadicadosTreeQueryRequestDto
            {
                NombreGabinete = datos.NombreGabinete,
                CampoRadicado = datos.CampoRadicado,
                Radicado = datos.Radicado,
                ResolutionSource = contexto.ResolutionSource!,
                SourceModule = ContextoDocumentalPolicyCatalog.ConsultaSourceModule,
                Tipo = datos.Tipo,
                IdRutaWorkflow = contexto.IdRutaWorkflow,
                IdTareaWorkflow = datos.IdTareaWorkflow,
                WorkflowAccessMode = contexto.WorkflowAccessMode,
                DocumentRelationScope = ContextoDocumentalPolicyCatalog.DocumentsOnlyScope,
                Page = pagina,
                PageSize = tamanoPagina,
                StructuredFilters = [],
                IncludeConfig = false,
                EnablePagination = true,
                EnableColumnFilters = false
            };

            etapa = "read-rows";
            cancelacion.ThrowIfCancellationRequested();
            listado = await documentos.SolicitaDocumentosRelacionadosAsync(
                consulta, contexto.DefaultAlias.Trim()).ConfigureAwait(false);
            cancelacion.ThrowIfCancellationRequested();
            return new(listado?.success == true && listado.data is not null, etapa, resuelto, listado);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception causa)
        {
            return new(false, etapa, resuelto, listado, causa);
        }
    }
}

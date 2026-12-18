using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.GestorDocumental.ContextoDocumental;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Repository.Repositorio.GestorDocumental.ContextoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.GestorDocumental.ContextoDocumental;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Consulta contractual de la solicitud actual sin originales, extracción ni escrituras.</summary>
public interface ISolicitudDocumentalContextService
{
    /// <summary>Autoriza referencias y documentos antes de componer el envelope de contexto de solicitud.</summary>
    /// <param name="solicitud">Referencias públicas y límites, sin alias ni identidades del actor.</param>
    /// <param name="actor">Principal autenticado del servidor.</param>
    /// <param name="requestId">Correlación segura del host.</param>
    /// <param name="cancelacion">Cancelación de la operación.</param>
    /// <returns>Contexto parcial por preparación no integrada, vacío acreditado o rechazo seguro.</returns>
    Task<AppResponses<SolicitudDocumentalContextResponseDto>> ConsultarContextoSolicitudAsync(
        SolicitudDocumentalContextRequestDto? solicitud, ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default);
}

/// <summary>Reutiliza resolutores RA/WF, responsabilidad de respuestas y ACL documental; la preparación se integra en fases posteriores.</summary>
/// <param name="consulta">Adaptador de resolución/listado RA/WF existente.</param>
/// <param name="contextos">Resolutor canónico para verificar referencias Workflow persistidas.</param>
/// <param name="respuestas">Lectura de la fuente adicional de respuestas.</param>
/// <param name="identidades">Lectura existente de identidad Gestión habilitada.</param>
/// <param name="configuracion">Metadatos existentes del campo de relación documental.</param>
/// <param name="documentos">Listado legacy que se reutiliza también para el contexto de respuesta.</param>
/// <param name="autorizacion">Permisos documentales persistidos.</param>
/// <param name="identidadDocumental">Identidad común de ámbito, gabinete y documento.</param>
/// <param name="errores">Catálogo y proyección segura de causas.</param>
/// <param name="logger">Eventos seguros sin alias, radicado ni texto documental.</param>
public sealed class SolicitudDocumentalContextService(ISolicitudDocumentalConsultaAdapter consulta,
    IContextoDocumentalRadicadoService contextos, ISolicitudDocumentalContextRepository respuestas,
    IPreparacionRespuestaRepository identidades, IContextoDocumentalRepository configuracion,
    IListaDocumentosRadicadosRepository documentos, IStorageProcessingReadAuthorizationRepository autorizacion,
    IStorageProcessingIdentityResolver identidadDocumental, SolicitudDocumentalContextErrorResponseFactory errores,
    ILogger<SolicitudDocumentalContextService> logger) : ISolicitudDocumentalContextService
{
    private const int LimiteInventario = 200;

    /// <summary>Compone metadata autorizada y declara la preparación faltante sin fabricar texto, versiones ni estado ready.</summary>
    /// <param name="solicitud">Referencias de uno de los tres orígenes admitidos.</param>
    /// <param name="actor">Claims del middleware de autenticación; no se aceptan desde el body.</param>
    /// <param name="requestId">Correlación del servidor validada por la frontera.</param>
    /// <param name="cancelacion">Cancelación propagada sin convertirla en éxito vacío.</param>
    /// <returns>Sobre con partial o empty comprobado, o error funcional/operativo sanitizado.</returns>
    public async Task<AppResponses<SolicitudDocumentalContextResponseDto>> ConsultarContextoSolicitudAsync(
        SolicitudDocumentalContextRequestDto? solicitud, ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default)
    {
        var reloj = Stopwatch.StartNew();
        var etapa = "validate";
        var usuarioId = 0;
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            if (actor.Identity?.IsAuthenticated != true)
                return errores.CrearErrorSolicitud("SOL_CTX_UNAUTHORIZED", requestId, etapa);
            var alias = ObtenerClaimUnico(actor, "defaulalias");
            if (!int.TryParse(ObtenerClaimUnico(actor, "usuarioid"), out usuarioId) || usuarioId <= 0 || string.IsNullOrWhiteSpace(alias)
                || !long.TryParse(ObtenerClaimUnico(actor, "IdUsuarioDa"), out var usuarioDa) || usuarioDa <= 0)
                return errores.CrearErrorSolicitud("SOL_CTX_FORBIDDEN", requestId, "context");
            var origen = solicitud?.ResolutionSource?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(origen) && solicitud?.IdRespuestaRadicado is > 0) origen = "GESTION_RESPUESTA";
            if (!EsSolicitudValida(solicitud, origen))
                return errores.CrearErrorSolicitud("SOL_CTX_INVALID_REQUEST", requestId, etapa, usuarioId: usuarioId);
            var entrada = solicitud!;
            var limites = entrada.Limits!;
            var radicado = entrada.Radicado?.Trim() ?? "";
            var login = ObtenerClaimUnico(actor, "login");
            var aliasWorkflow = ObtenerClaimUnico(actor, "defaulaliaswf");
            _ = int.TryParse(ObtenerClaimUnico(actor, "IdUsuarioRadicador"), out var radicador);
            etapa = "context";
            SolicitudRespuestaContextoRow? respuesta = null;
            if (origen == "GESTION_RESPUESTA" || entrada.IdRespuestaRadicado.HasValue)
            {
                respuesta = await ResolverRespuestaAutorizadaAsync(entrada, actor, usuarioId, alias!, cancelacion);
                radicado = respuesta.Radicado;
            }
            var contextoInterno = new ContextoDocumentalRequest(radicado, "CONSULTA", origen, entrada.Tipo,
                entrada.IdRutaWorkflow, entrada.IdTareaWorkflow.HasValue ? checked((int)entrada.IdTareaWorkflow.Value) : null,
                usuarioId, alias!, aliasWorkflow, requestId, login, radicador > 0 ? radicador : null,
                origen == "WORKFLOW" ? entrada.WorkflowAccessMode ?? "GESTION_RESPUESTA" : null);
            var contextoRespuesta = respuesta is null ? null : await ResolverGabineteRespuestaAsync(respuesta, contextoInterno, cancelacion);
            ResultadoConsultaDocumentosSolicitud listado;
            if (origen == "GESTION_RESPUESTA")
            {
                var datos = contextoRespuesta!;
                etapa = "read-rows";
                var filas = await documentos.SolicitaDocumentosRelacionadosAsync(new()
                {
                    NombreGabinete = datos.NombreGabinete, CampoRadicado = datos.CampoRadicado,
                    Radicado = datos.Radicado, SourceModule = "CONSULTA", ResolutionSource = "GESTION_RESPUESTA",
                    DocumentRelationScope = "documentsOnly", Page = 1, PageSize = LimiteInventario + 1,
                    StructuredFilters = [], IncludeConfig = false, EnablePagination = true, EnableColumnFilters = false
                }, alias!);
                cancelacion.ThrowIfCancellationRequested();
                listado = new(filas?.success == true && filas.data is not null, etapa,
                    new(true, 200, "SOL_CTX_RESOLVED", datos), filas);
            }
            else
            {
                listado = await consulta.ConsultarDocumentosRelacionadosSolicitudAsync(contextoInterno, 1, LimiteInventario + 1, cancelacion);
                if (respuesta is not null && listado.Exitoso && !string.Equals(listado.Contexto?.Data?.NombreGabinete,
                    contextoRespuesta!.NombreGabinete, StringComparison.OrdinalIgnoreCase))
                    throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
            }
            if (!listado.Exitoso || listado.Contexto?.Data is null || listado.Listado?.data is null)
            {
                var fallo = errores.CrearErrorSolicitud(listado.Contexto?.Success == false ? listado.Contexto.Code : "GD_LISTA_DOCUMENTOS_QUERY_ERROR",
                    requestId, listado.Etapa, listado.Causa, usuarioId, reloj.ElapsedMilliseconds);
                if (listado.Listado is not null)
                {
                    MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados.DiagnosticoListadoDocumental.PropagarFalloRepositorio(
                        fallo, listado.Listado, requestId);
                    MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados.DiagnosticoListadoDocumental.RegistrarFallo(
                        logger, fallo, usuarioId, reloj.ElapsedMilliseconds, fallo.message);
                }
                return fallo;
            }
            etapa = "read-rows";
            var gabinete = listado.Contexto.Data.NombreGabinete;
            var canonico = await autorizacion.ConsultarGabineteVisibleAsync(alias!, usuarioDa, gabinete, cancelacion);
            if (canonico is null || !string.Equals(canonico, gabinete, StringComparison.Ordinal))
                throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
            var filasCandidatas = listado.Listado.data.Rows;
            if (listado.Listado.data.TotalRecords < 0 || filasCandidatas.Select(f => f.ID).Distinct().Count() != filasCandidatas.Count)
                throw new RechazoContextoSolicitudException("GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID");
            var completo = filasCandidatas.Count <= LimiteInventario && listado.Listado.data.TotalRecords == filasCandidatas.Count;
            if (respuesta?.IdDocumentoOrigen is > 0 && completo && !filasCandidatas.Any(f => f.ID == respuesta.IdDocumentoOrigen))
                throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
            var autorizados = new List<long>();
            foreach (var fila in filasCandidatas.Take(LimiteInventario))
            {
                if (fila.ID <= 0 || !string.Equals(fila.ENLASE, listado.Contexto.Data.Radicado, StringComparison.Ordinal))
                    throw new RechazoContextoSolicitudException("GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID");
                if (await autorizacion.PuedeLeerDocumentoAsync(usuarioDa, gabinete, fila.ID, alias!, cancelacion)) autorizados.Add(fila.ID);
            }
            var datosRespuesta = new SolicitudDocumentalContextResponseDto
            {
                RequestedLimits = limites,
                AgentContext = new() { RequestId = requestId, ContextRequestId = Guid.NewGuid().ToString("D"), ContextStatus = "partial" },
                SourceCoverage = new() { InventoryComplete = completo, AuthorizedDocumentsEvaluated = autorizados.Count,
                    UnpreparedDocuments = autorizados.Count }
            };
            foreach (var documento in autorizados.Distinct().Take(limites.MaxDocuments))
            {
                var identidad = await identidadDocumental.ResolveAsync(alias!, gabinete, documento, cancelacion);
                var fuente = StorageProcessingCanonicalIdentity.Document(identidad).Digest;
                datosRespuesta.Documents.Add(new() { StableSourceId = fuente });
                datosRespuesta.AgentContext.Sources.Add(new() { SourceType = "solicitud", StableSourceId = fuente,
                    ContextRequestId = datosRespuesta.AgentContext.ContextRequestId, Usage = "Metadata de la solicitud actual; sin texto preparado verificable." });
            }
            // Revalidación antes de entregar datos y conteos; la preparación nunca se dispara desde esta consulta.
            foreach (var documento in autorizados)
                if (!await autorizacion.PuedeLeerDocumentoAsync(usuarioDa, gabinete, documento, alias!, cancelacion))
                    throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
            if (respuesta is not null)
            {
                var actual = await ResolverRespuestaAutorizadaAsync(entrada, actor, usuarioId, alias!, cancelacion);
                if (actual.IdRespuestaRadicado != respuesta.IdRespuestaRadicado || actual.Radicado != respuesta.Radicado
                    || actual.GabineteOrigen != respuesta.GabineteOrigen || actual.IdDocumentoOrigen != respuesta.IdDocumentoOrigen
                    || actual.IdRutaWorkflow != respuesta.IdRutaWorkflow || actual.IdTareaWorkflow != respuesta.IdTareaWorkflow)
                    throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
                var contextoActual = await ResolverGabineteRespuestaAsync(actual, contextoInterno, cancelacion);
                if (contextoActual.NombreGabinete != gabinete || contextoActual.Radicado != listado.Contexto.Data.Radicado)
                    throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
            }
            if (origen != "GESTION_RESPUESTA")
            {
                var vigente = await contextos.ResolveAsync(contextoInterno, cancelacion);
                if (!vigente.Success || vigente.Data is null || vigente.Data.NombreGabinete != gabinete
                    || vigente.Data.Radicado != listado.Contexto.Data.Radicado)
                    return errores.CrearErrorSolicitud(vigente.Success ? "SOL_CTX_REFERENCE_CONFLICT" : vigente.Code,
                        requestId, "context", vigente.Causa, usuarioId, reloj.ElapsedMilliseconds);
            }
            if (await autorizacion.ConsultarGabineteVisibleAsync(alias!, usuarioDa, gabinete, cancelacion) is null)
                throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
            datosRespuesta.SourceCoverage.DocumentsReturned = datosRespuesta.Documents.Count;
            datosRespuesta.AgentContext.Limits.Truncated = !completo || autorizados.Count > datosRespuesta.Documents.Count;
            if (completo && autorizados.Count == 0) datosRespuesta.AgentContext.ContextStatus = "empty";
            else datosRespuesta.AgentContext.MissingData.Add("PREPARED_CONTEXT_NOT_INTEGRATED");
            if (!completo) datosRespuesta.AgentContext.Warnings.Add("DOCUMENT_INVENTORY_LIMIT_REACHED");
            if (autorizados.Count > datosRespuesta.Documents.Count) datosRespuesta.AgentContext.Warnings.Add("DOCUMENT_OUTPUT_LIMIT_REACHED");
            logger.LogInformation("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentsReturned={DocumentsReturned}",
                requestId, usuarioId, "read-rows", "ConsultarContextoSolicitud", "NONE", datosRespuesta.AgentContext.ContextStatus,
                reloj.ElapsedMilliseconds, datosRespuesta.Documents.Count);
            return new() { success = true, message = "SOL_CTX_OK", data = datosRespuesta,
                meta = new() { RequestId = requestId, Status = datosRespuesta.AgentContext.ContextStatus, ResponseVersion = "1.0" }, errors = [] };
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested) { throw; }
        catch (RechazoContextoSolicitudException rechazo)
        { return errores.CrearErrorSolicitud(rechazo.Codigo, requestId, etapa, rechazo.InnerException, usuarioId, reloj.ElapsedMilliseconds); }
        catch (Exception causa)
        { return errores.CrearErrorSolicitud("SOL_CTX_READ_FAILED", requestId, etapa, causa, usuarioId, reloj.ElapsedMilliseconds); }
    }

    /// <summary>Comprueba referencias públicas y presupuestos antes de cualquier lectura de negocio.</summary>
    /// <param name="solicitud">Request nullable del consumidor.</param>
    /// <param name="origen">Origen normalizado o inferido desde una clave exacta de respuesta.</param>
    /// <returns>True solo para combinaciones admitidas y valores representables sin truncamiento.</returns>
    private static bool EsSolicitudValida(SolicitudDocumentalContextRequestDto? solicitud, string? origen)
    {
        if (solicitud is null || solicitud.Limits is null || origen is not ("RADICACION" or "WORKFLOW" or "GESTION_RESPUESTA")
            || solicitud.IdRespuestaRadicado is <= 0 or > uint.MaxValue || solicitud.Radicado?.Length > 100
            || solicitud.Radicado?.Any(char.IsControl) == true
            || (string.IsNullOrWhiteSpace(solicitud.Radicado) && !(origen == "GESTION_RESPUESTA" && solicitud.IdRespuestaRadicado.HasValue))
            || solicitud.IdTareaWorkflow is <= 0 or > int.MaxValue || solicitud.IdRutaWorkflow is <= 0
            || solicitud.Limits.MaxDocuments is < 1 or > 100 || solicitud.Limits.MaxFragmentsPerDocument is < 1 or > 20
            || solicitud.Limits.MaxCharacters is < 1 or > 100000) return false;
        if (origen == "RADICACION") return !solicitud.IdRutaWorkflow.HasValue && !solicitud.IdTareaWorkflow.HasValue
            && solicitud.WorkflowAccessMode is null && (solicitud.Tipo is null || solicitud.Tipo is "entrante" or "saliente");
        if (origen == "WORKFLOW") return solicitud.Tipo is null && solicitud.IdRutaWorkflow.HasValue && solicitud.IdTareaWorkflow.HasValue
            && (solicitud.WorkflowAccessMode is null || WorkflowDocumentAccessModeCatalog.IsSupported(solicitud.WorkflowAccessMode));
        return solicitud.Tipo is null && solicitud.WorkflowAccessMode is null;
    }

    /// <summary>Resuelve la fila exacta o única y aplica la responsabilidad vigente de Gestión de respuestas.</summary>
    /// <param name="entrada">Referencias del cliente que se contrastarán con persistencia.</param>
    /// <param name="actor">Principal autenticado con permiso de Gestión de respuestas.</param>
    /// <param name="usuarioId">Identidad Gestión acreditada.</param>
    /// <param name="alias">Alias Gestión del servidor.</param>
    /// <param name="cancelacion">Cancelación de lecturas.</param>
    /// <returns>Fila autorizada y coherente; rechaza ausencia, ambigüedad o discordancia.</returns>
    private async Task<SolicitudRespuestaContextoRow> ResolverRespuestaAutorizadaAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, int usuarioId, string alias, CancellationToken cancelacion)
    {
        if (!actor.FindAll(DocuArchiClaimTypes.permisos).Any(c => string.Equals(c.Value.Trim(), DocuArchiPermissionsRA.GESTION_RESPUESTA, StringComparison.OrdinalIgnoreCase))
            || !int.TryParse(ObtenerClaimUnico(actor, "emp"), out var empresa) || empresa <= 0)
            throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
        var identidad = await identidades.Identidad(usuarioId, alias, cancelacion);
        if (identidad is null || identidad.Id != usuarioId || identidad.IdEmpresa != empresa || identidad.IdArea <= 0)
            throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
        var candidatas = await respuestas.ConsultarContextosRespuestaAsync(entrada.IdRespuestaRadicado.HasValue ? null : entrada.Radicado,
            entrada.IdRespuestaRadicado, alias, cancelacion);
        if (candidatas.Count == 0) throw new RechazoContextoSolicitudException("SOL_CTX_NOT_FOUND");
        // No devolver ambigüedad de registros ajenos al actor ni elegir la primera fila autorizada de un conjunto truncado.
        if (candidatas.Any(c => c.IdResponsable != usuarioId || c.IdArea != identidad.IdArea))
            throw new RechazoContextoSolicitudException("SOL_CTX_FORBIDDEN");
        if (candidatas.Count != 1) throw new RechazoContextoSolicitudException("SOL_CTX_AMBIGUOUS");
        var fila = candidatas[0];
        if (fila.IdRespuestaRadicado <= 0 || string.IsNullOrWhiteSpace(fila.Radicado)
            || (entrada.IdRespuestaRadicado.HasValue && entrada.IdRespuestaRadicado != fila.IdRespuestaRadicado)
            || (!string.IsNullOrWhiteSpace(entrada.Radicado) && entrada.Radicado.Trim() != fila.Radicado)
            || (entrada.IdRutaWorkflow.HasValue && entrada.IdRutaWorkflow != fila.IdRutaWorkflow)
            || (entrada.IdTareaWorkflow.HasValue && entrada.IdTareaWorkflow != fila.IdTareaWorkflow))
            throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
        return fila;
    }

    /// <summary>Resuelve gabinete por Workflow, por origen persistido o por Radicación acreditada cuando faltan referencias documentales.</summary>
    /// <param name="respuesta">Fila autorizada; gabinete e imagen de origen pueden ser null y nunca se sustituyen por los de respuesta.</param>
    /// <param name="actor">Referencias internas y claims acreditados del servidor.</param>
    /// <param name="cancelacion">Cancelación de validaciones.</param>
    /// <returns>Contexto único con ENLASE acreditado; conserva el rechazo y causa del resolutor si no se puede acreditar.</returns>
    private async Task<ContextoDocumentalRadicadoDto> ResolverGabineteRespuestaAsync(SolicitudRespuestaContextoRow respuesta,
        ContextoDocumentalRequest actor, CancellationToken cancelacion)
    {
        string? gabinete = respuesta.GabineteOrigen;
        ContextoDocumentalServiceResult? vigente = null;
        if (respuesta.IdTareaWorkflow is > 0 || respuesta.IdRutaWorkflow is > 0)
        {
            if (respuesta.IdTareaWorkflow is not > 0 or > int.MaxValue || respuesta.IdRutaWorkflow is not > 0)
                throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
            vigente = await contextos.ResolveAsync(actor with { ResolutionSource = "WORKFLOW", Tipo = null,
                IdRutaWorkflow = respuesta.IdRutaWorkflow, IdTareaWorkflow = checked((int)respuesta.IdTareaWorkflow.Value),
                WorkflowAccessMode = "GESTION_RESPUESTA" }, cancelacion);
        }
        else if (string.IsNullOrWhiteSpace(gabinete))
        {
            vigente = await contextos.ResolveAsync(actor with { ResolutionSource = "RADICACION", Tipo = null,
                IdRutaWorkflow = null, IdTareaWorkflow = null, WorkflowAccessMode = null }, cancelacion);
        }
        if (vigente is not null)
        {
            if (!vigente.Success) throw new RechazoContextoSolicitudException(vigente.Code, vigente.Causa);
            if (vigente.Data is null || vigente.Data.Radicado != respuesta.Radicado
                || (!string.IsNullOrWhiteSpace(gabinete) && !string.Equals(vigente.Data.NombreGabinete, gabinete, StringComparison.OrdinalIgnoreCase)))
                throw new RechazoContextoSolicitudException("SOL_CTX_REFERENCE_CONFLICT");
            gabinete = vigente.Data.NombreGabinete;
        }
        if (!Regex.IsMatch(gabinete ?? "", @"\A[A-Za-z0-9_]{1,80}\z") || respuesta.IdDocumentoOrigen is < 0
            || !await configuracion.HasDocumentRelationFieldAsync(gabinete!, actor.DefaultAlias, cancelacion))
            throw new RechazoContextoSolicitudException("GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID");
        return new() { Radicado = respuesta.Radicado, NombreGabinete = gabinete!, CampoRadicado = "ENLASE",
            SourceModule = "CONSULTA", DocumentRelationScope = "documentsOnly" };
    }

    /// <summary>Lee únicamente un claim inequívoco y no acepta identidades duplicadas o vacías.</summary>
    /// <param name="actor">Principal autenticado.</param>
    /// <param name="nombre">Tipo literal del claim del servidor.</param>
    /// <returns>Valor único normalizado o null si no puede acreditarse.</returns>
    private static string? ObtenerClaimUnico(ClaimsPrincipal actor, string nombre)
    {
        var valores = actor.FindAll(nombre).ToArray();
        return valores.Length == 1 && !string.IsNullOrWhiteSpace(valores[0].Value) ? valores[0].Value.Trim() : null;
    }
}

/// <summary>Transporta un rechazo controlado sin publicar la cadena de excepción.</summary>
/// <param name="codigo">Código del catálogo de la operación.</param>
/// <param name="causa">Causa original opcional conservada en memoria.</param>
internal sealed class RechazoContextoSolicitudException(string codigo, Exception? causa = null) : Exception("Rechazo de contexto documental.", causa)
{
    public string Codigo { get; } = codigo;
}

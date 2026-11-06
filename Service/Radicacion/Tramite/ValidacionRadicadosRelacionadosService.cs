using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Radicacion.Tramite.Errors;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Radicacion.Tramite;

public sealed partial class RegistrarRadicacionEntranteService
{
    /// <summary>Valida y completa referencias antes del alta y elimina repetidos para resolver después la modalidad con todos los vínculos validados.</summary>
    /// <param name="solicitud">Copia canónica; se reemplaza su lista con identidades existentes resueltas en backend.</param>
    /// <param name="aliasDa">Alias DA autenticado que delimita la búsqueda.</param>
    /// <param name="actor">Actor Gestión autenticado para el evento seguro de rechazo.</param>
    /// <returns>Nulo cuando puede continuar; rechazo compatible sin escrituras cuando una referencia es inválida.</returns>
    private async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>?> ValidarRadicadosRelacionadosAntesDelAltaAsync(
        RegistrarRadicacionEntranteRequestDto solicitud,string aliasDa,int actor)
    {
        var diagnostico=new DatabaseOperationDiagnostics();
        var referencias=solicitud.radicadoRelacionados;
        if(referencias.Count==0)return solicitud.TipoPlantillaRadicado.IdTipoPlantillaRdicado==3?CrearFalloRadicadosRelacionados("REQUIRED",actor,diagnostico):null;
        if(referencias.Any(r=>string.IsNullOrWhiteSpace(r.consecutivoRelacionadohijo)||r.consecutivoRelacionadohijo.Length>120||r.idregistroradicadohijo<0||r.idplantillahijo<0))
            return CrearFalloRadicadosRelacionados("INVALID",actor,diagnostico);
        if(_registrarRepository is not IConsultaRadicadosRelacionados lector)return CrearFalloRadicadosRelacionados("DEPENDENCY_UNAVAILABLE",actor,diagnostico);
        var resueltas=new Dictionary<string,RadicadoRelacionadoDto>(StringComparer.Ordinal);
        try
        {
            foreach(var referencia in referencias.OrderBy(r=>r.consecutivoRelacionadohijo,StringComparer.Ordinal))
            {
                if(!resueltas.TryGetValue(referencia.consecutivoRelacionadohijo,out var identidad))
                {
                    var resultado=await lector.ConsultarIdentidadRadicadoRelacionadoAsync(referencia.consecutivoRelacionadohijo,aliasDa,diagnostico);
                    if(diagnostico.Failed)return CrearFalloRadicadosRelacionados("QUERY_FAILED",actor,diagnostico);
                    if(!resultado.success)
                    {
                        var motivo=resultado.errors?.OfType<AppError>().FirstOrDefault()?.Code;
                        return CrearFalloRadicadosRelacionados(motivo is "INVALID" or "AMBIGUOUS" or "INCONSISTENT"?motivo:"QUERY_FAILED",actor,diagnostico);
                    }
                    identidad=resultado.data;
                    if(identidad==null)return CrearFalloRadicadosRelacionados("NOT_FOUND",actor,diagnostico);
                    if(identidad.idplantillahijo<=0||identidad.idregistroradicadohijo<=0||string.IsNullOrWhiteSpace(identidad.consecutivoRelacionadohijo))
                        return CrearFalloRadicadosRelacionados("INCONSISTENT",actor,diagnostico);
                    resueltas[referencia.consecutivoRelacionadohijo]=identidad;
                }
                if(referencia.idplantillahijo>0&&referencia.idplantillahijo!=identidad.idplantillahijo||referencia.idregistroradicadohijo>0&&referencia.idregistroradicadohijo!=identidad.idregistroradicadohijo)
                    return CrearFalloRadicadosRelacionados("INCONSISTENT",actor,diagnostico);
            }
            solicitud.radicadoRelacionados=resueltas.Values.GroupBy(r=>(r.idplantillahijo,r.idregistroradicadohijo)).Select(g=>g.First()).ToList();
            return null;
        }
        catch(Exception causa)
        {
            diagnostico.Capture("consultar-radicado-relacionado",causa);
            return CrearFalloRadicadosRelacionados("QUERY_FAILED",actor,diagnostico);
        }
    }

    /// <summary>Construye un rechazo correlacionado de referencias y conserva el diagnóstico interno sin exponer contenido documental.</summary>
    /// <param name="motivo">Motivo controlado de obligatoriedad, identidad o consulta.</param>
    /// <param name="actor">Identidad Gestión autenticada del evento.</param>
    /// <param name="diagnostico">Causa principal y limpieza internas de la consulta.</param>
    /// <returns>Fallo HTTP compatible con metadatos públicos seguros; un fallo auxiliar del logger no reemplaza el motivo.</returns>
    private AppResponses<RegistrarRadicacionEntranteResponseDto> CrearFalloRadicadosRelacionados(string motivo,int actor,DatabaseOperationDiagnostics diagnostico)
    {
        var requestId=_httpContextAccessor?.HttpContext?.TraceIdentifier??Guid.NewGuid().ToString("N");
        if(_httpContextAccessor?.HttpContext is {} contexto)contexto.Items["RadicadosRelacionadosDiagnostico"]=diagnostico;
        var respuesta=RadicadosRelacionadosRadicacionErrors.CrearRespuestaFalloRadicadosRelacionados(motivo,requestId,diagnostico);
        var metadata=respuesta.meta!.Metadata!;
        try{_logger?.LogWarning("Radicacion relaciones RequestId={RequestId} Stage={Stage} Operation={Operation} ErrorCode={ErrorCode} MetaStatus={MetaStatus} DurationMs={DurationMs} UsuarioId={UsuarioId}",requestId,metadata["Stage"],metadata["Operation"],"RADICACION_RELACION_"+motivo,respuesta.meta.Status,_relojPreparacion.ElapsedMilliseconds,actor);}
        catch(Exception secundaria){diagnostico.CaptureSecondary("log-radicados-relacionados",secundaria);if(_httpContextAccessor?.HttpContext is {} contextoLog)contextoLog.Items["RadicadosRelacionadosLoggingFailure"]=secundaria;}
        return respuesta;
    }
}

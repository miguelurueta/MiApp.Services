using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.Radicacion.Tramite.Errors;

public static class RadicadosRelacionadosRadicacionErrors
{
    private static readonly IReadOnlyDictionary<string,string> Motivos=new Dictionary<string,string>
    {
        ["REQUIRED"]="Seleccione al menos un radicado para registrar como relacionado.",
        ["INVALID"]="Seleccione radicados relacionados con un consecutivo e identidades válidos.",
        ["NOT_FOUND"]="Uno de los radicados relacionados no existe.",
        ["AMBIGUOUS"]="No fue posible identificar de forma única un radicado relacionado.",
        ["INCONSISTENT"]="Los datos del radicado relacionado no corresponden al mismo documento.",
        ["DEPENDENCY_UNAVAILABLE"]="No está disponible el lector de radicados relacionados.",
        ["QUERY_FAILED"]="No fue posible consultar los radicados relacionados."
    };

    /// <summary>Proyecta rechazo de referencias con causa clasificada y diagnóstico seguro disponible en Production.</summary>
    /// <param name="motivo">Motivo funcional permitido; las claves desconocidas se tratan como consulta fallida.</param>
    /// <param name="requestId">Correlación de la petición que también identifica el evento seguro.</param>
    /// <param name="diagnostico">Causa disponible y errores secundarios internos, nunca serializados directamente.</param>
    /// <returns>Contrato anterior del alta con código estable, mensaje funcional y metadatos técnicos controlados.</returns>
    public static AppResponses<RegistrarRadicacionEntranteResponseDto> CrearRespuestaFalloRadicadosRelacionados(
        string motivo,string requestId,DatabaseOperationDiagnostics diagnostico)
    {
        if(!Motivos.TryGetValue(motivo,out var mensaje)){motivo="QUERY_FAILED";mensaje=Motivos[motivo];}
        var codigo="RADICACION_RELACION_"+motivo;
        var metadata=new Dictionary<string,object?>{["Stage"]=motivo=="QUERY_FAILED"?"lookup":motivo=="DEPENDENCY_UNAVAILABLE"?"configuration":"validation",["Operation"]=motivo=="QUERY_FAILED"?"consultar-radicados-relacionados":"validar-radicados-relacionados",["TechnicalCode"]=codigo,["TechnicalDetail"]=mensaje};
        if(motivo=="QUERY_FAILED")
        {
            var proveedor=diagnostico.Cause==null?ExpedientePersistenceCause.Unknown:ExpedienteWriteException.ClassifyProviderCause(diagnostico.Cause);
            var detalle=proveedor switch
            {
                ExpedientePersistenceCause.ColumnUnavailable=>"Una columna requerida no está disponible en el esquema.",
                ExpedientePersistenceCause.TableUnavailable=>"Una tabla requerida no está disponible en el esquema.",
                ExpedientePersistenceCause.PermissionDenied=>"El proveedor rechazó el acceso requerido.",
                ExpedientePersistenceCause.Concurrency=>"La base de datos detectó un conflicto de concurrencia.",
                _=>null
            };
            for(var causa=diagnostico.Cause;detalle==null&&causa!=null;causa=causa.InnerException)
                detalle=causa switch{TimeoutException=>"Se agotó el tiempo de espera de la consulta.",OperationCanceledException=>"La consulta fue cancelada.",_=>null};
            metadata["TechnicalCode"]=detalle==null?"RADICACION_RELACION_CAUSE_UNAVAILABLE":"RADICACION_RELACION_QUERY_FAILED";
            metadata["TechnicalDetail"]=detalle??"La consulta no pudo completarse; no se dispone de una causa más precisa.";
        }
        if(diagnostico.Secondary.Count>0)metadata["SecondaryErrors"]=diagnostico.Secondary.Select(_=>new{Operation="cleanup-related-radicacion",TechnicalCode="RADICACION_RELACION_CLEANUP_FAILED",TechnicalDetail="Falló una operación auxiliar de limpieza."}).ToArray();
        return new(){success=false,message=mensaje,data=null!,errors=[new AppError{Code=codigo,UserMessage=mensaje,Message=mensaje,Field="radicadoRelacionados",Type=motivo=="QUERY_FAILED"?"Technical":"Validation"}],meta=new(){Status="ERROR",RequestId=requestId,ResponseVersion="1.0",Metadata=metadata}};
    }
}

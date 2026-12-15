using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingBackfillService
{
    /// <summary>Admite un backfill administrativo durable sin ejecutar la extracción en la solicitud.</summary>
    /// <param name="cabinet">Gabinete que debe resolver el ámbito de la sesión.</param>
    /// <param name="idempotencyKey">Clave que identifica la misma solicitud de admisión.</param>
    /// <param name="batchSize">Tamaño máximo de página que valida el repositorio existente.</param>
    /// <param name="requestId">Correlación pública de la admisión.</param>
    /// <param name="token">Cancelación de la solicitud.</param>
    /// <returns>Backfill existente por idempotencia o recién registrado, con la pausa efectiva.</returns>
    /// <remarks>Nombre preservado por compatibilidad de IStorageProcessingBackfillService; excepción LEG-07.</remarks>
    Task<StorageProcessingBackfill> StartAsync(string cabinet, string idempotencyKey, int batchSize, string requestId, CancellationToken token = default);
    /// <summary>Reanuda un backfill administrativo existente con control de revisión.</summary>
    /// <param name="cabinet">Gabinete de la operación en el ámbito de sesión.</param>
    /// <param name="id">Identificador interno del backfill existente.</param>
    /// <param name="revision">Revisión esperada para la reanudación.</param>
    /// <param name="requestId">Correlación pública de la reanudación.</param>
    /// <param name="token">Cancelación de la solicitud.</param>
    /// <returns>Backfill persistido después de admitir su reanudación.</returns>
    /// <remarks>Nombre preservado por compatibilidad de IStorageProcessingBackfillService; excepción LEG-07.</remarks>
    Task<StorageProcessingBackfill> ResumeAsync(string cabinet, long id, long revision, string requestId, CancellationToken token = default);
    Task<long> RunPageAsync(string serverAlias, long afterOperationId = 0, CancellationToken token = default);
}

/// <summary>Administra admisión y avance durable de backfill mediante políticas, repositorios y ejecución de fondo existentes.</summary>
/// <param name="currentUser">Sesión administrativa utilizada únicamente al admitir o reanudar comandos.</param>
/// <param name="identities">Resolvedor de identidad de base y gabinete confiables.</param>
/// <param name="integration">Política global y ámbitos configurados del procesamiento.</param>
/// <param name="options">Límites de páginas, leases y reintentos del despacho existente.</param>
/// <param name="policies">Repositorio de política efectiva por base y gabinete.</param>
/// <param name="repository">Persistencia durable, revisión y checkpoint del backfill.</param>
/// <param name="preparation">Preparación existente de documentos que consume el worker.</param>
/// <param name="logger">Registro de diagnóstico con correlación y actor acreditado.</param>
public sealed class StorageProcessingBackfillService(ICurrentUserService currentUser, IStorageProcessingIdentityResolver identities,
    IOptions<StorageProcessingOptions> integration,IOptions<StorageProcessingDispatchOptions> options,
    IStorageProcessingPolicyRepository policies,IStorageProcessingBackfillRepository repository,
    IStorageProcessingBackfillPreparation preparation,ILogger<StorageProcessingBackfillService> logger) : IStorageProcessingBackfillService
{
    /// <summary>Acredita la capacidad de operación y la correlación antes de admitir un comando de backfill.</summary>
    /// <param name="requestId">Correlación pública válida que se conserva en la operación durable.</param>
    /// <returns>Identificador administrativo de la sesión que admite el comando.</returns>
    /// <exception cref="SecurityException">La sesión no dispone de la capacidad OPERAR.</exception>
    /// <exception cref="StorageProcessingException">La correlación no cumple el formato admitido.</exception>
    private int AcreditarOperador(string requestId) {
        if(!currentUser.HasPermission(PermisosAdministrativosProcesamientoAlmacenamiento.Operar))throw new SecurityException("STORAGE_PROCESSING_ADMIN_REQUIRED");
        if(!Regex.IsMatch(requestId,@"\A[A-Za-z0-9:_-]{1,120}\z"))throw new StorageProcessingException("STORAGE_PROCESSING_REQUEST_ID_INVALID");
        return currentUser.ResolveUsuarioIdOrThrow();
    }
    private async Task<bool> Allowed(StorageProcessingIdentity identity,CancellationToken token) {
        var basis=await policies.GetAsync(identity.Scope,"",token);var cabinet=await policies.GetAsync(identity.Scope,identity.Cabinet,token);
        return integration.Value.Enabled && (cabinet?.Mode=="enabled" || (cabinet?.Mode??"inherit")=="inherit" && basis?.Mode=="enabled")
            && basis?.Paused!=true && cabinet?.Paused!=true;
    }
    /// <summary>Acredita OPERAR y registra el backfill mediante el repositorio del ámbito autenticado.</summary>
    /// <param name="cabinet">Gabinete que debe resolver el ámbito de la sesión.</param>
    /// <param name="idempotencyKey">Clave que identifica la misma solicitud de admisión.</param>
    /// <param name="batchSize">Tamaño máximo de página que valida el repositorio existente.</param>
    /// <param name="requestId">Correlación pública de la admisión.</param>
    /// <param name="token">Cancelación de la solicitud.</param>
    /// <returns>Operación durable nueva o equivalente, conservando actor y correlación.</returns>
    /// <remarks>Nombre preservado por compatibilidad de IStorageProcessingBackfillService; excepción LEG-07.</remarks>
    public async Task<StorageProcessingBackfill> StartAsync(string cabinet,string idempotencyKey,int batchSize,string requestId,CancellationToken token=default) {
        var actor=AcreditarOperador(requestId);
        var identity=await identities.ResolveAsync(currentUser.ResolveAliasOrThrow(),cabinet,1,token);
        var row=await repository.StartAsync(identity,idempotencyKey,batchSize,actor,requestId,token,initiallyPaused:!await Allowed(identity,token));
        logger.LogInformation("StorageProcessing requestId={RequestId} operationId={OperationId} usuarioId={UsuarioId} stage={Stage} operation={Operation} metaStatus={MetaStatus}",requestId,row.Id,actor,"backfill","Start",row.Status);
        return row;
    }
    /// <summary>Acredita OPERAR y reanuda un backfill cuando su política efectiva permite continuar.</summary>
    /// <param name="cabinet">Gabinete de la operación en el ámbito de sesión.</param>
    /// <param name="id">Identificador interno del backfill existente.</param>
    /// <param name="revision">Revisión esperada para la reanudación.</param>
    /// <param name="requestId">Correlación pública de la reanudación.</param>
    /// <param name="token">Cancelación de la solicitud.</param>
    /// <returns>Backfill reanudado con la revisión persistida por el repositorio.</returns>
    /// <remarks>Nombre preservado por compatibilidad de IStorageProcessingBackfillService; excepción LEG-07.</remarks>
    public async Task<StorageProcessingBackfill> ResumeAsync(string cabinet,long id,long revision,string requestId,CancellationToken token=default) {
        var actor=AcreditarOperador(requestId);var identity=await identities.ResolveAsync(currentUser.ResolveAliasOrThrow(),cabinet,1,token);
        if(!await Allowed(identity,token))throw new StorageProcessingException("STORAGE_PROCESSING_BACKFILL_PAUSED");
        var row=await repository.ResumeAsync(identity.Scope,identity.Cabinet,id,revision,actor,requestId,token);
        logger.LogInformation("StorageProcessing requestId={RequestId} operationId={OperationId} usuarioId={UsuarioId} stage={Stage} operation={Operation} metaStatus={MetaStatus}",requestId,row.Id,actor,"backfill","Resume",row.Status);
        return row;
    }
    public async Task<long> RunPageAsync(string serverAlias,long afterOperationId=0,CancellationToken token=default) {
        serverAlias=serverAlias.Trim().ToLowerInvariant();
        if(!integration.Value.Enabled || !options.Value.Enabled || !integration.Value.BaseScopes.TryGetValue(serverAlias,out var key))return 0;
        StorageProcessingDispatcher.ValidateOptions(options.Value);
        var scope=new StorageProcessingScope(serverAlias,key);
        var page=await repository.PageAsync(scope,afterOperationId,1,token);
        foreach(var row in page) {
            var claim=await repository.ClaimAsync(scope,row.Id,row.Revision,"backfill-worker:"+Guid.NewGuid().ToString("N"),options.Value.LeaseSeconds,token);
            if(claim is null)continue;
            using var heartbeatStop=new CancellationTokenSource();using var workStop=CancellationTokenSource.CreateLinkedTokenSource(token);
            var heartbeat=Heartbeat(scope,claim,heartbeatStop.Token,workStop);
            try {
                var identity=await identities.ResolveAsync(serverAlias,claim.Cabinet,1,workStop.Token);
                if(!await Allowed(identity,workStop.Token)) { await repository.ReleaseAsync(scope,claim,true,"STORAGE_PROCESSING_BACKFILL_PAUSED",token:workStop.Token);continue; }
                var ids=await repository.DocumentPageAsync(scope,claim,workStop.Token);
                var prepared=new List<StorageProcessingBackfillItem>();
                foreach(var id in ids) {
                    try { prepared.Add(await preparation.PrepareAsync(scope,claim,id,workStop.Token)); }
                    catch(OperationCanceledException){throw;}
                    catch(Exception error) {
                        var code=StorageProcessingDispatcher.Code(error);
                        if(code is "STORAGE_PROCESSING_BACKFILL_PAUSED" or "STORAGE_PROCESSING_PROFILE_INVALID" || StorageProcessingDispatcher.IsTransient(error))throw;
                        prepared.Add(new(id,null,ErrorCode:code));
                        logger.LogWarning("StorageProcessing requestId={RequestId} operationId={OperationId} documentId={DocumentId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus}",claim.RequestId,claim.Id,id,claim.ActorId,"backfill","PrepareDocument",code,"failed");
                    }
                }
                await repository.ApplyPageAsync(scope,claim,prepared,workStop.Token);
            }
            catch(OperationCanceledException) {
                if(token.IsCancellationRequested)await repository.ReleaseAsync(scope,claim,false,"STORAGE_PROCESSING_SHUTDOWN",token:CancellationToken.None);
            }
            catch(Exception error) {
                var code=StorageProcessingDispatcher.Code(error);
                var paused=code is "STORAGE_PROCESSING_BACKFILL_PAUSED" or "STORAGE_PROCESSING_PROFILE_INVALID"
                    || !StorageProcessingDispatcher.IsTransient(error) || claim.Attempts>=options.Value.MaxTransientAttempts;
                var delay=Math.Min(options.Value.MaxBackoffSeconds,1<<Math.Min(claim.Attempts,20));
                if(code!="STORAGE_PROCESSING_LEASE_LOST")await repository.ReleaseAsync(scope,claim,paused,code,delay,CancellationToken.None);
            }
            finally { heartbeatStop.Cancel();try{await heartbeat;}catch(OperationCanceledException){} }
        }
        return page.Count==1?page[^1].Id:0;
    }
    private async Task Heartbeat(StorageProcessingScope scope,StorageProcessingBackfill claim,CancellationToken stop,CancellationTokenSource work) {
        try {
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1,options.Value.LeaseSeconds/3)));
            while(await timer.WaitForNextTickAsync(stop))if(!await repository.RenewAsync(scope,claim,options.Value.LeaseSeconds,stop)){work.Cancel();return;}
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch{work.Cancel();}
    }
}

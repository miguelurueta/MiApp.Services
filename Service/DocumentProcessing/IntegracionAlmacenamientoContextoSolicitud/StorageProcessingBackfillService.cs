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
    Task<StorageProcessingBackfill> StartAsync(string cabinet, string idempotencyKey, int batchSize, string requestId, CancellationToken token = default);
    Task<StorageProcessingBackfill> ResumeAsync(string cabinet, long id, long revision, string requestId, CancellationToken token = default);
    Task<long> RunPageAsync(string serverAlias, long afterOperationId = 0, CancellationToken token = default);
}

public sealed class StorageProcessingBackfillService(ICurrentUserService currentUser, IStorageProcessingIdentityResolver identities,
    IOptions<StorageProcessingOptions> integration,IOptions<StorageProcessingDispatchOptions> options,
    IStorageProcessingPolicyRepository policies,IStorageProcessingBackfillRepository repository,
    IStorageProcessingBackfillPreparation preparation,ILogger<StorageProcessingBackfillService> logger) : IStorageProcessingBackfillService
{
    private int Actor(string requestId) {
        if(!currentUser.HasPermission("gd.manager.configuracion"))throw new SecurityException("STORAGE_PROCESSING_ADMIN_REQUIRED");
        if(!Regex.IsMatch(requestId,@"\A[A-Za-z0-9:_-]{1,120}\z"))throw new StorageProcessingException("STORAGE_PROCESSING_REQUEST_ID_INVALID");
        return currentUser.ResolveUsuarioIdOrThrow();
    }
    private async Task<bool> Allowed(StorageProcessingIdentity identity,CancellationToken token) {
        var basis=await policies.GetAsync(identity.Scope,"",token);var cabinet=await policies.GetAsync(identity.Scope,identity.Cabinet,token);
        return integration.Value.Enabled && (cabinet?.Mode=="enabled" || (cabinet?.Mode??"inherit")=="inherit" && basis?.Mode=="enabled")
            && basis?.Paused!=true && cabinet?.Paused!=true;
    }
    public async Task<StorageProcessingBackfill> StartAsync(string cabinet,string idempotencyKey,int batchSize,string requestId,CancellationToken token=default) {
        var actor=Actor(requestId);
        var identity=await identities.ResolveAsync(currentUser.ResolveAliasOrThrow(),cabinet,1,token);
        var row=await repository.StartAsync(identity,idempotencyKey,batchSize,actor,requestId,token,initiallyPaused:!await Allowed(identity,token));
        logger.LogInformation("StorageProcessing requestId={RequestId} operationId={OperationId} usuarioId={UsuarioId} stage={Stage} operation={Operation} metaStatus={MetaStatus}",requestId,row.Id,actor,"backfill","Start",row.Status);
        return row;
    }
    public async Task<StorageProcessingBackfill> ResumeAsync(string cabinet,long id,long revision,string requestId,CancellationToken token=default) {
        var actor=Actor(requestId);var identity=await identities.ResolveAsync(currentUser.ResolveAliasOrThrow(),cabinet,1,token);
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

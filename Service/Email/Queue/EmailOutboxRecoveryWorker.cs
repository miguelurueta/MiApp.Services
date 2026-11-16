using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
namespace MiApp.Services.Service.Email.Queue;
public sealed class EmailOutboxRecoveryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory; private readonly EmailQueueOptions _options; private readonly ILogger<EmailOutboxRecoveryWorker> _logger; private readonly string _dbAlias;
    public EmailOutboxRecoveryWorker(IServiceScopeFactory scopeFactory,IOptions<EmailQueueOptions> options,ILogger<EmailOutboxRecoveryWorker> logger,IOptions<MiApp.Services.Service.Email.EmailDispatchOptions> dispatchOptions){_scopeFactory=scopeFactory;_options=options.Value;_logger=logger;_dbAlias=(dispatchOptions.Value.DefaultDbAlias?.Trim() ?? "");if(string.IsNullOrWhiteSpace(_dbAlias))throw new InvalidOperationException("El alias del despacho es obligatorio.");}
    protected override async Task ExecuteAsync(CancellationToken ct){while(!ct.IsCancellationRequested){try{await using var scope=_scopeFactory.CreateAsyncScope();await scope.ServiceProvider.GetRequiredService<EmailOutboxRecoveryService>().RecuperarAsync(_dbAlias,ct);}catch(OperationCanceledException) when(ct.IsCancellationRequested){break;}catch(Exception ex){_logger.LogError("Email worker stage=recovery errorCode=EMAIL_RECOVERY_FAILED");}await Task.Delay(TimeSpan.FromSeconds(_options.RecoveryIntervalSeconds),ct);}}
}
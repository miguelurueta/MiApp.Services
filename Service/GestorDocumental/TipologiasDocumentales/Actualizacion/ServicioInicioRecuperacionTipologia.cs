using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Ejecuta el mantenimiento propio al iniciar el módulo y periódicamente, sin usar workers de almacenamiento.</summary>
public sealed class ServicioInicioRecuperacionTipologia : BackgroundService
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioInicioRecuperacionTipologia> _logger;

    /// <summary>Recibe recuperación y logging seguro; no recibe rutas ni cadenas de conexión.</summary>
    /// <param name="ambitos">Crea un ámbito independiente para los servicios SQL del barrido.</param>
    /// <param name="logger">Logger que recibe únicamente conteos y códigos controlados.</param>
    public ServicioInicioRecuperacionTipologia(IServiceScopeFactory ambitos,
        ILogger<ServicioInicioRecuperacionTipologia> logger) { _ambitos = ambitos; _logger = logger; }

    /// <summary>Inicia el primer barrido y limita cada intento a dos minutos; los pendientes se conservan para otra pasada.</summary>
    /// <param name="stoppingToken">Cancelación del host; no permite inferir rollback ni eliminar respaldos.</param>
    /// <returns>Tarea del servicio hasta detenerse el host.</returns>
    /// <remarks>Nombre impuesto por Microsoft.Extensions.Hosting.BackgroundService.ExecuteAsync; excepción LEG-07.</remarks>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var periodo = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            var reloj = Stopwatch.StartNew();
            var correlacion = Guid.NewGuid().ToString("N");
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            limite.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                using var ambito = _ambitos.CreateScope();
                var resultado = await ambito.ServiceProvider.GetRequiredService<IRecuperadorActualizacionTipologia>()
                    .RecuperarUbicacionesConfiguradasAsync(limite.Token).ConfigureAwait(false);
                _logger.LogInformation("tipologias.recuperacion requestId={RequestId} stage={Stage} operation={Operation} metaStatus={MetaStatus} durationMs={DurationMs} revisadas={Revisadas} recuperadas={Recuperadas} pendientes={Pendientes}",
                    correlacion, "recovery", "RecuperarActualizacionTipologia", resultado.Pendientes == 0 ? "ok" : "pending",
                    reloj.ElapsedMilliseconds, resultado.Revisadas, resultado.Recuperadas, resultado.Pendientes);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                _logger.LogWarning("tipologias.recuperacion requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs}",
                    correlacion, "recovery", "RecuperarActualizacionTipologia", "TIPDOC-UPD-RECOVERY-PENDING", "pending", reloj.ElapsedMilliseconds);
            }
        } while (await periodo.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}

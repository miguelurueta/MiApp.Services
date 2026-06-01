using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability
{
    public static class StorageStageTimer
    {
        public static async Task<T> MeasureAsync<T>(
            ILogger logger,
            string stage,
            StoragePerfContext context,
            Func<Task<T>> action)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            if (string.IsNullOrWhiteSpace(stage))
            {
                throw new ArgumentException("Stage requerido", nameof(stage));
            }

            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            var effectiveContext = context ?? new StoragePerfContext();
            var stopwatch = Stopwatch.StartNew();
            try
            {
                return await action();
            }
            catch (Exception ex)
            {
                LogError(logger, ex, stage, effectiveContext, stopwatch.ElapsedMilliseconds);
                throw;
            }
            finally
            {
                stopwatch.Stop();
                LogInformation(logger, stage, effectiveContext, stopwatch.ElapsedMilliseconds);
            }
        }

        public static async Task MeasureAsync(
            ILogger logger,
            string stage,
            StoragePerfContext context,
            Func<Task> action)
        {
            await MeasureAsync(
                logger,
                stage,
                context,
                async () =>
                {
                    await action();
                    return true;
                });
        }

        public static T Measure<T>(
            ILogger logger,
            string stage,
            StoragePerfContext context,
            Func<T> action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return MeasureAsync(logger, stage, context, () => Task.FromResult(action()))
                .GetAwaiter()
                .GetResult();
        }

        public static void Measure(
            ILogger logger,
            string stage,
            StoragePerfContext context,
            Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            MeasureAsync(
                    logger,
                    stage,
                    context,
                    () =>
                    {
                        action();
                        return Task.CompletedTask;
                    })
                .GetAwaiter()
                .GetResult();
        }

        private static void LogInformation(
            ILogger logger,
            string stage,
            StoragePerfContext context,
            long durationMs)
        {
            logger.LogInformation(
                "StoragePerf requestId={RequestId} stage={Stage} durationMs={DurationMs} nombreGabinete={NombreGabinete} usuarioId={UsuarioId} idAlmacen={IdAlmacen} idExpediente={IdExpediente} disco={Disco} carpeta={Carpeta}",
                context.RequestId,
                stage,
                durationMs,
                context.NombreGabinete,
                context.UsuarioId,
                context.IdAlmacen,
                context.IdExpediente,
                context.Disco,
                context.Carpeta);
        }

        private static void LogError(
            ILogger logger,
            Exception exception,
            string stage,
            StoragePerfContext context,
            long durationMs)
        {
            logger.LogError(
                exception,
                "StoragePerfError requestId={RequestId} stage={Stage} durationMs={DurationMs} nombreGabinete={NombreGabinete} usuarioId={UsuarioId} idAlmacen={IdAlmacen} idExpediente={IdExpediente}",
                context.RequestId,
                stage,
                durationMs,
                context.NombreGabinete,
                context.UsuarioId,
                context.IdAlmacen,
                context.IdExpediente);
        }
    }
}

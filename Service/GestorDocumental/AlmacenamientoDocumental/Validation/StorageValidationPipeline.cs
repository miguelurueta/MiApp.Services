using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class StorageValidationPipeline : IStorageValidationPipeline
    {
        private readonly IReadOnlyList<IStorageValidator> _validators;
        private readonly ILogger<StorageValidationPipeline> _logger;

        public StorageValidationPipeline(
            IEnumerable<IStorageValidator> validators,
            ILogger<StorageValidationPipeline> logger)
        {
            _validators = validators.OrderBy(v => v.Order).ToList();
            _logger = logger;
        }

        public async Task<StorageValidationResult> ValidateAsync(StorageContext context)
        {
            var sw = Stopwatch.StartNew();
            var errors = new List<StorageError>();
            var perfContext = new StoragePerfContext
            {
                RequestId = context?.RequestId,
                NombreGabinete = context?.NombreGabinete,
                UsuarioId = context?.UsuarioId,
                IdExpediente = context?.Command?.StorageExpediente?.IdExpediente
            };

            _logger.LogInformation(
                "Inicio ValidationPipeline requestId={RequestId} usuarioId={UsuarioId} alias={Alias} nombreGabinete={NombreGabinete} tipoAlmacenamiento={TipoAlmacenamiento} cantidadDocumentos={CantidadDocumentos}",
                context?.RequestId,
                context?.UsuarioId,
                context?.DefaultDbAlias,
                context?.NombreGabinete,
                context?.Command?.TipoAlmacenamiento,
                context?.Command?.StorageDocumentos?.Count ?? 0);

            if (context == null)
            {
                errors.Add(new StorageError { Code = "CTX_REQUIRED", Message = "StorageContext requerido" });
                return new StorageValidationResult { IsValid = false, Errors = errors };
            }

            foreach (var validator in _validators)
            {
                await StorageStageTimer.MeasureAsync(
                    _logger,
                    $"validation.{validator.GetType().Name}",
                    perfContext,
                    () => validator.ValidateAsync(context, errors));
            }

            sw.Stop();
            if (errors.Count > 0)
            {
                foreach (var error in errors)
                {
                    _logger.LogWarning(
                        "Storage validation error requestId={RequestId} code={ErrorCode} message={ErrorMessage}",
                        context.RequestId,
                        error.Code,
                        error.Message);
                }
            }

            _logger.LogInformation(
                "Fin ValidationPipeline requestId={RequestId} cantidadErrores={CantidadErrores} fase=Validation duracionMs={DuracionMs}",
                context.RequestId,
                errors.Count,
                sw.ElapsedMilliseconds);
            _logger.LogInformation(
                "StoragePerf requestId={RequestId} stage={Stage} durationMs={DurationMs} nombreGabinete={NombreGabinete} usuarioId={UsuarioId} idAlmacen={IdAlmacen} idExpediente={IdExpediente} disco={Disco} carpeta={Carpeta}",
                context.RequestId,
                "validation.total",
                sw.ElapsedMilliseconds,
                context.NombreGabinete,
                context.UsuarioId,
                null,
                context.Command?.StorageExpediente?.IdExpediente,
                null,
                null);

            return new StorageValidationResult
            {
                IsValid = errors.Count == 0,
                Errors = errors
            };
        }
    }
}

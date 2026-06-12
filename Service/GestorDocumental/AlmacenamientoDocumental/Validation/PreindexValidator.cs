using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.IO;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class PreindexValidator : BaseStorageValidator
    {
        private readonly IStoragePreindexResolver _preindexResolver;
        private readonly IStoragePreindexReader _preindexReader;
        private readonly IStoragePreindexIntegrator _preindexIntegrator;
        private readonly ILogger<PreindexValidator> _logger;

        public PreindexValidator(
            IStoragePreindexResolver preindexResolver,
            IStoragePreindexReader preindexReader,
            IStoragePreindexIntegrator preindexIntegrator,
            ILogger<PreindexValidator> logger)
        {
            _preindexResolver = preindexResolver;
            _preindexReader = preindexReader;
            _preindexIntegrator = preindexIntegrator;
            _logger = logger;
        }

        public override int Order => 60;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context.Command == null)
            {
                return;
            }

            if (context.Command.TipoAlmacenamiento != TipoAlmacenamientoEnum.BatchPreindex)
            {
                return;
            }

            try
            {
                var resolved = _preindexResolver.Resolve(context);
                if (!resolved.Found)
                {
                    _logger.LogWarning("Preindex no encontrado requestId={RequestId}", context.RequestId);
                    AddError(errors, "PREINDEX_NOT_FOUND", "Documento sin preindexacion");
                    return;
                }

                var result = await _preindexReader.ReadAsync(resolved);
                if (!result.Found)
                {
                    _logger.LogWarning("Preindex no encontrado requestId={RequestId}", context.RequestId);
                    AddError(errors, "PREINDEX_NOT_FOUND", "Documento sin preindexacion");
                    return;
                }

                context.PreindexValues = result.Values;
                _preindexIntegrator.Integrate(context, result);
            }
            catch (InvalidOperationException ex) when (ex.Message == "PREINDEX_PATH_INVALID")
            {
                AddError(errors, "PREINDEX_PATH_INVALID", "Ruta temporal invalida");
            }
            catch (InvalidOperationException ex) when (ex.Message == "PREINDEX_FIELDS_EMPTY")
            {
                AddError(errors, "PREINDEX_FIELDS_EMPTY", "No hay campos de indexacion para integrar preindex");
            }
            catch (InvalidOperationException ex) when (ex.Message == "PREINDEX_FIELDS_MISMATCH")
            {
                AddError(errors, "PREINDEX_FIELDS_MISMATCH", "Cantidad de valores preindex no coincide con campos de indexacion");
            }
            catch (FormatException)
            {
                AddError(errors, "PREINDEX_INVALID_FORMAT", "Formato de preindex invalido");
            }
            catch (IOException)
            {
                AddError(errors, "PREINDEX_READ_ERROR", "Error leyendo preindex");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class PreindexValidator : BaseStorageValidator
    {
        private readonly IStoragePreindexReader _preindexReader;
        private readonly ILogger<PreindexValidator> _logger;

        public PreindexValidator(
            IStoragePreindexReader preindexReader,
            ILogger<PreindexValidator> logger)
        {
            _preindexReader = preindexReader;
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
                var result = await _preindexReader.ReadAsync(context);
                if (!result.Found)
                {
                    _logger.LogWarning("Preindex no encontrado requestId={RequestId}", context.RequestId);
                    AddError(errors, "PREINDEX_NOT_FOUND", "Documento sin preindexacion");
                    return;
                }

                context.PreindexValues = result.Values;
            }
            catch (InvalidOperationException ex) when (ex.Message == "PREINDEX_PATH_INVALID")
            {
                AddError(errors, "PREINDEX_PATH_INVALID", "Ruta temporal invalida");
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

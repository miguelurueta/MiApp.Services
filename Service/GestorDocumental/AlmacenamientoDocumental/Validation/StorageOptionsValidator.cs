using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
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
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Options;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class StorageOptionsValidator : BaseStorageValidator
    {
        private readonly IStorageOptionsResolver _optionsResolver;
        private readonly ILogger<StorageOptionsValidator> _logger;

        public StorageOptionsValidator(
            IStorageOptionsResolver optionsResolver,
            ILogger<StorageOptionsValidator> logger)
        {
            _optionsResolver = optionsResolver;
            _logger = logger;
        }

        public override int Order => 80;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context.Command == null)
            {
                return;
            }

            try
            {
                var options = await _optionsResolver.ResolveAsync(context.NombreGabinete, context.DefaultDbAlias);
                context.ResolvedOptions = options;

                if (!options.AplicaInventarioDocumental)
                {
                    return;
                }

                var inventario = context.Command.StorageInventario;
                if (inventario == null)
                {
                    AddError(errors, "INV_REQUIRED", "Inventario requerido por configuracion del gabinete");
                    return;
                }

                if (inventario.IdUsuarioGestion <= 0)
                {
                    AddError(errors, "INV_USER_REQUIRED", "Inventario.IdUsuarioGestion debe ser mayor a cero");
                }

                if (inventario.IdEmpresa <= 0)
                {
                    AddError(errors, "INV_EMPRESA_REQUIRED", "Inventario.IdEmpresa debe ser mayor a cero");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resolviendo opciones de almacenamiento requestId={RequestId}", context.RequestId);
                AddError(errors, "STORAGE_OPTIONS", "Error resolviendo opciones legacy del gabinete");
            }
        }
    }
}

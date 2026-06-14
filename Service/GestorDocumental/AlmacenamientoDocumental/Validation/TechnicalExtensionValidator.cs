using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;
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
namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class TechnicalExtensionValidator : BaseStorageValidator
    {
        private readonly IStorageExtensionResolver _extensionResolver;

        public TechnicalExtensionValidator(IStorageExtensionResolver extensionResolver)
        {
            _extensionResolver = extensionResolver;
        }

        public override int Order => 35;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            var extension = context.Command?.StorageDocumentos?.Count > 0
                ? context.Command.StorageDocumentos[0].Extension
                : null;

            if (string.IsNullOrWhiteSpace(extension))
            {
                AddError(errors, "DOC_EXTENSION_REQUIRED", "El documento principal debe incluir extensión");
                return;
            }

            try
            {
                context.ExtensionClassification = await _extensionResolver.ResolveByExtensionAsync(
                    extension,
                    context.DefaultDbAlias);
            }
            catch (InvalidOperationException ex)
            {
                AddError(errors, "EXTENSION_MAPPING_NOT_FOUND", ex.Message);
            }
        }
    }
}

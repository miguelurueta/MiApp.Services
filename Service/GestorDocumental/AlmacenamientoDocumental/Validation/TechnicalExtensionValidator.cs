using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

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
            var extension = context.Command?.Documentos?.Count > 0
                ? context.Command.Documentos[0].Extension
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

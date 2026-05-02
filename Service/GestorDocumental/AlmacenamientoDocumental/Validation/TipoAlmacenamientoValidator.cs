using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class TipoAlmacenamientoValidator : BaseStorageValidator
    {
        public override int Order => 40;

        public override Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            var tipo = context.Command?.TipoAlmacenamiento;
            if (tipo == null)
            {
                return Task.CompletedTask;
            }

            if (!Enum.IsDefined(typeof(TipoAlmacenamientoEnum), tipo.Value))
            {
                AddError(errors, "TIPO_ALMACENAMIENTO_INVALID", "TipoAlmacenamiento invalido");
            }

            return Task.CompletedTask;
        }
    }
}

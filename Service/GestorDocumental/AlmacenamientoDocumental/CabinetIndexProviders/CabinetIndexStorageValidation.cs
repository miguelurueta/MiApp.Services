using System.Collections.Generic;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    internal static class CabinetIndexStorageValidation
    {
        public static StorageValidationException Exception(string code, string message)
        {
            return new StorageValidationException(
                new List<StorageError>
                {
                    new StorageError
                    {
                        Code = code,
                        Message = message,
                        Phase = StoragePhase.Validation
                    }
                });
        }
    }
}

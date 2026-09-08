using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public sealed class StorageIdentityPolicy : IStorageIdentityPolicy
    {
        private static readonly long[] AllowedTamDisc = [572523149, 4310948432];
        private readonly StorageFolderPolicyOptions _options;

        public StorageIdentityPolicy(IOptions<StorageFolderPolicyOptions>? options = null)
        {
            _options = options?.Value ?? new StorageFolderPolicyOptions();
            _options.Validate();
        }

        public StorageIdentityReservationResult Calculate(SystemStorageRow current, int numeroPaginasDocumento)
        {
            if (current.Disco <= 0)
            {
                throw new StorageTransactionException("Valor de disco invalido en system1");
            }

            if (current.ProxId <= 0)
            {
                throw new StorageTransactionException("Valor de proxid invalido en system1");
            }

            if (current.NumCarp <= 0)
            {
                throw new StorageTransactionException("Valor de numcarp invalido en system1");
            }

            if (current.NumPagCarp < 0)
            {
                throw new StorageTransactionException("Valor de NUMPAG_CARP invalido en system1");
            }

            if (numeroPaginasDocumento <= 0)
            {
                throw new StorageTransactionException("numeroPaginasDocumento invalido");
            }

            if (!AllowedTamDisc.Contains(current.TamDisc))
            {
                throw new StorageTransactionException($"TamDisc no permitido por regla legacy: {current.TamDisc}");
            }

            var idAlmacen = current.ProxId + 1;
            var rotarCarpeta = current.NumPagCarp + numeroPaginasDocumento > _options.MaxPaginasPorCarpeta;
            var newFolder = rotarCarpeta ? current.NumCarp + 1 : current.NumCarp;
            var newFolderPages = rotarCarpeta
                ? numeroPaginasDocumento
                : current.NumPagCarp + numeroPaginasDocumento;

            if (newFolder > _options.MaxNumeroCarpeta)
            {
                throw new StorageTransactionException("Limite de carpetas alcanzado para el disco/gabinete");
            }

            return new StorageIdentityReservationResult
            {
                Identity = new StorageIdentityModel
                {
                    IdAlmacen = idAlmacen,
                    Disco = current.Disco,
                    Carpeta = newFolder,
                    NumeroPaginasCarpeta = newFolderPages
                },
                PreviousProxId = current.ProxId,
                NewProxId = idAlmacen,
                PreviousFolder = current.NumCarp,
                NewFolder = newFolder,
                PreviousFolderPages = current.NumPagCarp,
                NewFolderPages = newFolderPages,
                TamDisc = current.TamDisc,
                MaxPaginasPorCarpeta = _options.MaxPaginasPorCarpeta,
                MaxNumeroCarpeta = _options.MaxNumeroCarpeta,
                WarnNumeroCarpetaDesde = _options.WarnNumeroCarpetaDesde
            };
        }
    }
}

using System;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public interface IStorageDiskQuotaPolicy
    {
        void ValidateDiskAvailable(DiskQuotaStatusModel? status, long tamDisc);
    }

    public sealed class StorageDiskQuotaPolicy : IStorageDiskQuotaPolicy
    {
        private const long LegacyThresholdTamDisc = 572523149;
        private const int LegacyMaxImagesLargeDisk = 80000;
        private const int LegacyMaxImagesSmallDisk = 7500;

        public void ValidateDiskAvailable(DiskQuotaStatusModel? status, long tamDisc)
        {
            if (status == null)
            {
                throw new StorageTransactionException("Disco no configurado en disco_detalle");
            }

            if (status.NumeroImagenesIsNull)
            {
                throw new StorageTransactionException(
                    $"El disco {status.Disco} no esta sincronizado para alamcenar contacte a su administrador estado null");
            }

            if (status.NumeroImagenes == 0)
            {
                throw new StorageTransactionException(
                    $"El disco {status.Disco} no esta sincronizado para alamcenar contacte a su administrador");
            }

            if (tamDisc > LegacyThresholdTamDisc && status.NumeroImagenes > LegacyMaxImagesLargeDisk)
            {
                throw new StorageTransactionException($"Disco {status.Disco} Sobrepaso el limite de capacidad");
            }

            if (tamDisc < LegacyThresholdTamDisc && status.NumeroImagenes > LegacyMaxImagesSmallDisk)
            {
                throw new StorageTransactionException($"Disco {status.Disco} Sobrepaso el limite de capacidad");
            }

            // Compatibilidad opcional: algunos ambientes mantienen ESTADO_DISCO y marcan SL explícitamente.
            if (string.Equals(status.EstadoDisco, "SL", StringComparison.OrdinalIgnoreCase))
            {
                throw new StorageTransactionException($"Disco {status.Disco} Sobrepaso el limite de capacidad");
            }
        }
    }
}

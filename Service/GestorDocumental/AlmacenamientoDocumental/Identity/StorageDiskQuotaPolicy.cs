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

        }
    }
}

using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.IO;
using System.Globalization;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StorageFileWriter : IStorageFileWriter
    {
        private readonly IStoragePathResolver _pathResolver;
        private readonly ILogger<StorageFileWriter> _logger;

        public StorageFileWriter(IStoragePathResolver pathResolver, ILogger<StorageFileWriter> logger)
        {
            _pathResolver = pathResolver;
            _logger = logger;
        }

        public async Task<string> CopyAsync(StorageFilePlanModel plan, StorageCompensationPlan compensationPlan, string requestId)
        {
            if (plan == null)
            {
                throw new StoragePhysicalException("StorageFilePlanModel requerido");
            }

            if (compensationPlan == null)
            {
                throw new StoragePhysicalException("StorageCompensationPlan requerido");
            }

            var rutaFinalRelative = Path.IsPathRooted(plan.RutaFinal)
                ? Path.GetRelativePath(plan.StorageRoot, plan.RutaFinal)
                : plan.RutaFinal;

            var rutaFinal = _pathResolver.ResolveSafePath(plan.StorageRoot, rutaFinalRelative);
            Directory.CreateDirectory(rutaFinal);
            compensationPlan.DirectoriosCreados.Add(rutaFinal);

            var firstDestination = string.Empty;
            for (var i = 0; i < plan.ArchivosOrigen.Count; i++)
            {
                var source = plan.ArchivosOrigen[i];
                if (!File.Exists(source))
                {
                    throw new StoragePhysicalException($"Archivo temporal no existe: {Path.GetFileName(source)}");
                }

                var destinationName = i == 0
                    ? plan.NombreArchivoPrincipal
                    : $"{Path.GetFileNameWithoutExtension(plan.NombreArchivoPrincipal)}.{(i - 1).ToString("D4", CultureInfo.InvariantCulture)}";
                var destination = Path.Combine(rutaFinal, destinationName);
                var tempDestination = destination + ".tmp";

                if (File.Exists(destination))
                {
                    throw new StoragePhysicalException($"Archivo destino ya existe: {destinationName}");
                }

                await using (var sourceStream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                await using (var destinationStream = new FileStream(tempDestination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await sourceStream.CopyToAsync(destinationStream);
                }

                File.Move(tempDestination, destination, overwrite: false);
                compensationPlan.ArchivosTemporales.Add(tempDestination);
                compensationPlan.ArchivosFinales.Add(destination);

                if (i == 0)
                {
                    firstDestination = destination;
                }

                _logger.LogInformation(
                    "archivo copiado requestId={RequestId} source={SourceFile} destination={DestinationFile}",
                    requestId,
                    Path.GetFileName(source),
                    Path.GetFileName(destination));
            }

            return firstDestination;
        }
    }
}

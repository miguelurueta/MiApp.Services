using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Security.Cryptography;
using System.Text;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public sealed class ExpedienteIndiceXmlBuilder : IExpedienteIndiceXmlBuilder
    {
        public ExpedienteIndiceXmlDocumentModel Build(
            StorageContext context,
            StorageTransactionResult transactionResult,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (transactionResult == null)
            {
                throw new ArgumentNullException(nameof(transactionResult));
            }

            if (naming == null)
            {
                throw new ArgumentNullException(nameof(naming));
            }

            if (physicalPath == null)
            {
                throw new ArgumentNullException(nameof(physicalPath));
            }

            if (context.Command == null)
            {
                throw new InvalidOperationException("Command requerido para XML índice");
            }

            var expediente = context.Command.StorageExpediente
                ?? throw new InvalidOperationException("Expediente requerido para XML índice");

            var physical = context.PhysicalMetadata
                ?? throw new InvalidOperationException("Metadata física requerida para XML índice");

            var idRegistro = transactionResult.IdRegistroProduccionDocumental
                ?? throw new InvalidOperationException("IdRegistroProduccionDocumental requerido");

            var idExpediente = expediente.IdExpediente
                ?? throw new InvalidOperationException("IdExpediente requerido para XML índice");

            var numeroFolios = physical.NumeroPaginas;
            if (numeroFolios <= 0)
            {
                throw new InvalidOperationException("Número de folios inválido para XML índice");
            }

            var paginaInicial = 1;
            var paginaFinal = numeroFolios;
            var ordenDocumento = 0;

            var tipologia = ResolveTipologia(context);

            var fecha = transactionResult.FechaEjecucion == default
                ? DateTime.UtcNow
                : transactionResult.FechaEjecucion;

            var huella = GenerateSha256(idRegistro.ToString());

            return new ExpedienteIndiceXmlDocumentModel
            {
                IdRegistroProduccionDocumental = idRegistro,
                IdAlmacen = transactionResult.IdentityReservation.Identity.IdAlmacen,
                IdExpediente = idExpediente,
                NombreDocumento = NormalizeFileName(naming.NombreArchivoPrincipal),
                SegundoNombreDocumento = NormalizeFileName(naming.SegundoNombre),
                TipologiaDocumental = tipologia,
                FechaDeclaracionDocumento = fecha,
                FechaIncorporacionDocumento = fecha,
                ValorHuella = huella,
                FuncionResumen = "SHA256",
                OrdenDocumentoExpediente = ordenDocumento,
                PaginaInicial = paginaInicial,
                PaginaFinal = paginaFinal,
                Formato = NormalizeExtension(physical.Formato),
                Tamano = NormalizeTamano(physical.TamanoLegacy),
                RutaDocumento = Path.Combine(physicalPath.RutaFinal, naming.NombreArchivoPrincipal),
                NumeroFolios = numeroFolios,
                Origen = expediente.IdClaseDocumento
            };
        }

        private static string GenerateSha256(string input)
        {
            var bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
            var hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash);
        }

        private static string NormalizeTamano(string? tamano)
        {
            return (tamano ?? string.Empty).Replace(',', '.');
        }

        private static string NormalizeFileName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            var ext = Path.GetExtension(fileName);
            if (string.IsNullOrWhiteSpace(ext))
            {
                return fileName;
            }

            return Path.GetFileNameWithoutExtension(fileName) + ext.ToUpperInvariant();
        }

        private static string NormalizeExtension(string? extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return string.Empty;
            }

            return extension.StartsWith(".", System.StringComparison.Ordinal)
                ? extension.ToUpperInvariant()
                : $".{extension.ToUpperInvariant()}";
        }

        private static string ResolveTipologia(StorageContext context)
        {
            var tipologia = context.ResolvedDescriptors?.TipoDocumento;
            if (!string.IsNullOrWhiteSpace(tipologia))
            {
                return tipologia.Trim();
            }

            tipologia = context.Command?.StorageTrd?.NombreTipoDocumento;
            if (!string.IsNullOrWhiteSpace(tipologia))
            {
                return tipologia.Trim();
            }

            var idTipoDocumento = context.Command?.StorageTrd?.IdTipoDocumento;
            if (idTipoDocumento.HasValue && idTipoDocumento.Value > 0)
            {
                return idTipoDocumento.Value.ToString();
            }

            return "NA";
        }
    }
}



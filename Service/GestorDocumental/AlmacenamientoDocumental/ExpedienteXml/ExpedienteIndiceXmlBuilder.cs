using System.Security.Cryptography;
using System.Text;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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

            var expediente = context.Command.Expediente
                ?? throw new InvalidOperationException("Expediente requerido para XML índice");

            var physical = context.PhysicalMetadata
                ?? throw new InvalidOperationException("Metadata física requerida para XML índice");

            var idRegistro = transactionResult.IdRegistroProduccionDocumental
                ?? throw new InvalidOperationException("IdRegistroProduccionDocumental requerido");

            var idExpediente = expediente.IdExpediente
                ?? throw new InvalidOperationException("IdExpediente requerido para XML índice");

            var rutaDocumento = Path.Combine(
                physicalPath.RutaFinal,
                naming.NombreArchivoPrincipal);

            var numeroFolios = physical.NumeroPaginas;
            if (numeroFolios <= 0)
            {
                throw new InvalidOperationException("Número de folios inválido para XML índice");
            }

            var paginaInicial = 1;
            var paginaFinal = numeroFolios;
            var ordenDocumento = 0;

            var tipologia = context.Command.Trd?.NombreTipoDocumento;
            if (string.IsNullOrWhiteSpace(tipologia))
            {
                tipologia = context.Command.Trd?.IdTipoDocumento?.ToString() ?? "NA";
            }

            var fecha = transactionResult.FechaEjecucion == default
                ? DateTime.UtcNow
                : transactionResult.FechaEjecucion;

            var huella = GenerateSha256(idRegistro.ToString());

            return new ExpedienteIndiceXmlDocumentModel
            {
                IdRegistroProduccionDocumental = idRegistro,
                IdAlmacen = transactionResult.IdentityReservation.Identity.IdAlmacen,
                IdExpediente = idExpediente,
                NombreDocumento = naming.NombreArchivoPrincipal,
                SegundoNombreDocumento = naming.SegundoNombre,
                TipologiaDocumental = tipologia,
                FechaDeclaracionDocumento = fecha,
                FechaIncorporacionDocumento = fecha,
                ValorHuella = huella,
                FuncionResumen = "SHA256",
                OrdenDocumentoExpediente = ordenDocumento,
                PaginaInicial = paginaInicial,
                PaginaFinal = paginaFinal,
                Formato = physical.Formato,
                Tamano = physical.TamanoLegacy,
                RutaDocumento = rutaDocumento,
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
    }
}

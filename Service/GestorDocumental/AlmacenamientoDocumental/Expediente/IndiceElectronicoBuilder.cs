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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public sealed class IndiceElectronicoBuilder : IIndiceElectronicoBuilder
    {
        public IndiceElectronicoInsertModel Build(
            StorageContext context,
            long idRegistroProduccionDocumental,
            ExpedienteInfoModel expediente,
            IndiceElectronicoCalculationResult calculation,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath)
        {
            if (context == null)
            {
                throw new StorageTransactionException("StorageContext requerido");
            }

            if (context.Command == null)
            {
                throw new StorageTransactionException("Command requerido para construir índice electrónico");
            }

            if (expediente == null)
            {
                throw new StorageTransactionException("ExpedienteInfoModel requerido");
            }

            if (calculation == null)
            {
                throw new StorageTransactionException("IndiceElectronicoCalculationResult requerido");
            }

            if (naming == null)
            {
                throw new StorageTransactionException("StorageNamingResult requerido");
            }

            if (physicalPath == null)
            {
                throw new StorageTransactionException("StoragePhysicalPathModel requerido");
            }

            if (idRegistroProduccionDocumental <= 0)
            {
                throw new StorageTransactionException("IdRegistroProduccionDocumental inválido");
            }

            var tipologia = ResolveTipologia(context);
            var nombreDocumento = Required(naming.NombreArchivoPrincipal, "NombreDocumento");
            var formato = context.PhysicalMetadata?.Formato ?? context.Command.StorageDocumentos.FirstOrDefault()?.Extension?.Trim() ?? string.Empty;
            var rutaDocumento = NormalizePathForDb(Path.Combine(Required(physicalPath.RutaFinal, "RutaFinal"), nombreDocumento));
            var fechaUtc = DateTime.UtcNow;
            var hash = ComputeSha256(
                idRegistroProduccionDocumental,
                expediente.IdExpediente,
                nombreDocumento,
                calculation.NuevoOrden,
                calculation.PaginaInicial,
                calculation.PaginaFinal,
                calculation.NumeroFolios,
                rutaDocumento);

            return new IndiceElectronicoInsertModel
            {
                IdRegistroProduccionDocumental = idRegistroProduccionDocumental,
                IdExpediente = expediente.IdExpediente,
                NombreDocumento = nombreDocumento,
                TipologiaDocumental = Required(tipologia, "TipologiaDocumental"),
                FechaDeclaracionDocumento = fechaUtc,
                FechaIncorporacionDocumento = fechaUtc,
                ValorHuella = hash,
                FuncionResumen = "SHA256",
                OrdenDocumentoExpedicion = calculation.NuevoOrden,
                PaginaInicial = calculation.PaginaInicial,
                PaginaFinal = calculation.PaginaFinal,
                Formato = formato,
                DimensionKb = context.PhysicalMetadata?.TamanoLegacy ?? string.Empty,
                Origen = "STORAGE_ENGINE",
                RutaDocumento = rutaDocumento,
                NumeroFolios = calculation.NumeroFolios,
                SegundoNombre = naming.SegundoNombre ?? string.Empty
            };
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

        private static string ComputeSha256(params object[] parts)
        {
            var payload = string.Join("|", parts.Select(p => p?.ToString()?.Trim() ?? string.Empty));
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(bytes);
        }

        private static string Required(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new StorageTransactionException($"{field} requerido");
            }

            return value.Trim();
        }

        private static string NormalizePathForDb(string path)
        {
            return Required(path, "RutaDocumento").Replace('\\', '/');
        }
    }
}

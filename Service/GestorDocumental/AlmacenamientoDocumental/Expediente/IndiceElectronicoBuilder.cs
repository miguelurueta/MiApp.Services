using System.Security.Cryptography;
using System.Text;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public sealed class IndiceElectronicoBuilder : IIndiceElectronicoBuilder
    {
        public IndiceElectronicoInsertModel Build(
            StorageContext context,
            long idRegistroProduccionDocumental,
            ExpedienteInfoModel expediente,
            IndiceElectronicoCalculationResult calculation)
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

            if (idRegistroProduccionDocumental <= 0)
            {
                throw new StorageTransactionException("IdRegistroProduccionDocumental inválido");
            }

            var tipologia = (context.Command.Trd?.IdTipoDocumento ?? 0).ToString();
            var nombreDocumento = string.IsNullOrWhiteSpace(context.NombreDocumento)
                ? context.Command.NombreDocumento
                : context.NombreDocumento;
            var formato = context.PhysicalMetadata?.Formato ?? context.Command.Documentos.FirstOrDefault()?.Extension?.Trim() ?? string.Empty;
            var rutaDocumento = BuildRutaDocumento(context);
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
                NombreDocumento = Required(nombreDocumento, "NombreDocumento"),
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
                SegundoNombre = string.Empty
            };
        }

        private static string ComputeSha256(params object[] parts)
        {
            var payload = string.Join("|", parts.Select(p => p?.ToString()?.Trim() ?? string.Empty));
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(bytes);
        }

        private static string BuildRutaDocumento(StorageContext context)
        {
            var doc = context.Command?.Documentos.FirstOrDefault();
            var archivoTemporalId = doc?.ArchivoTemporalId ?? string.Empty;

            var ruta = string.IsNullOrWhiteSpace(archivoTemporalId)
                ? context.RutaTemporalId
                : $"{context.RutaTemporalId}/{archivoTemporalId}";

            if (string.IsNullOrWhiteSpace(ruta))
            {
                throw new StorageTransactionException("RutaDocumento requerida");
            }

            return ruta.Trim();
        }

        private static string Required(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new StorageTransactionException($"{field} requerido");
            }

            return value.Trim();
        }
    }
}


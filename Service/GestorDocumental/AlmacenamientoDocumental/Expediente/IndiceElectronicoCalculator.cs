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

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public sealed class IndiceElectronicoCalculator : IIndiceElectronicoCalculator
    {
        public IndiceElectronicoCalculationResult Calculate(ExpedienteInfoModel expediente, int numeroFolios)
        {
            if (expediente == null)
            {
                throw new StorageTransactionException("ExpedienteInfoModel requerido");
            }

            if (numeroFolios <= 0)
            {
                throw new StorageTransactionException("NumeroFolios debe ser mayor a cero");
            }

            var nuevoOrden = checked(expediente.OrdenIndice + 1);
            var paginaInicial = checked(expediente.UltimaPaginaIndice + 1);
            var paginaFinal = checked(paginaInicial + numeroFolios - 1);

            if (nuevoOrden <= 0)
            {
                throw new StorageTransactionException("NuevoOrden inválido");
            }

            if (paginaInicial <= 0 || paginaFinal <= 0 || paginaFinal < paginaInicial)
            {
                throw new StorageTransactionException("Rango de páginas inválido para índice electrónico");
            }

            return new IndiceElectronicoCalculationResult
            {
                NuevoOrden = nuevoOrden,
                PaginaInicial = paginaInicial,
                PaginaFinal = paginaFinal,
                NumeroFolios = numeroFolios
            };
        }
    }
}

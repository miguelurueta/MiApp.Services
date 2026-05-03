using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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

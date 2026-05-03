using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public interface IIndiceElectronicoCalculator
    {
        IndiceElectronicoCalculationResult Calculate(ExpedienteInfoModel expediente, int numeroFolios);
    }
}

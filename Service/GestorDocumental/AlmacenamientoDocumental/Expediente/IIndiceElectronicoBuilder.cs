using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public interface IIndiceElectronicoBuilder
    {
        IndiceElectronicoInsertModel Build(
            StorageContext context,
            long idRegistroProduccionDocumental,
            ExpedienteInfoModel expediente,
            IndiceElectronicoCalculationResult calculation,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath);
    }
}

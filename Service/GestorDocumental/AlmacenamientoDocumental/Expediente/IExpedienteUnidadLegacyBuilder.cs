using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public interface IExpedienteUnidadLegacyBuilder
    {
        ExpedienteUnidadLegacyPlan Build(StorageContext context);
    }
}

using System.Data;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public interface IExpedienteUnidadLegacyService
    {
        Task<ExpedienteUnidadLegacyResult> ExecuteAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction);
    }
}

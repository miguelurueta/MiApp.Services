using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy
{
    public interface IDeleteOverridePolicy
    {
        Task<DeleteOverrideDecision> CanOverrideAsync(
            string ruleCode,
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default);
    }
}

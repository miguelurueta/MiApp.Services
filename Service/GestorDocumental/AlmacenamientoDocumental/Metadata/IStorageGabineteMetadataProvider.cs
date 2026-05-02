using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public interface IStorageGabineteMetadataProvider
    {
        Task<IReadOnlyList<GabineteFieldMetadata>> GetFieldsAsync(string nombreGabinete, string defaultDbAlias);
    }
}

using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email;

public interface IIdempotencyKeyFactory
{
    string Crear(RaEmailOutbox correo, string defaultDbAlias);
    bool EsEquivalente(RaEmailOutbox original, RaEmailOutbox candidato, bool strict);
}

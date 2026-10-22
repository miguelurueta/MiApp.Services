using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

// Compatibility facade: token bytes and validation have a single implementation.
public static class ExpedienteRowVersionCodec
{
    public static string Encode(DateTime value) => ExpedienteRowVersionTokenCodec.Encode(value);

    public static bool TryDecode(string? token, out DateTime value) =>
        ExpedienteRowVersionTokenCodec.TryDecode(token, out value);
}

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability
{
    public sealed class StoragePerfContext
    {
        public string? RequestId { get; init; }
        public string? NombreGabinete { get; init; }
        public int? UsuarioId { get; init; }
        public long? IdAlmacen { get; init; }
        public long? IdExpediente { get; init; }
        public string? Disco { get; init; }
        public string? Carpeta { get; init; }

        public StoragePerfContext WithStorageIdentity(long? idAlmacen, int? disco, int? carpeta)
        {
            return new StoragePerfContext
            {
                RequestId = RequestId,
                NombreGabinete = NombreGabinete,
                UsuarioId = UsuarioId,
                IdAlmacen = idAlmacen ?? IdAlmacen,
                IdExpediente = IdExpediente,
                Disco = disco?.ToString() ?? Disco,
                Carpeta = carpeta?.ToString() ?? Carpeta
            };
        }

        public StoragePerfContext WithExpediente(long? idExpediente)
        {
            return new StoragePerfContext
            {
                RequestId = RequestId,
                NombreGabinete = NombreGabinete,
                UsuarioId = UsuarioId,
                IdAlmacen = IdAlmacen,
                IdExpediente = idExpediente ?? IdExpediente,
                Disco = Disco,
                Carpeta = Carpeta
            };
        }
    }
}

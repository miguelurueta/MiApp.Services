using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.ContextoDocumental;

namespace MiApp.Services.Service.GestorDocumental.ContextoDocumental;

/// <summary>Resuelve referencias del contexto de Producción sin duplicar sus validaciones de negocio.</summary>
/// <param name="repository">Lector de referencias persistidas del listado.</param>
public sealed class ProduccionListadoContextResolver(IReferenciasContextoListadoRepository repository) : IContextoDocumentalResolver
{
    public ContextoDocumentalResolutionSource Source => ContextoDocumentalResolutionSource.Produccion;
    /// <summary>Recupera las referencias de registro, expediente, gabinete y documento de Producción.</summary>
    /// <param name="request">Contexto autenticado y referencias técnicas validadas.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas.</param>
    /// <returns>Referencia única o rechazo técnico; ResolveAsync conserva la interfaz común existente.</returns>
    public Task<ContextoDocumentalQueryResult> ResolveAsync(ContextoDocumentalRequest request, CancellationToken cancellationToken) =>
        repository.ResolverReferenciaProduccionAsync(request.ReferenciaOrigen!, request.DefaultAlias, cancellationToken);
}

/// <summary>Resuelve gabinete y documento de DocuArchi sin implementar el módulo o sus operaciones.</summary>
/// <param name="repository">Lector de referencias persistidas del listado.</param>
public sealed class DocuarchiListadoContextResolver(IReferenciasContextoListadoRepository repository) : IContextoDocumentalResolver
{
    public ContextoDocumentalResolutionSource Source => ContextoDocumentalResolutionSource.Docuarchi;
    /// <summary>Contrasta el documento con su gabinete registrado.</summary>
    /// <param name="request">Contexto autenticado y referencias técnicas validadas.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas.</param>
    /// <returns>Referencia única o rechazo técnico; ResolveAsync conserva la interfaz común existente.</returns>
    public Task<ContextoDocumentalQueryResult> ResolveAsync(ContextoDocumentalRequest request, CancellationToken cancellationToken) =>
        repository.ResolverReferenciaDocuarchiAsync(request.ReferenciaOrigen!, request.DefaultAlias, cancellationToken);
}

/// <summary>Resuelve el documento actual referenciado por Migración, sin ejecutar migraciones.</summary>
/// <param name="repository">Lector de referencias persistidas del listado.</param>
public sealed class MigracionListadoContextResolver(IReferenciasContextoListadoRepository repository) : IContextoDocumentalResolver
{
    public ContextoDocumentalResolutionSource Source => ContextoDocumentalResolutionSource.Migracion;
    /// <summary>Recupera la referencia persistida de Migración sin fabricar un radicado.</summary>
    /// <param name="request">Contexto autenticado y referencias técnicas validadas.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas.</param>
    /// <returns>Referencia única o rechazo técnico; ResolveAsync conserva la interfaz común existente.</returns>
    public Task<ContextoDocumentalQueryResult> ResolveAsync(ContextoDocumentalRequest request, CancellationToken cancellationToken) =>
        repository.ResolverReferenciaMigracionAsync(request.ReferenciaOrigen!, request.DefaultAlias, cancellationToken);
}

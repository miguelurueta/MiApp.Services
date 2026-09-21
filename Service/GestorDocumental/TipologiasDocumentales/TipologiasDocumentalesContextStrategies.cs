using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales
{
    public interface ITipologiasDocumentalesContextStrategy
    {
        string Contexto { get; }

        string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2);

        Task<ContextoTipologiaResuelto> ResolverAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            TipologiasDocumentalesRequestContext context);

        Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            ContextoTipologiaResuelto resolved,
            TipologiasDocumentalesRequestContext context,
            bool version2);
    }

    public sealed record TipologiasDocumentalesContextQueryResult(
        List<ResponseDropdownDto> LegacyRows,
        List<TipologiaDocumentalDto> DetailRows,
        bool RequiereTipologia,
        string FuenteConfiguracion);

    public sealed record TipologiasDocumentalesRequestContext(
        string DefaultDbAlias,
        string DefaultWorkflowDbAlias,
        string RequestId,
        int? UsuarioId);

    public interface ITipologiasDocumentalesContextCoordinator
    {
        ITipologiasDocumentalesContextStrategy Obtener(string contexto);
        bool Contiene(string contexto);
    }

    public sealed class TipologiasDocumentalesContextCoordinator : ITipologiasDocumentalesContextCoordinator
    {
        private readonly IReadOnlyDictionary<string, ITipologiasDocumentalesContextStrategy> _strategies;

        public TipologiasDocumentalesContextCoordinator(IEnumerable<ITipologiasDocumentalesContextStrategy> strategies)
        {
            var materialized = strategies.ToArray();
            var duplicate = materialized
                .GroupBy(x => x.Contexto, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(x => x.Count() > 1);

            if (duplicate is not null)
            {
                throw new InvalidOperationException($"Duplicate Tipologias Documentales context strategy: {duplicate.Key}");
            }

            _strategies = materialized.ToDictionary(x => x.Contexto, StringComparer.OrdinalIgnoreCase);
        }

        public bool Contiene(string contexto) => _strategies.ContainsKey(contexto);

        public ITipologiasDocumentalesContextStrategy Obtener(string contexto)
        {
            if (!_strategies.TryGetValue(contexto, out var strategy))
            {
                throw new KeyNotFoundException($"Unknown Tipologias Documentales context: {contexto}");
            }

            return strategy;
        }
    }

    public abstract class TipologiasDocumentalesContextStrategyBase : ITipologiasDocumentalesContextStrategy
    {
        private readonly IContextoTipologiaResolverService _resolver;
        protected readonly ISolicitaListaTipologiasDocumentalesRepository Repository;

        protected TipologiasDocumentalesContextStrategyBase(
            IContextoTipologiaResolverService resolver,
            ISolicitaListaTipologiasDocumentalesRepository repository)
        {
            _resolver = resolver;
            Repository = repository;
        }

        public abstract string Contexto { get; }

        public abstract string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2);

        public virtual Task<ContextoTipologiaResuelto> ResolverAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            TipologiasDocumentalesRequestContext context)
        {
            return _resolver.ResolverAsync(
                request,
                Contexto,
                context.DefaultDbAlias,
                context.DefaultWorkflowDbAlias,
                context.RequestId,
                context.UsuarioId);
        }

        public abstract Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            ContextoTipologiaResuelto resolved,
            TipologiasDocumentalesRequestContext context,
            bool version2);

        protected async Task<TipologiasDocumentalesContextQueryResult> ConsultarTramiteAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            ContextoTipologiaResuelto resolved,
            TipologiasDocumentalesRequestContext context,
            bool version2,
            Func<long, bool, string, string, Task<List<ResponseDropdownDto>>> legacyQuery)
        {
            var idTipoTramite = resolved.IdTipoTramite!.Value;
            var esEntrante = TipologiasDocumentalesDireccion.EsEntranteCompatible(request.TipoPlantillaTramite);
            if (!version2)
            {
                var legacyRows = await legacyQuery(idTipoTramite, esEntrante, context.DefaultDbAlias, context.RequestId);
                return Legacy(legacyRows);
            }

            var detailRows = await Repository.SolicitaDetallePorTramiteAsync(idTipoTramite, esEntrante, context.DefaultDbAlias, context.RequestId);
            var requiere = await Repository.SolicitaPoliticaGlobalAsync(idTipoTramite, esEntrante, context.DefaultDbAlias, context.RequestId);
            return new([], detailRows, requiere, "RA_DIG_CONFIG_DIGITALIZACION");
        }

        protected static TipologiasDocumentalesContextQueryResult Legacy(List<ResponseDropdownDto> rows) =>
            new(rows, [], false, "NO_APLICA_AL_CONTEXTO");

        protected static bool Positivo(long? value) => value is > 0;
    }

    public sealed class RadicacionTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "RADICACION";
        public override string Contexto => Nombre;

        public RadicacionTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2)
        {
            if (!Positivo(request.IdTipoTramite)) return "idTipoTramite";
            if (!version2) return null;
            return TipologiasDocumentalesDireccion.TryParse(request.TipoPlantillaTramite, out _) ? null : "tipoPlantillaTramite";
        }

        public override Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            ConsultarTramiteAsync(request, resolved, context, version2, Repository.SolicitaPorRadicacionTramiteAsync);
    }

    public sealed class WorkflowTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "WORKFLOW";
        public override string Contexto => Nombre;

        public WorkflowTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2)
        {
            return Positivo(request.IdTipoTramite) || Positivo(request.IdTareaWf) ? null : "idTareaWf";
        }
        public override Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            ConsultarTramiteAsync(request, resolved, context, version2, Repository.SolicitaPorWorkflowTramiteAsync);
    }

    public sealed class GestionRespuestaTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "GESTION_RESPUESTA";
        public override string Contexto => Nombre;

        public GestionRespuestaTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2)
        {
            return Positivo(request.IdTareaWf) ? null : "idTareaWf";
        }
        public override Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            ConsultarTramiteAsync(request, resolved, context, version2, Repository.SolicitaPorWorkflowTramiteAsync);
    }

    public sealed class ProduccionTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "PRODUCCION";
        public override string Contexto => Nombre;

        public ProduccionTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2)
        {
            return request.IdExpediente is <= 0 ? "idExpediente" : null;
        }
        public override async Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            Legacy(await Repository.SolicitaPorProduccionExpedienteAsync(resolved.IdExpediente!.Value, context.DefaultDbAlias, context.RequestId));
    }

    public sealed class TrdSerieTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "TRD_SERIE";
        public override string Contexto => Nombre;

        public TrdSerieTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2) =>
            Positivo(request.IdSerie) ? null : "idSerie";
        public override async Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            Legacy(await Repository.SolicitaPorSerieAsync(resolved.IdSerie!.Value, context.DefaultDbAlias, context.RequestId));
    }

    public sealed class TrdSubSerieTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "TRD_SUBSERIE";
        public override string Contexto => Nombre;

        public TrdSubSerieTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2) =>
            Positivo(request.IdSubSerie) ? null : "idSubSerie";
        public override async Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            Legacy(await Repository.SolicitaPorSubSerieAsync(resolved.IdSubSerie!.Value, context.DefaultDbAlias, context.RequestId));
    }

    public sealed class MigracionTipologiasContextStrategy : TipologiasDocumentalesContextStrategyBase
    {
        public const string Nombre = "MIGRACION";
        public override string Contexto => Nombre;

        public MigracionTipologiasContextStrategy(IContextoTipologiaResolverService resolver, ISolicitaListaTipologiasDocumentalesRepository repository) : base(resolver, repository) { }

        public override string? Validar(SolicitaListaTipologiasDocumentalesRequest request, bool version2) =>
            Positivo(request.IdSerie) || Positivo(request.IdSubSerie) ? null : "idSerie|idSubSerie";
        public override async Task<TipologiasDocumentalesContextQueryResult> ConsultarAsync(SolicitaListaTipologiasDocumentalesRequest request, ContextoTipologiaResuelto resolved, TipologiasDocumentalesRequestContext context, bool version2) =>
            Legacy(resolved.IdSubSerie is > 0
                ? await Repository.SolicitaPorSubSerieAsync(resolved.IdSubSerie.Value, context.DefaultDbAlias, context.RequestId)
                : await Repository.SolicitaPorSerieAsync(resolved.IdSerie!.Value, context.DefaultDbAlias, context.RequestId));
    }

    public static class TipologiasDocumentalesDireccion
    {
        public static bool TryParse(string? value, out bool esEntrante)
        {
            var normalized = value?.Trim().ToUpperInvariant();
            if (normalized == "RADICACION ENTRANTE")
            {
                esEntrante = true;
                return true;
            }

            if (normalized == "RADICACION SALIENTE")
            {
                esEntrante = false;
                return true;
            }

            esEntrante = false;
            return false;
        }

        public static bool EsEntranteCompatible(string? value)
        {
            return !TryParse(value, out var esEntrante) || esEntrante;
        }
    }
}

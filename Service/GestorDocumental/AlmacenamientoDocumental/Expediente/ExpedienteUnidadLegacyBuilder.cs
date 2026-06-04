using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public sealed class ExpedienteUnidadLegacyBuilder : IExpedienteUnidadLegacyBuilder
    {
        public ExpedienteUnidadLegacyPlan Build(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (context.ResolvedOptions?.AplicaUnidadConservacion != true)
            {
                return new ExpedienteUnidadLegacyPlan
                {
                    TieneExpediente = false,
                    TieneUnidadConservacion = false,
                    NumeroFolios = 0,
                    UnidadConservaTipo = UnidadConservaTipoEnum.Ninguna
                };
            }

            if (context.Command == null)
            {
                throw new InvalidOperationException("Command requerido");
            }

            var expediente = context.Command.Expediente;
            if (expediente == null)
            {
                return new ExpedienteUnidadLegacyPlan
                {
                    TieneExpediente = false,
                    TieneUnidadConservacion = false,
                    NumeroFolios = 0,
                    UnidadConservaTipo = UnidadConservaTipoEnum.Ninguna
                };
            }

            var tieneExpediente = expediente.IdExpediente.HasValue && expediente.IdExpediente.Value > 0;
            var tieneUnidad = expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value > 0;

            if (!tieneExpediente && !tieneUnidad)
            {
                return new ExpedienteUnidadLegacyPlan
                {
                    TieneExpediente = false,
                    TieneUnidadConservacion = false,
                    NumeroFolios = 0,
                    UnidadConservaTipo = UnidadConservaTipoEnum.Ninguna
                };
            }

            if (!expediente.IdClaseDocumento.HasValue || expediente.IdClaseDocumento.Value <= 0)
            {
                throw new InvalidOperationException("Clase de documento requerida");
            }

            var physical = context.PhysicalMetadata ?? throw new InvalidOperationException("Metadata física requerida");
            if (physical.NumeroPaginas <= 0)
            {
                throw new InvalidOperationException("Número de folios inválido");
            }

            return new ExpedienteUnidadLegacyPlan
            {
                TieneExpediente = tieneExpediente,
                TieneUnidadConservacion = tieneUnidad,
                IdExpediente = expediente.IdExpediente,
                IdUnidadConservacion = expediente.IdUnidadConservacion,
                IdClaseDocumento = expediente.IdClaseDocumento,
                NumeroFolios = physical.NumeroPaginas,
                IdTipoUnidadDocumental = expediente.IdTipoUnidadDocumental ?? (tieneExpediente ? 2 : 1),
                UnidadConservaTipo = UnidadConservaTipoEnum.Ninguna
            };
        }
    }
}

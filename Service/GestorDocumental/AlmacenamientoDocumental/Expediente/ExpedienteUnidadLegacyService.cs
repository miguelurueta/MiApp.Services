using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using System.Data;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente
{
    public sealed class ExpedienteUnidadLegacyService : IExpedienteUnidadLegacyService
    {
        private readonly IExpedienteUnidadLegacyBuilder _builder;
        private readonly IExpedienteLegacyRepository _expedienteRepository;
        private readonly IUnidadConservacionLegacyRepository _unidadRepository;
        private readonly IClaseDocumentoLegacyRepository _claseRepository;
        private readonly ILogger<ExpedienteUnidadLegacyService> _logger;

        public ExpedienteUnidadLegacyService(
            IExpedienteUnidadLegacyBuilder builder,
            IExpedienteLegacyRepository expedienteRepository,
            IUnidadConservacionLegacyRepository unidadRepository,
            IClaseDocumentoLegacyRepository claseRepository,
            ILogger<ExpedienteUnidadLegacyService> logger)
        {
            _builder = builder;
            _expedienteRepository = expedienteRepository;
            _unidadRepository = unidadRepository;
            _claseRepository = claseRepository;
            _logger = logger;
        }

        public async Task<ExpedienteUnidadLegacyResult> ExecuteAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (connection == null)
            {
                throw new ArgumentNullException(nameof(connection));
            }

            if (transaction == null)
            {
                throw new ArgumentNullException(nameof(transaction));
            }

            var plan = _builder.Build(context);
            var perfContext = new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdExpediente = plan.IdExpediente
            };
            if (!plan.TieneExpediente && !plan.TieneUnidadConservacion)
            {
                return new ExpedienteUnidadLegacyResult
                {
                    Ejecutado = false,
                    NumeroFolios = 0,
                    UnidadConservaTipo = UnidadConservaTipoEnum.Ninguna
                };
            }

            var tipo = UnidadConservaTipoEnum.Ninguna;
            if (plan.TieneUnidadConservacion)
            {
                tipo = await _claseRepository.GetUnidadConservaTipoAsync(
                    plan.IdClaseDocumento!.Value,
                    context.DefaultDbAlias);

                if (tipo == UnidadConservaTipoEnum.Ninguna)
                {
                    throw new InvalidOperationException("Tipo de unidad de conservación no determinado");
                }
            }

            int? estadoExpedienteElectronico = null;

            if (plan.TieneExpediente)
            {
                var expediente = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.lockExpedienteLegacy",
                    perfContext,
                    () => _expedienteRepository.LockByIdAsync(
                        plan.IdExpediente!.Value,
                        connection,
                        transaction));

                if (expediente == null)
                {
                    throw new InvalidOperationException("Expediente no existe");
                }

                if (expediente.EstadoExpediente != 1)
                {
                    throw new InvalidOperationException("Expediente cerrado o inactivo");
                }

                var nuevoTotal = checked(expediente.NumeroElectronicoContenido + plan.NumeroFolios);

                var rows = await _expedienteRepository.UpdateFoliosElectronicosAsync(
                    expediente.IdExpediente,
                    expediente.NumeroElectronicoContenido,
                    nuevoTotal,
                    connection,
                    transaction);

                if (rows != 1)
                {
                    throw new InvalidOperationException("No se pudo actualizar folios del expediente");
                }

                _logger.LogInformation(
                    "Expediente actualizado requestId={RequestId} idExpediente={IdExpediente} folios={Folios}",
                    context.RequestId,
                    expediente.IdExpediente,
                    plan.NumeroFolios);

                estadoExpedienteElectronico = expediente.EstadoExpedienteElectronico;
            }

            if (plan.TieneUnidadConservacion)
            {
                var unidad = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.lockUnidadConservacionLegacy",
                    perfContext,
                    () => _unidadRepository.LockByIdAsync(
                        plan.IdUnidadConservacion!.Value,
                        connection,
                        transaction));

                if (unidad == null)
                {
                    throw new InvalidOperationException("Unidad de conservación no existe");
                }

                if (tipo == UnidadConservaTipoEnum.Digitalizado)
                {
                    var nuevoTotal = checked(unidad.NumeroDigitalizadoContenido + plan.NumeroFolios);
                    var rows = await _unidadRepository.UpdateFoliosDigitalizadosAsync(
                        unidad.IdUnidadConservacion,
                        unidad.NumeroDigitalizadoContenido,
                        nuevoTotal,
                        connection,
                        transaction);

                    if (rows != 1)
                    {
                        throw new InvalidOperationException("No se pudo actualizar folios digitalizados de unidad");
                    }
                }

                if (tipo == UnidadConservaTipoEnum.Electronico)
                {
                    var nuevoTotal = checked(unidad.NumeroElectronicoContenido + plan.NumeroFolios);
                    var rows = await _unidadRepository.UpdateFoliosElectronicosAsync(
                        unidad.IdUnidadConservacion,
                        unidad.NumeroElectronicoContenido,
                        nuevoTotal,
                        connection,
                        transaction);

                    if (rows != 1)
                    {
                        throw new InvalidOperationException("No se pudo actualizar folios electrónicos de unidad");
                    }
                }

                _logger.LogInformation(
                    "Unidad conservación actualizada requestId={RequestId} idUnidad={IdUnidad} tipo={Tipo} folios={Folios}",
                    context.RequestId,
                    unidad.IdUnidadConservacion,
                    tipo,
                    plan.NumeroFolios);
            }

            return new ExpedienteUnidadLegacyResult
            {
                Ejecutado = true,
                TieneExpediente = plan.TieneExpediente,
                TieneUnidadConservacion = plan.TieneUnidadConservacion,
                IdTipoUnidadDocumental = plan.IdTipoUnidadDocumental,
                EstadoExpedienteElectronico = estadoExpedienteElectronico,
                NumeroFolios = plan.NumeroFolios,
                UnidadConservaTipo = tipo
            };
        }
    }
}

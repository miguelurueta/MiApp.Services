using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public sealed class ExpedienteIndiceXmlService : IExpedienteIndiceXmlService
    {
        private readonly IExpedienteIndiceXmlRepository _repository;
        private readonly IExpedienteIndiceXmlBuilder _builder;
        private readonly IExpedienteIndiceXmlWriter _writer;
        private readonly ILogger<ExpedienteIndiceXmlService> _logger;

        public ExpedienteIndiceXmlService(
            IExpedienteIndiceXmlRepository repository,
            IExpedienteIndiceXmlBuilder builder,
            IExpedienteIndiceXmlWriter writer,
            ILogger<ExpedienteIndiceXmlService> logger)
        {
            _repository = repository;
            _builder = builder;
            _writer = writer;
            _logger = logger;
        }

        public async Task<ExpedienteIndiceXmlUpdateResult> ExecuteAsync(
            StorageContext context,
            StorageTransactionResult transactionResult,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath)
        {
            var expResult = transactionResult.ExpedienteUnidadResult;
            if (expResult?.TieneExpediente != true)
            {
                _logger.LogInformation(
                    "XML índice omitido requestId={RequestId} estado={Estado}",
                    context.RequestId,
                    "NO_EXPEDIENTE");
                return new ExpedienteIndiceXmlUpdateResult
                {
                    Updated = false,
                    Estado = "NO_EXPEDIENTE"
                };
            }

            if (transactionResult.IdRegistroProduccionDocumental is null or <= 0)
            {
                _logger.LogInformation(
                    "XML índice omitido requestId={RequestId} estado={Estado}",
                    context.RequestId,
                    "NO_REGISTRO_PRODUCCION");
                return new ExpedienteIndiceXmlUpdateResult
                {
                    Updated = false,
                    Estado = "NO_REGISTRO_PRODUCCION"
                };
            }

            if (expResult.EstadoExpedienteElectronico != 2)
            {
                _logger.LogInformation(
                    "XML índice omitido requestId={RequestId} estado={Estado} estadoExpedienteElectronico={EstadoExpedienteElectronico}",
                    context.RequestId,
                    "NO_EXPEDIENTE_ELECTRONICO_LEGACY",
                    expResult.EstadoExpedienteElectronico);
                return new ExpedienteIndiceXmlUpdateResult
                {
                    Updated = false,
                    Estado = "NO_EXPEDIENTE_ELECTRONICO_LEGACY"
                };
            }

            var idExpediente = context.Command?.Expediente?.IdExpediente
                ?? throw new InvalidOperationException("IdExpediente requerido para XML índice");

            var disco = transactionResult.IdentityReservation?.Identity?.Disco;
            var route = await _repository.GetXmlRouteAsync(idExpediente, context.DefaultDbAlias, disco);
            if (route == null || string.IsNullOrWhiteSpace(route.RutaArchivoXml))
            {
                throw new InvalidOperationException("No se encontró ruta XML del expediente");
            }

            var model = _builder.Build(context, transactionResult, naming, physicalPath);
            var result = await _writer.UpdateAsync(route.RutaArchivoXml, model);

            _logger.LogInformation(
                "Servicio XML índice expediente finalizado requestId={RequestId} estado={Estado}",
                context.RequestId,
                result.Estado);

            return result;
        }
    }
}

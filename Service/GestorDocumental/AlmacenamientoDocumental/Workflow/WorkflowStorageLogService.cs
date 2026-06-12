using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Workflow;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public sealed class WorkflowStorageLogService : IWorkflowStorageLogService
    {
        private readonly IWorkflowStorageLogBuilder _builder;
        private readonly IWorkflowStorageLogRepository _repository;
        private readonly ILogger<WorkflowStorageLogService> _logger;

        public WorkflowStorageLogService(
            IWorkflowStorageLogBuilder builder,
            IWorkflowStorageLogRepository repository,
            ILogger<WorkflowStorageLogService> logger)
        {
            _builder = builder;
            _repository = repository;
            _logger = logger;
        }

        public async Task ExecuteAsync(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var build = _builder.Build(context, identity, naming, physicalPath);

            if (!build.ShouldInsert || build.Model == null)
            {
                _logger.LogInformation(
                    "logdocuarchi no aplica requestId={RequestId} estado={Estado}",
                    context.RequestId,
                    build.Estado);
                return;
            }

            await _repository.InsertAsync(build.Model, connection, transaction);
        }
    }
}

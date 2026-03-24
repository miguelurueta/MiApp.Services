using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.TipoTramite;
using MiApp.Services.Service.Radicacion.Tramite;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Workflow.RutaTrabajo;
using RelacionCamposRutaWorklflowModel = MiApp.Models.Models.Radicacion.RelacionCamposRutaWorklflow.RelacionCamposRutaWorklflow;

namespace MiApp.Services.Service.Radicacion.RelacionCamposRutaWorklflow
{
    /// <summary>
    /// Ejecuta la prevalidacion workflow requerida antes de registrar un radicado.
    /// </summary>
    public interface IValidaPreRegistroWorkflowService
    {
        /// <summary>
        /// Resuelve ruta activa, asigna datos de radicacion a la estructura workflow y valida el resultado antes del registro definitivo.
        /// </summary>
        Task<AppResponses<ValidaPreRegistroWorkflowResultDto>> ValidaPreRegistroWorkflowAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            string defaultDbAlias,
            TipoDocEntrante tipoDocEntrante);
    }

    /// <summary>
    /// Orquesta la prevalidacion workflow previa al registro del radicado.
    /// </summary>
    public sealed class ValidaPreRegistroWorkflowService : IValidaPreRegistroWorkflowService
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly ISolicitaEstructuraRutaWorkflowService _solicitaEstructuraRutaWorkflowService;
        private readonly IRelacionCamposRutaWorklflowService _relacionCamposRutaWorklflowService;
        private readonly IAsingacionValoresDatosRadicadoRutaWorklflow _asingacionValoresDatosRadicadoRutaWorklflow;
        private readonly IValidaDatosRadicacionTareaWorkflowService _validaDatosRadicacionTareaWorkflowService;

        public ValidaPreRegistroWorkflowService(
            ICurrentUserService currentUserService,
            ISolicitaEstructuraRutaWorkflowService solicitaEstructuraRutaWorkflowService,
            IRelacionCamposRutaWorklflowService relacionCamposRutaWorklflowService,
            IAsingacionValoresDatosRadicadoRutaWorklflow asingacionValoresDatosRadicadoRutaWorklflow,
            IValidaDatosRadicacionTareaWorkflowService validaDatosRadicacionTareaWorkflowService)
        {
            _currentUserService = currentUserService;
            _solicitaEstructuraRutaWorkflowService = solicitaEstructuraRutaWorkflowService;
            _relacionCamposRutaWorklflowService = relacionCamposRutaWorklflowService;
            _asingacionValoresDatosRadicadoRutaWorklflow = asingacionValoresDatosRadicadoRutaWorklflow;
            _validaDatosRadicacionTareaWorkflowService = validaDatosRadicacionTareaWorkflowService;
        }

        /// <inheritdoc />
        public async Task<AppResponses<ValidaPreRegistroWorkflowResultDto>> ValidaPreRegistroWorkflowAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            string defaultDbAlias,
            TipoDocEntrante tipoDocEntrante)
        {
            try
            {
                if (requestCanonico == null)
                {
                    return Validation("requestCanonico", "Request requerido");
                }

                var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
                //var defaultDbAliasWorkflow = "WF";
                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return Validation("defaulaliaswf", "Claim defaulaliaswf requerido para continuar con workflow");
                }

                var rutasWorkflowResult = await _solicitaEstructuraRutaWorkflowService
                    .SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow);

                if (!rutasWorkflowResult.success)
                {
                    return WorkflowFail("SolicitaEstructuraRutaWorkflow", rutasWorkflowResult.message, rutasWorkflowResult.errors);
                }

                if (rutasWorkflowResult.data == null || rutasWorkflowResult.data.Count == 0)
                {
                    return Validation("rutas_workflow", "No existe estructura workflow activa");
                }

                var rutaActiva = rutasWorkflowResult.data.FirstOrDefault();
                if (rutaActiva == null || rutaActiva.id_Ruta <= 0)
                {
                    return Validation("id_Ruta", "No existe estructura workflow activa válida");
                }

                if (string.IsNullOrWhiteSpace(rutaActiva.Nombre_Ruta))
                {
                    return Validation("Nombre_Ruta", "La ruta workflow activa no tiene Nombre_Ruta configurado");
                }

                var nombreRuta = rutaActiva.Nombre_Ruta.Trim();
                var nombreTablaRuta = "dat_adic_tar" + nombreRuta;
                var relacionesResult = await _relacionCamposRutaWorklflowService.SolicitaCamposRelacionRutaPlantillaAsync(
                    requestCanonico.IdPlantilla,
                    rutaActiva.id_Ruta,
                    defaultDbAlias);

                if (!relacionesResult.success)
                {
                    return WorkflowFail("RelacionCamposRutaWorklflow", relacionesResult.message, relacionesResult.errors);
                }

                if (relacionesResult.data == null || relacionesResult.data.Count == 0)
                {
                    return Validation("RelacionCamposRutaWorklflow", $"No existe relación de campos workflow para la plantilla {requestCanonico.IdPlantilla} y la ruta {nombreTablaRuta}");
                }

                var relacionesWorkflow = relacionesResult.data
                    .Select(r => new RelacionCamposRutaWorklflowModel
                    {
                        NombreCampoPlantilla = r.NombreCampoPlantilla,
                        TipoCampoPlantilla = r.TipoCampoPlantilla,
                        DimensionCampoPlantilla = r.DimensionCampoPlantilla,
                        DatoCampoPlantilla = r.DatoCampoPlantilla,
                        NombreCampoRuta = r.NombreCampoRuta,
                        TipoCampoRuta = r.TipoCampoRuta,
                        DimensionCampoRuta = r.DimensionCampoRuta
                    })
                    .ToList();

                var asignacionResult = await _asingacionValoresDatosRadicadoRutaWorklflow
                    .AsignaDatosRadicacionAsync(relacionesWorkflow, requestCanonico);

                if (!asignacionResult.success)
                {
                    return WorkflowFail("AsignaDatosRegistroRadicadoWorkflow", asignacionResult.message, asignacionResult.errors);
                }

                var validacionWorkflow = await _validaDatosRadicacionTareaWorkflowService
                    .ValidaDatosRadicacionTareaWorkflowAsync(asignacionResult.data);

                if (!validacionWorkflow.success)
                {
                    return WorkflowFail("ValidaDatosRadicacionTareaWorkflowService", validacionWorkflow.message, validacionWorkflow.errors);
                }

                return new AppResponses<ValidaPreRegistroWorkflowResultDto>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = new ValidaPreRegistroWorkflowResultDto
                    {
                        NombreRuta = nombreRuta,
                        RutaWorkflow = rutaActiva,
                        Relaciones = asignacionResult.data?
                            .Select(r => new RelacionCamposRutaWorklflowDto
                            {
                                NombreCampoPlantilla = r.NombreCampoPlantilla,
                                TipoCampoPlantilla = r.TipoCampoPlantilla,
                                DimensionCampoPlantilla = r.DimensionCampoPlantilla,
                                DatoCampoPlantilla = r.DatoCampoPlantilla,
                                NombreCampoRuta = r.NombreCampoRuta,
                                TipoCampoRuta = r.TipoCampoRuta,
                                DimensionCampoRuta = r.DimensionCampoRuta
                            })
                            .ToList() ?? []
                    }
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<ValidaPreRegistroWorkflowResultDto>
                {
                    success = false,
                    message = "Error validando pre-registro workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ValidaPreRegistroWorkflowAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<ValidaPreRegistroWorkflowResultDto> Validation(string field, string message)
        {
            return new AppResponses<ValidaPreRegistroWorkflowResultDto>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = null!
            };
        }

        private static AppResponses<ValidaPreRegistroWorkflowResultDto> WorkflowFail(
            string field,
            string message,
            object[]? errors)
        {
            return new AppResponses<ValidaPreRegistroWorkflowResultDto>
            {
                success = false,
                message = message,
                errors = errors ?? [new AppError
                {
                    Field = field,
                    Message = message,
                    Type = "Workflow"
                }],
                data = null!
            };
        }
    }
}

using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.Repositorio.Workflow.Grupo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Workflow.BandejaCorrespondencia
{
    /// <summary>
    /// Resuelve el contexto workflow requerido por la bandeja dinamica antes de ejecutar el query builder final.
    /// </summary>
    public interface IWorkflowInboxContextResolverService
    {
        /// <summary>
        /// Resuelve el contexto workflow a partir del usuario de gestion y los repositorios existentes.
        /// </summary>
        /// <param name="idUsuarioGestion">Identificador del usuario de gestion.</param>
        /// <returns>Respuesta controlada con el contexto workflow listo para consumo interno.</returns>
        Task<AppResponses<WorkflowInboxResolvedContextDto>> ResolveAsync(int idUsuarioGestion);
    }

    /// <summary>Resultado interno compatible que conserva una causa sin publicarla.</summary>
    internal sealed class ResultadoIdentidadWorkflow : AppResponses<WorkflowInboxResolvedContextDto>
    {
        [System.Text.Json.Serialization.JsonIgnore] public Exception? Causa { get; init; }
    }

    /// <summary>
    /// Servicio intermedio para resolver contexto workflow sin delegar esa responsabilidad al frontend.
    /// </summary>
    public sealed class WorkflowInboxContextResolverService : IWorkflowInboxContextResolverService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly IUsuarioWorkflowR _usuarioWorkflowRepository;
        private readonly ISolicitaEstructuraRutaWorkflowRepository _rutaWorkflowRepository;
        private readonly IGruposWorkflowR _gruposWorkflowRepository;
        private readonly ISolicitaConfiguracionListaUsuarioWorkflowRepository _configuracionListaUsuarioWorkflowRepository;
        private readonly ICurrentUserService _currentUserService;

        public WorkflowInboxContextResolverService(
            IRemitDestInternoR remitDestInternoRepository,
            IUsuarioWorkflowR usuarioWorkflowRepository,
            ISolicitaEstructuraRutaWorkflowRepository rutaWorkflowRepository,
            IGruposWorkflowR gruposWorkflowRepository,
            ISolicitaConfiguracionListaUsuarioWorkflowRepository configuracionListaUsuarioWorkflowRepository,
            ICurrentUserService currentUserService)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _usuarioWorkflowRepository = usuarioWorkflowRepository;
            _rutaWorkflowRepository = rutaWorkflowRepository;
            _gruposWorkflowRepository = gruposWorkflowRepository;
            _configuracionListaUsuarioWorkflowRepository = configuracionListaUsuarioWorkflowRepository;
            _currentUserService = currentUserService;
        }

        /// <summary>Resuelve identidad, grupo, ruta y actividad Workflow; conserva en memoria las excepciones disponibles.</summary>
        /// <param name="idUsuarioGestion">Usuario Gestión positivo que se acredita con los aliases del servidor.</param>
        /// <returns>Contexto existente o rechazo compatible; la causa interna no se serializa ni altera los campos públicos.</returns>
        /// <remarks>ResolveAsync conserva el contrato de IWorkflowInboxContextResolverService y sus consumidores; excepción LEG-07.</remarks>
        public async Task<AppResponses<WorkflowInboxResolvedContextDto>> ResolveAsync(int idUsuarioGestion)
        {
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            var defaultDbAliasGestion = _currentUserService.GetClaimValue("defaulalias");
            if (string.IsNullOrWhiteSpace(defaultDbAliasGestion))
            {
                return Validation("defaulalias", "Claim defaulalias requerido para consultar usuario de gestion");
            }

            var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return Validation("defaulaliaswf", "Claim defaulaliaswf requerido para consultar contexto workflow");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAliasGestion.Trim());

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Failure(
                        "idUsuarioGestion",
                        "No fue posible resolver el usuario de gestion.",
                        usuarioGestion.errors);
                }

                var idUsuarioWorkflow = usuarioGestion.data.Relacion_Workflow;
                if (idUsuarioWorkflow <= 0)
                {
                    return Failure(
                        "Relacion_Workflow",
                        "El usuario de gestion no tiene relacion workflow valida.");
                }

                var usuarioWorkflow = await _usuarioWorkflowRepository
                    .SolicitaEstructuraIdUsuarioWorkflowId(idUsuarioWorkflow, defaultDbAliasWorkflow.Trim());

                if (!usuarioWorkflow.Success || usuarioWorkflow.Data == null)
                {
                    return Failure(
                        "IdUsuarioWorkflow",
                        "No fue posible resolver el usuario workflow.",
                        ToArray(usuarioWorkflow.Errors));
                }

                var idGrupoWorkflow = usuarioWorkflow.Data.Grupos_Workflow_Id_Grupo;
                if (idGrupoWorkflow <= 0)
                {
                    return Failure(
                        "IdGrupoWorkflow",
                        "El usuario workflow no tiene un grupo workflow valido.");
                }

                var idRutaWorkflow = usuarioWorkflow.Data.Grupos_Workflow_Rutas_Workflow_id_Ruta;
                if (idRutaWorkflow <= 0)
                {
                    return Failure(
                        "IdRutaWorkflow",
                        "El usuario workflow no tiene una ruta workflow valida.");
                }

                var rutas = await _rutaWorkflowRepository
                    .SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow.Trim());

                if (!rutas.success || rutas.data == null)
                {
                    return Failure(
                        "NombreRuta",
                        "No fue posible resolver la ruta workflow.",
                        rutas.errors);
                }

                var ruta = rutas.data.FirstOrDefault(item =>
                    item.id_Ruta == usuarioWorkflow.Data.Grupos_Workflow_Rutas_Workflow_id_Ruta);

                if (ruta == null || string.IsNullOrWhiteSpace(ruta.Nombre_Ruta))
                {
                    return Failure(
                        "NombreRuta",
                        "No fue posible completar el contexto workflow con una ruta valida.");
                }

                var grupo = await _gruposWorkflowRepository
                    .SolicitaEstructuraGrupoWorkflow(idGrupoWorkflow, defaultDbAliasWorkflow.Trim());

                if (!grupo.Success || grupo.Data == null)
                {
                    return Failure(
                        "IdActividad",
                        "No fue posible resolver el grupo workflow.",
                        ToArray(grupo.Errors));
                }

                if (grupo.Data.id_Actividad <= 0)
                {
                    return Failure(
                        "IdActividad",
                        "No fue posible completar el contexto workflow con una actividad valida.");
                }

                var numeroTareaLista = await ResolveNumeroTareaListaAsync(
                    idUsuarioWorkflow,
                    defaultDbAliasWorkflow.Trim());

                return new AppResponses<WorkflowInboxResolvedContextDto>
                {
                    success = true,
                    message = "OK",
                    data = new WorkflowInboxResolvedContextDto
                    {
                        IdUsuarioWorkflow = idUsuarioWorkflow,
                        IdGrupoWorkflow = idGrupoWorkflow,
                        IdRutaWorkflow = idRutaWorkflow,
                        NombreRuta = ruta.Nombre_Ruta,
                        IdActividad = grupo.Data.id_Actividad,
                        NumeroTareaLista = numeroTareaLista
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new ResultadoIdentidadWorkflow
                {
                    Causa = ex,
                    success = false,
                    message = "Error al resolver el contexto workflow de la bandeja.",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idUsuarioGestion",
                            Message = "No fue posible completar la lectura de identidad Workflow.",
                            Code = "WORKFLOW_CONTEXT_IDENTITY_FAILED",
                            UserMessage = "No fue posible acreditar el contexto Workflow del usuario."
                        }
                    ]
                };
            }
        }

        private async Task<int?> ResolveNumeroTareaListaAsync(int idUsuarioWorkflow, string defaultDbAliasWorkflow)
        {
            var configuracion = await _configuracionListaUsuarioWorkflowRepository
                .SolicitaConfiguracionListaUsuarioWorkflowAsync(idUsuarioWorkflow, defaultDbAliasWorkflow);

            if (!configuracion.success || configuracion.data == null)
            {
                return null;
            }

            var numeroTareaLista = configuracion.data.Numero_Tarea_Lista;
            return numeroTareaLista is > 0 ? numeroTareaLista : null;
        }

        private static AppResponses<WorkflowInboxResolvedContextDto> Validation(string field, string message)
        {
            return new AppResponses<WorkflowInboxResolvedContextDto>
            {
                success = false,
                message = message,
                data = null!,
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }

        private static AppResponses<WorkflowInboxResolvedContextDto> Failure(
            string field,
            string message,
            object[]? errors = null)
        {
            return new AppResponses<WorkflowInboxResolvedContextDto>
            {
                success = false,
                message = message,
                data = null!,
                errors = errors is { Length: > 0 }
                    ? errors
                    : [
                        new AppError
                        {
                            Type = "Functional",
                            Field = field,
                            Message = message
                        }
                    ]
            };
        }

        private static object[]? ToArray(List<object>? errors)
        {
            return errors == null || errors.Count == 0
                ? null
                : errors.ToArray();
        }
    }
}

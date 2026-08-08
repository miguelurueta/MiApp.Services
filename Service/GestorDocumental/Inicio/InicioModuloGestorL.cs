using DocuArchiCore.Abstractions.Security;  
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Docuarchi.Usuario;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;
using MiApp.Repository.Repositorio.Radicador.Usuario;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Repository.Repositorio.Workflow.Usuario;
using MiApp.Services.Service.Docuarchi.Inicio;
using MiApp.Services.Service.Radicacion.Inicio;
using MiApp.Services.Service.Seguridad.Autorizacion.Constructoras;
using MiApp.Services.Service.Workflow.Inicio;
using System.Collections.Generic;
using System.Security.Claims;
namespace MiApp.Services.Service.GestorDocumental.Inicio
{
    public interface IInicioModuloGestorL {
        Task<AppResponse<object>> IniciaModuloGestor(RemitDestInterno remitDestInterno, string defaultDbAlias, int idModulo);
        Task<AppResponse<List<Claim>>> IniciaModuloGestorToken(RemitDestInterno remitDestInterno, string defaultDbAlias, int idModulo);
    }
    public class InicioModuloGestorL : IInicioModuloGestorL
    {   
        private readonly IRemitDestInternoPerfilProduccionR _RemitDestInternoPerfilProduccionR;
        private readonly IGestorModuloR _GestorModuloR;
        private readonly IIncioModuloWorkflowL incioModuloWorkflowL;
        private readonly IInicioModuloDocuarchiL inicioModuloDocuarchiL;
        private readonly IInicioModuloRadicacionL inicioModuloRadicacionL;
        private readonly ISesionActual _sesionActual;
        private readonly ISesionGestionDocumental sesionGestionDocumental;
        private readonly IPermisosUsuarioWorkflowR _permisosUsuarioWorkflowR;
        private readonly IWfPerfilDiagramadorR _wfPerfilDiagramadorR;
        private readonly IPerfilarUsuarioRadicadorR _perfilarUsuarioRadicadorR;
        private readonly IUsuariosDAR _usuariosDAR;
        private readonly PermissionClaimsOrchestrator _permOrchestrator;
        public InicioModuloGestorL(IRemitDestInternoPerfilProduccionR remitDestInternoPerfilProduccionR, IGestorModuloR gestorModuloR, IIncioModuloWorkflowL incioModuloWorkflowL, IInicioModuloDocuarchiL inicioModuloDocuarchiL, IInicioModuloRadicacionL inicioModuloRadicacionL, ISesionActual sesionActual, ISesionGestionDocumental sesionGestionDocumental, IPermisosUsuarioWorkflowR permisosUsuarioWorkflowR, IWfPerfilDiagramadorR wfPerfilDiagramadorR, IPerfilarUsuarioRadicadorR perfilarUsuarioRadicadorR, IUsuariosDAR usuariosDAR, PermissionClaimsOrchestrator permOrchestrator)
        {
            _RemitDestInternoPerfilProduccionR = remitDestInternoPerfilProduccionR;
            _GestorModuloR = gestorModuloR;
            this.incioModuloWorkflowL = incioModuloWorkflowL;
            this.inicioModuloDocuarchiL = inicioModuloDocuarchiL;
            this.inicioModuloRadicacionL = inicioModuloRadicacionL;
            _sesionActual = sesionActual;
            this.sesionGestionDocumental = sesionGestionDocumental;
            _permisosUsuarioWorkflowR = permisosUsuarioWorkflowR;
            _wfPerfilDiagramadorR = wfPerfilDiagramadorR;
            _perfilarUsuarioRadicadorR = perfilarUsuarioRadicadorR;
            _usuariosDAR = usuariosDAR;
            _permOrchestrator = permOrchestrator;
        }
        public async Task<AppResponse<List<Claim>>> IniciaModuloGestorToken(RemitDestInterno remitDestInterno, string defaultDbAlias, int idModulo)
        {
            try
            {
                // ✅ Asignar permisos de perfil al usuario
                var RestPermisoGD = await _RemitDestInternoPerfilProduccionR.SolicitaRemitDestInternoPerfilProduccion(remitDestInterno.Id_Remit_Dest_Int, defaultDbAlias);
                if (!RestPermisoGD.success)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "No fue posible asignar permisos al usuario de gestión.",
                        ErrorMessage = RestPermisoGD.message,
                        Data = null
                    };
                }
                var restModulo = await _GestorModuloR
                    .SolicitaEstructuraConexionModuloTipo("GESTOR DOCUMENTAL");

                if (!restModulo.Success || restModulo.Data == null)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = restModulo.Message,
                        ErrorMessage = restModulo.ErrorMessage,
                        Data = null,
                        Meta = restModulo.Meta
                    };
                }

                
                var resultModDefault = await _GestorModuloR
                                             .SolicitaEstructuraModuloDefaultWorkflowGestor(idModulo);

                // Validar que todo venga correcto
                if (resultModDefault == null ||
                    !resultModDefault.Success ||
                    resultModDefault.Data == null)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = resultModDefault?.Message
                                  ?? "No se recibió respuesta válida del repositorio.",
                        ErrorMessage = resultModDefault?.ErrorMessage
                                       ?? "La propiedad data llegó nula.",
                        Data = null
                    };
                }

                // Validar alias
                if (string.IsNullOrWhiteSpace(resultModDefault.Data.defaultDbAlias))
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "El módulo no devolvió un alias de base de datos válido.",
                        ErrorMessage = "defaultDbAlias vacío o nulo.",
                        Data = null,
                        Meta = resultModDefault.Meta
                    };
                }
                string defaultDbAliasWf = resultModDefault.Data.defaultDbAlias;
                var RestPermisoWF = await _permisosUsuarioWorkflowR.SolicitaPermisosPerfilUsuarioWorkflow(remitDestInterno.Relacion_Workflow, defaultDbAliasWf);
                if (!RestPermisoWF.Success)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "No fue posible asignar permisos al usuario workflow " + RestPermisoWF.Message,
                        ErrorMessage = RestPermisoWF.ErrorMessage,
                        Data = null,
                        Meta = RestPermisoWF.Meta
                    };
                }
                //var r = new List<PermisosUsuarioWorkflow>();
                //r.Add(RestPermisoWF.Data);
                var RestPermisoWFD = await _wfPerfilDiagramadorR.SolicitaPermisosClaimPerfilUsuarioWorkflow(remitDestInterno.Relacion_Workflow, defaultDbAliasWf);
                if (!RestPermisoWFD.Success)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "No fue posible asignar permisos de diagramador al usuario workflow " + RestPermisoWFD.Message,
                        ErrorMessage = RestPermisoWFD.ErrorMessage,
                        Data = null,
                        Meta = RestPermisoWFD.Meta
                    };
                }
                var RestPermisoRD = await _perfilarUsuarioRadicadorR.AsignaPermisosPerfilUsuarioRadicador(remitDestInterno.Relacion_Id_Usuario_Radicacion, defaultDbAlias);
                if (!RestPermisoRD.Success)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "No fue posible asignar permisos al usuario radicador " + RestPermisoRD.Message,
                        ErrorMessage = RestPermisoRD.ErrorMessage,
                        Data = null,
                        Meta = RestPermisoRD.Meta
                    };
                }
                var RestUsuarioDA = await _usuariosDAR.SolicitaEstructuraIdUsuarioDocuarchi(remitDestInterno.Relacion_Da, defaultDbAlias);
                if (!RestUsuarioDA.Success)
                {
                    return new AppResponse<List<Claim>>
                    {
                        Success = false,
                        Message = "No fue posible validar el usuario docuarchi " + RestUsuarioDA.Message,
                        ErrorMessage = RestUsuarioDA.ErrorMessage,
                        Data = null,
                        Meta = RestUsuarioDA.Meta
                    };
                }
                var permClaims = await _permOrchestrator.BuildAsync(RestPermisoGD.data,
                                                                      RestPermisoWF.Data,
                                                                      RestPermisoWFD.Data,
                                                                      RestPermisoRD.Data,
                                                                      remitDestInterno.Id_Remit_Dest_Int,
                                                                      defaultDbAlias);
                var claims = new List<Claim>();
                claims.AddRange(permClaims);
                return new AppResponse<List<Claim>>
                {
                    Success = true,
                    Message = "YES",
                    Data = claims
                };
            }
            catch (Exception ex)
            {
                // ✅ Captura controlada de errores
                return new AppResponse<List<Claim>>
                {
                    Success = false,
                    Message = "Error al iniciar módulo gestor: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = null
                };
            }
        }
        public async Task<AppResponse<object>> IniciaModuloGestor(RemitDestInterno remitDestInterno, string defaultDbAlias, int idModulo)
        {
            try
            {
                // ✅ Asignar permisos de perfil al usuario
                var rest = await _RemitDestInternoPerfilProduccionR.AsignaPermisosPerfilUsuarioGestion(remitDestInterno.Id_Remit_Dest_Int, defaultDbAlias);
                if (!rest.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "No fue posible asignar permisos al usuario de gestión.",
                        ErrorMessage = rest.ErrorMessage,
                        Data = null,
                        Meta = rest.Meta
                    };
                }
                var restModulo = await _GestorModuloR
                    .SolicitaEstructuraConexionModuloTipo("GESTOR DOCUMENTAL");

                if (!restModulo.Success || restModulo.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restModulo.Message,
                        ErrorMessage = restModulo.ErrorMessage,
                        Data = null,
                        Meta = restModulo.Meta
                    };
                }
               
                _sesionActual.DefaultDbAlias = restModulo.Data.defaultDbAlias;
                var resultModDefault = await _GestorModuloR
                                             .SolicitaEstructuraModuloDefaultWorkflowGestor(idModulo);

                // Validar que todo venga correcto
                if (resultModDefault == null ||
                    !resultModDefault.Success ||
                    resultModDefault.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = resultModDefault?.Message
                                  ?? "No se recibió respuesta válida del repositorio.",
                        ErrorMessage = resultModDefault?.ErrorMessage
                                       ?? "La propiedad data llegó nula.",
                        Data = null
                    };
                }

                // Validar alias
                if (string.IsNullOrWhiteSpace(resultModDefault.Data.defaultDbAlias))
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "El módulo no devolvió un alias de base de datos válido.",
                        ErrorMessage = "defaultDbAlias vacío o nulo.",
                        Data = null,
                        Meta = resultModDefault.Meta
                    };
                }
                string defaultDbAliasWf = resultModDefault.Data.defaultDbAlias;
                // Inicializa modulo workflow
                var restIniWorkflow = await incioModuloWorkflowL.IniciaModuloWorkflow(remitDestInterno.Relacion_Workflow,
                                                                                     defaultDbAliasWf,
                                                                                     true,
                                                                                     resultModDefault.Data,
                                                                                     false,
                                                                                     "");
                if (!restIniWorkflow.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restIniWorkflow.Message,
                        ErrorMessage = restIniWorkflow.ErrorMessage,
                        Data = null,
                        Meta = restIniWorkflow.Meta
                    };
                }

                var retInitDocuarchi = await inicioModuloDocuarchiL.IniciaAplicacionDocuarchi(remitDestInterno.Relacion_Da,
                                                                                              defaultDbAlias,
                                                                                              false);
                if (!retInitDocuarchi.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = retInitDocuarchi.Message,
                        ErrorMessage = retInitDocuarchi.ErrorMessage,
                        Data = null,
                        Meta = retInitDocuarchi.Meta
                    };
                }

                var retRadicacion = await inicioModuloRadicacionL.IniciaAplicacionRadicacion(remitDestInterno.Relacion_Id_Usuario_Radicacion, defaultDbAlias);
                if (!retRadicacion.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = retRadicacion.Message,
                        ErrorMessage = retRadicacion.Message,
                        Data = null,
                        Meta = retRadicacion.Meta
                    };
                }
                sesionGestionDocumental.GA_LOGINUSUARIOGESTION = remitDestInterno.Login_Usuario; 
                // ✅ Setear variables de sesión y global store
                //SetSessionValue("GA_LOGINUSUARIOGESTION", remitDestInterno.Login_Usuario);
                //SetSessionValue("RA_ID_USUARIO", remitDestInterno.RELACION_ID_USUARIO_RADICACION);
                //SetSessionValue("ID_USUARIO_DOCUARCHI", remitDestInterno.RELACION_DA);
                //SetSessionValue("DA_Login_Usuario", remitDestInterno.Relacion_Da_login);

                //GlobalStore.Set("GA_LOGINUSUARIOGESTION", remitDestInterno.Login_Usuario);
                //GlobalStore.Set("RA_ID_USUARIO", remitDestInterno.RELACION_ID_USUARIO_RADICACION);
                //GlobalStore.Set("ID_USUARIO_DOCUARCHI", remitDestInterno.RELACION_DA);
                //GlobalStore.Set("DA_Login_Usuario", remitDestInterno.Relacion_Da_login);

                // ✅ Respuesta exitosa
                return new AppResponse<object>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = rest.Data,
                    Meta = rest.Meta
                };
            }
            catch (Exception ex)
            {
                // ✅ Captura controlada de errores
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error al iniciar módulo gestor: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = null
                };
            }

        }

    }
}


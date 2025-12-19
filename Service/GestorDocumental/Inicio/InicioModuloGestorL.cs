using DocuArchiCore.Abstractions.Security;  
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;
using MiApp.Services.Service.Docuarchi.Inicio;
using MiApp.Services.Service.Radicacion.Inicio;
using MiApp.Services.Service.Workflow.Inicio;

namespace MiApp.Services.Service.GestorDocumental.Inicio
{
    public interface IInicioModuloGestorL {
        Task<AppResponse<object>> IniciaModuloGestor(RemitDestInterno remitDestInterno, string defaultDbAlias, int idModulo);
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
        
        public InicioModuloGestorL(IRemitDestInternoPerfilProduccionR remitDestInternoPerfilProduccionR, IGestorModuloR gestorModuloR, IIncioModuloWorkflowL incioModuloWorkflowL, IInicioModuloDocuarchiL inicioModuloDocuarchiL, IInicioModuloRadicacionL inicioModuloRadicacionL, ISesionActual sesionActual, ISesionGestionDocumental sesionGestionDocumental)
        {
            _RemitDestInternoPerfilProduccionR = remitDestInternoPerfilProduccionR;
            _GestorModuloR = gestorModuloR;
            this.incioModuloWorkflowL = incioModuloWorkflowL;
            this.inicioModuloDocuarchiL = inicioModuloDocuarchiL;
            this.inicioModuloRadicacionL = inicioModuloRadicacionL;
            _sesionActual = sesionActual;
            this.sesionGestionDocumental = sesionGestionDocumental;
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
                                       ?? "La propiedad Data llegó nula.",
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


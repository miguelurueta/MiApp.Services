using DocuArchiCore.Abstractions.Security;
using MiApp.Models.Account;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;
using MiApp.Repository.Repositorio.Workflow.Eventos;
using MiApp.Repository.Repositorio.Workflow.Grupo;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Repository.Repositorio.Workflow.Usuario;
using MiApp.Services.Service.DateHelper;
using MiApp.Services.Service.Seguridad.Autorizacion.Constructoras;
using MiApp.Services.Service.SessionHelper;
using MiApp.Services.Service.Usuario;
using Microsoft.AspNetCore.Http;
using Org.BouncyCastle.Crypto.Modes.Gcm;
using System.Security.Claims;

namespace MiApp.Services.Service.Workflow.Inicio
{
    public interface IIncioModuloWorkflowL
    {
        Task<AppResponse<object>> IniciaModuloWorkflow(
            int idUsuarioWorkflow,
            string defaultDbAlias,
            bool registraLog,
            GestorModulo gestorModulo,
            bool estadoModuloInicio,
            string defaultDbAliasGestion);
        Task<AppResponse<List<Claim>>> IniciaModuloWorkflowToken(
            int idUsuarioWorkflow,
            string defaultDbAlias,
            bool registraLog,
            GestorModulo gestorModulo,
            bool estadoModuloInicio,
            string defaultDbAliasGestion);
    }
    public  class IncioModuloWorkflowL : IIncioModuloWorkflowL
    {
        private readonly ISesionWorkflow _sesion;
        private readonly IPermisosUsuarioWorkflowR _permisosUsuarioWorkflowR;
        private readonly IWfPerfilDiagramadorR _wfPerfilDiagramadorR;
        private readonly IUsuarioWorkflowR _usuarioWorkflowR;
        private readonly IIntervaloAlarmasUsuarioR _intervaloAlarmasUsuarioR;
        private readonly IGruposWorkflowR _gruposWorkflowR;
        private readonly IScriptActividadesR _scriptActividadesR;
        private readonly ILogUsuarioR _logUsuarioR;
        private readonly IRemitDestInternoR _remitDestInternoR;
        private readonly IRemitDestInternoPerfilProduccionR _remitDestInternoPerfilProduccionR;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ISesionGeneral sesionGeneral;
        private readonly IIpHelper ipHelper;
        private readonly IDateHelper dateHelper;
        private readonly ISesionActual _sesionActual;
        private readonly IGestorModuloR _GestorModuloR;
        private readonly PermissionClaimsOrchestrator _permOrchestrator;
        public IncioModuloWorkflowL(ISesionWorkflow sesion, IPermisosUsuarioWorkflowR permisosUsuarioWorkflowR, IWfPerfilDiagramadorR wfPerfilDiagramadorR, IUsuarioWorkflowR usuarioWorkflowR, IIntervaloAlarmasUsuarioR intervaloAlarmasUsuarioR, IGruposWorkflowR gruposWorkflowR, IScriptActividadesR scriptActividadesR, ILogUsuarioR logUsuarioR, IRemitDestInternoR remitDestInternoR, IRemitDestInternoPerfilProduccionR remitDestInternoPerfilProduccionR, IHttpContextAccessor httpContextAccessor, ISesionGeneral sesionGeneral, IIpHelper ipHelper, IDateHelper dateHelper, ISesionActual sesionActual, IGestorModuloR gestorModuloR, PermissionClaimsOrchestrator permOrchestrator)
        {
            _sesion = sesion;
            _permisosUsuarioWorkflowR = permisosUsuarioWorkflowR;
            _wfPerfilDiagramadorR = wfPerfilDiagramadorR;
            _usuarioWorkflowR = usuarioWorkflowR;
            _intervaloAlarmasUsuarioR = intervaloAlarmasUsuarioR;
            _gruposWorkflowR = gruposWorkflowR;
            _scriptActividadesR = scriptActividadesR;
            _logUsuarioR = logUsuarioR;
            _remitDestInternoR = remitDestInternoR;
            _remitDestInternoPerfilProduccionR = remitDestInternoPerfilProduccionR;
            _httpContextAccessor = httpContextAccessor;
            this.sesionGeneral = sesionGeneral;
            this.ipHelper = ipHelper;
            this.dateHelper = dateHelper;
            _sesionActual = sesionActual;
            _GestorModuloR = gestorModuloR;
            _permOrchestrator = permOrchestrator;
        }


        public async Task<AppResponse<List<Claim>>>IniciaModuloWorkflowToken(
            int idUsuarioWorkflow,
            string defaultDbAlias,
            bool registraLog,
            GestorModulo gestorModulo,
            bool estadoModuloInicio,
            string defaultDbAliasGestion)
        {
            try{
               
                var RestPermisoWF = await _permisosUsuarioWorkflowR.SolicitaPermisosPerfilUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias);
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
                var RestPermisoWFD = await _wfPerfilDiagramadorR.SolicitaPermisosClaimPerfilUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias);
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
                var permClaims = _permOrchestrator.Build(null,
                                                        RestPermisoWF.Data,
                                                        RestPermisoWFD.Data,
                                                        null);
                var claims = new List<Claim>();
                claims.AddRange(permClaims);
                return new AppResponse<List<Claim>>
                {
                    Success = true,
                    Message = "YES",
                    Data = claims
                };
            } catch (Exception ex)
            {
                return new AppResponse<List<Claim>>
                {
                    Success = false,
                    Message = "Error al iniciar módulo workflow: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null
                };
            } 
        }
        // ... ctor con todas las dependencias arriba inyectadas

        public async Task<AppResponse<object>> IniciaModuloWorkflow(
            int idUsuarioWorkflow,
            string defaultDbAlias,
            bool registraLog,
            GestorModulo gestorModulo,
            bool estadoModuloInicio,
            string defaultDbAliasGestion)
        {
            try
            {
                // ✅ Validar "sesión lógica" basada en tu modelo ISesionWorkflow
                if (_sesion == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "La sesión no está activa o ha expirado.",
                        ErrorMessage = "Sesión inactiva",
                        Data = null};
                }

                // Antes usabas: GlobalStore.Set("WF", defaultDbAlias)
                // Puedes guardar este alias en tu modelo de sesión (crea la propiedad si no existe).
                sesionGeneral.DefaultDbAliasWF = defaultDbAlias;

                // ============================================================
                // 1️⃣ permisos de usuario Workflow
                // ============================================================
                var rest = await _permisosUsuarioWorkflowR
                    .AsignaPermisosPerfilUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias);

                if (!rest.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = rest.Message,
                        ErrorMessage = rest.ErrorMessage,
                        Data = rest.Data,
                        Meta = rest.Meta
                    };
                }
                // OJO: aquí ya NO iteramos Rest.data ni usamos Session.
                // El repositorio ya asignó todo directo a _sesion.

                // ============================================================
                // 2️⃣ Perfil Diagramador (wf_perfil_diagramador)
                // ============================================================
                rest = await _wfPerfilDiagramadorR
                    .SolicitaPerfilDiagramadorUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias);

                if (!rest.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = rest.Message,
                        ErrorMessage = rest.ErrorMessage,
                        Data = rest.Data,
                        Meta = rest.Meta
                    };
                }

                
                IDictionary<string, object> diccionario = null;

                // 1️⃣ Si data es IDictionary<string, object>
                if (rest?.Data is IDictionary<string, object> dict)
                {
                    diccionario = dict;
                }
                // 2️⃣ Si data es Dictionary<string, object>
                else if (rest?.Data is Dictionary<string, object> dict2)
                {
                    diccionario = dict2;
                }

                // 3️⃣ Asegurar que nunca sea null
                diccionario ??= new Dictionary<string, object>();

                // 4️⃣ Serializar correctamente
                string jsonSerializado = Newtonsoft.Json.JsonConvert.SerializeObject(diccionario);


                // ============================================================
                // 3️⃣ Estructura del usuario Workflow
                // ============================================================
                var restUsuarioWorkflow = await _usuarioWorkflowR.SolicitaEstructuraIdUsuarioWorkflowId(idUsuarioWorkflow, defaultDbAlias);

                if (!restUsuarioWorkflow.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restUsuarioWorkflow.Message,
                        ErrorMessage = restUsuarioWorkflow.ErrorMessage,
                        Data = restUsuarioWorkflow.Data,
                        Meta = restUsuarioWorkflow.Meta
                    };
                }
                if (restUsuarioWorkflow.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "No se encontró la estructura del usuario workflow.",
                        ErrorMessage = restUsuarioWorkflow.ErrorMessage,
                        Data = null,
                        Meta = restUsuarioWorkflow.Meta
                    };
                }

                // ============================================================
                // 4️⃣ Intervalo de alarmas del usuario Workflow
                // ============================================================
                var restIntervalo = await _intervaloAlarmasUsuarioR
                    .SolicitaIntervaloUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias);

                if (!restIntervalo.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restIntervalo.Message,
                        ErrorMessage = restIntervalo.ErrorMessage,
                        Data = restIntervalo.Data,
                        Meta = restIntervalo.Meta
                    };
                }

                // ============================================================
                // 5️⃣ Grupo Workflow → Actividad → Scripts / Eventos
                // ============================================================
                var retGrupoWorkflow = await _gruposWorkflowR
                    .SolicitaEstructuraGrupoWorkflow(
                        restUsuarioWorkflow.Data.Grupos_Workflow_Id_Grupo,
                        defaultDbAlias);

               
                if (retGrupoWorkflow == null ||
                    !retGrupoWorkflow.Success ||
                    retGrupoWorkflow.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = retGrupoWorkflow?.Message ?? "Error: no se recibió respuesta válida del repositorio.",
                        ErrorMessage = retGrupoWorkflow?.ErrorMessage ?? "Datos nulos en respuesta del repositorio.",
                        Data = null
                    };
                }

                int idActividadWorkflow = retGrupoWorkflow.Data.id_Actividad;

                var retEventosWorkflow = await _scriptActividadesR
                    .SolicitaEventoActvividadWorkflow(idActividadWorkflow, defaultDbAlias);

                if (retEventosWorkflow == null ||
                     !retEventosWorkflow.Success ||
                     retEventosWorkflow.Data == null ||
                     retEventosWorkflow.Data.Count == 0)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = retEventosWorkflow?.Message ?? "Error: no se recibió respuesta válida al consultar los eventos del workflow.",
                        ErrorMessage = retEventosWorkflow?.ErrorMessage ?? "Datos nulos o vacíos en la respuesta.",
                        Data = null
                    };
                }
                var retCompilaEvento = await _scriptActividadesR
                    .CompilaEventoActividad(retEventosWorkflow.Data);

                if (!retCompilaEvento.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = retCompilaEvento.Message,
                        ErrorMessage = retCompilaEvento.ErrorMessage,
                        Data = null
                    };
                }

                // 🧠 Aquí antes hacías:
                //   For Each item In RetCompilaEvento.data
                //       SetSessionValue(item.Key, item.Value)
                //       GlobalStore.Set(item.Key, item.Value)
                //   Next
                //
                // Ahora hacemos un mapeo genérico: key → propiedad en _sesion (por reflexión).
                if (retCompilaEvento.Data is IDictionary<string, object> eventosDict)
                {
                    foreach (var kv in eventosDict)
                    {
                        var prop = _sesion.GetType().GetProperty(kv.Key);
                        if (prop == null || !prop.CanWrite) continue;

                        object? value = kv.Value;

                        try
                        {
                            if (value != null && prop.PropertyType != value.GetType())
                            {
                                value = Convert.ChangeType(value, prop.PropertyType);
                            }

                            prop.SetValue(_sesion, value);
                        }
                        catch
                        {
                            // Si alguna conversión falla, simplemente la ignoramos.
                        }
                    }
                }

                // ============================================================
                // 6️⃣ Registrar log de usuario Workflow (si aplica)
                // ============================================================
                if (registraLog)
                {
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
                    string IpUsuario = ipHelper.ObtenerDireccionIP(_httpContextAccessor.HttpContext);
                    var resultado = await dateHelper.FormateaFechaAsync();
                    if (resultado.Estado != "YES")
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = resultado.Estado,
                            ErrorMessage = resultado.Estado,
                            Data = null};
                    }
                    var ret = await _logUsuarioR
                        .RegistraLogUsuarioWorkflow(idUsuarioWorkflow, defaultDbAlias, IpUsuario, resultado.FechaDateTIME, jsonSerializado);

                    if (!ret.Success)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = ret.Message,
                            ErrorMessage = ret.ErrorMessage,
                            Data = ret.Data,
                            Meta = ret.Meta
                        };
                    }
                }

                // ============================================================
                // 7️⃣ Variables de sesión relacionadas al Workflow
                // ============================================================

                // Antes:
                // GlobalStore.Set("defaultDbAliasWF", defaultDbAlias)
                // SetSessionValue("defaultDbAliasWF", defaultDbAlias)
                

                if (restIntervalo.Data != null)
                {
                    _sesion.Intervalo = restIntervalo.Data.Intervalo;
                }

                // Session global (workflow)
                _sesion.Id_Usuario_Workflow = restUsuarioWorkflow.Data.idU_suario;
                _sesion.Id_Ruta_Workflow = restUsuarioWorkflow.Data.Grupos_Workflow_Rutas_Workflow_id_Ruta;
                _sesion.Id_Grupo_Workflow = restUsuarioWorkflow.Data.Grupos_Workflow_Id_Grupo;
                _sesion.Login_Usuario_Workfow = restUsuarioWorkflow.Data.login_Usuario;
                _sesion.Parametro_Intervalo_workflow = restUsuarioWorkflow.Data.Intervalo_Usuario;

                int idUsuarioGestion = restUsuarioWorkflow.Data.Relacion_Gestion;

                // ============================================================
                // 8️⃣ Si se quiere iniciar también Gestión + DocuArchi + Radicación
                // ============================================================
                if (estadoModuloInicio)
                {
                    if (idUsuarioGestion == 0)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = "El perfil de usuario workflow no está relacionado al usuario de gestión, imposible iniciar la sesión",
                            ErrorMessage = restUsuarioWorkflow.ErrorMessage,
                            Data = restUsuarioWorkflow.Data,
                            Meta = restUsuarioWorkflow.Meta
                        };
                    }

                    var remitDestInterno = await _remitDestInternoR
                        .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAliasGestion);

                    if (!remitDestInterno.success)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = remitDestInterno.message,
                            ErrorMessage = remitDestInterno.message,
                            Data = null
                        };
                    }

                   
                    var restGestion = await _remitDestInternoPerfilProduccionR
                        .AsignaPermisosPerfilUsuarioGestion(idUsuarioGestion, defaultDbAliasGestion);

                    if (!restGestion.Success)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = "No fue posible asignar permisos al usuario de gestión.",
                            ErrorMessage = restGestion.ErrorMessage,
                            Data = null,
                            Meta = restGestion.Meta
                        };
                    }
                }

               

                return new AppResponse<object>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = null,
                    Meta = rest.Meta
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error al iniciar módulo workflow: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }
    }
}


using AutoMapper;
using DocuArchiCore.Abstractions.Security;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Home.Menu;
using MiApp.DTOs.DTOs.Radicacion.PlatillaRadicado;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Home.Menu;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Home.Menu;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace MiApp.Services.Service.Home.Menu
{
    public interface IMenuL
    {
        Task<Repository.ErrorController.AppResponse<object>> FiltraEstructuraPermisosMenuPrincipal(
            string tipoModulo,
            int idUusuarioGestion,
            List<RaMenuPrincipal> raMenuPrincipal,
            string defaultDbAlias);
        Task<AppResponses<object>> InicioMenuPrincipal(int idUusuarioGestion);
    }
    public class MenuL : IMenuL
    {
        private readonly ISesionRadicacion sesionRadicacion;
        private readonly ISesionWorkflow sesionWorkflow;
        private readonly ISesionGestionDocumental sesionGestionDocumental;
        private readonly IPermisosPlantillaR _permisosPlantillaRadicadoR;
        private readonly ISesionActual _sesionActual;
        private readonly IMenuR _menuR;
        private readonly IMapper mapper;
        private readonly ICurrentUserService _currentUser;
        private readonly IRemitDestInternoR _remitDestInternoR;
        private readonly IRbacPermissionService _rbacPermissionService;
        private readonly ILogger<MenuL> _logger;
        public MenuL(ISesionRadicacion permisosPlantillaR, ISesionWorkflow sesionWorkflow, ISesionGestionDocumental sesionGestionDocumental, IPermisosPlantillaR permisosPlantillaRadicadoR, ISesionActual sesionActual, IMenuR menuR, IMapper mapper, ICurrentUserService currentUser, IRemitDestInternoR remitDestInternoR, IRbacPermissionService rbacPermissionService, ILogger<MenuL> logger)
        {
            sesionRadicacion = permisosPlantillaR;
            this.sesionWorkflow = sesionWorkflow;
            this.sesionGestionDocumental = sesionGestionDocumental;
            _permisosPlantillaRadicadoR = permisosPlantillaRadicadoR;
            _sesionActual = sesionActual;
            _menuR = menuR;
            this.mapper = mapper;
            _currentUser = currentUser;
            _remitDestInternoR = remitDestInternoR;
            _rbacPermissionService = rbacPermissionService;
            _logger = logger;
        }

        /// <summary>
        /// Función para filtrar la estructura del menú principal según los permisos del usuario.
        /// Ing Miguel Angel Urueta Miranda
        /// 2025-10-08
        /// </summary>
        /// <param name="tipoModulo"></param>
        /// <param name="raMenuPrincipal"></param>
        /// <param name="defaultDbAlias"></param>
        /// <returns></returns>
        public async Task<Repository.ErrorController.AppResponse<object>> FiltraEstructuraPermisosMenuPrincipal(string tipoModulo,
                                                                                                                int idUusuarioGestion,
                                                                                                                List<RaMenuPrincipal> raMenuPrincipal,
                                                                                                                string defaultDbAlias)
        {
            try
            {
                var nodosNoPermitidos = new List<string>();
                var permisos = _currentUser.Permisos;
                // ----------------------------------------
                // PERMISOS WORKFLOW 
                // ----------------------------------------  
                if (!_currentUser.HasPermission("wf.diagramador")) {

                    nodosNoPermitidos.AddRange(new[]
                    {
                     "WF-DR-06", "WF-DF-07"
                     
                    });
                }
                if (!_currentUser.HasPermission("wf.tarea.flujos.consultar"))
                    nodosNoPermitidos.Add("WF-TR-02");
                //-----------------------------------------
                //Modulo gestión SII
                //----------------------------------------
                if (!_currentUser.HasPermission("wf.flujo.gestionar"))
                    nodosNoPermitidos.Add("WF-GF-04");
                //-----------------------------------------
                //Modulo migración SII
                //----------------------------------------
                if (!_currentUser.HasPermission("wf.sii.modulo.migracion"))
                    nodosNoPermitidos.Add("WF-GF-05");

                if (tipoModulo != "WORKFLOW DOCUMENTAL")
                    nodosNoPermitidos.Add("WF-PC-09");

                if (tipoModulo != "DOCUARCHI CONTENEDOR")
                    nodosNoPermitidos.Add("DA-CLI-02");

                // ----------------------------------------
                // PERMISOS RADICACIÓN   ra.interna.radicacion
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.correspondencia.gestion.simple"))
                    nodosNoPermitidos.Add("CR-HR-12");
                // ----------------------------------------
                // Permiso radicacion interna
                // RA_PERMISO_RADICACION_INTERNA  
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.interna.radicacion"))
                    nodosNoPermitidos.Add("CR-HR-13");
             
                // ----------------------------------------
                // Permiso radicacion interna consulta
                // RA_PERMISO_RADICACION_INTERNA_CONSULTA 
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.interna.consultar"))
                    nodosNoPermitidos.Add("CR-HR-14");
                
                // ----------------------------------------
                // Permiso remision radicacion interna
                // RA_PERMISO_REMISION_CORRESPONDENCIA_INTERNA
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.correspondencia.remision.interna"))
                    nodosNoPermitidos.Add("CR-CR-07");
                
                // ----------------------------------------
                // Permiso gestión respuesta
                // RA_PERMISO_GESTION_RESPUESTA
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.gestion.respuesta"))
                {
                    nodosNoPermitidos.Add("CR-GT-01");
                    nodosNoPermitidos.Add("CR-RE-04");
                }
                
                // ----------------------------------------
                // Permiso historial de gestión
                // RA_PERMISO_HISTORIAL_CORRESPONDENCIA
                // ----------------------------------------
                if (!_currentUser.HasPermission("ra.correspondencia.historial"))
                    nodosNoPermitidos.Add("CR-HR-02");
                int permisoRadicado = _currentUser.HasPermission("ra.radicado.crear") ? 1 : 0;
                int permisoConsultaRad = _currentUser.HasPermission("ra.consultar") ? 1 : 0;



                // ========================================================================
                // CONSULTA PLANTILLAS RADICADO (FUERTEMENTE TIPADA)
                // ========================================================================
                RemitDestInterno? remitedest = null;
                AppResponse<List<PlantillaRadicadoDTO>>? retPlantilla = null;

                // 🔹 Solo si NO es gestor documental
                if (tipoModulo != "GESTOR DOCUMENTAL")
                {
                    var restRemitDest = await _remitDestInternoR
                        .SolicitaEstructuraIdUsuarioGestion(idUusuarioGestion, defaultDbAlias);

                    if (!restRemitDest.success || restRemitDest.data == null)
                    {
                        return new Repository.ErrorController.AppResponse<object>
                        {
                            Success = false,
                            Message = restRemitDest?.message ?? "Imposible encontrar el usuario gestión",
                            ErrorMessage = restRemitDest?.message,
                            Data = null
                        };
                    }

                    remitedest = restRemitDest.data;
                }

                // 🔹 Evaluación correcta de permisos
                if (
                    (permisoRadicado != 0 || permisoConsultaRad != 0) &&
                    tipoModulo != "GESTOR DOCUMENTAL" &&
                    remitedest != null
                )
                {
                    retPlantilla = await _permisosPlantillaRadicadoR
                        .SolicitaPlantillasRadicadoPermitidasUsuarioRadicador(
                            remitedest.Relacion_Id_Usuario_Radicacion,
                            defaultDbAlias);

                    if (retPlantilla == null || !retPlantilla.Success)
                    {
                        return new Repository.ErrorController.AppResponse<object>
                        {
                            Success = false,
                            Message = retPlantilla?.Message ?? "NO_RESULT",
                            ErrorMessage = retPlantilla?.ErrorMessage ?? retPlantilla?.Message,
                            Data = null
                        };
                    }
                }


                // ========================================================================
                // MÉTODO LOCAL PARA AGREGAR NODOS DINÁMICOS
                // ========================================================================
                //void AgregarNodosDinamicos(string padreNode, string pageName, string nodePrefix)
                //{
                //    try
                //    {
                //        // Si NO hay permiso ↓
                //        if (permisoRadicado != 1 || retPlantilla == null)
                //        {
                //            nodosNoPermitidos.Add(padreNode);
                //            return;
                //        }

                //        if (retPlantilla.Message == "NO_RECORD_FOUND" ||
                //            retPlantilla.Data == null ||
                //            retPlantilla.Data.Count == 0)
                //        {
                //            nodosNoPermitidos.Add(padreNode);
                //            return;
                //        }

                //        // Buscar nodo padre
                //        var padre = raMenuPrincipal.FirstOrDefault(x =>
                //            x.ValueNode.Equals(padreNode, StringComparison.OrdinalIgnoreCase));

                //        if (padre == null)
                //        {
                //            throw new Exception($"El ítem {padreNode} no existe en el menú.");
                //        }

                //        int contador = 1500000;

                //        foreach (var item in retPlantilla.Data)
                //        {
                //            raMenuPrincipal.Add(new RaMenuPrincipal
                //            {
                //                IdPadre = padre.IdMenuPrincipal,
                //                IdMenuPrincipal = contador,
                //                IdPlantilla = item.System_Plantilla_Radicado_id_Plantilla,
                //                TipoPlantilla = item.TIPO_PLANTILLA,
                //                ValueNode = $"{nodePrefix}-{contador}",
                //                ValueCard = $"{nodePrefix}_card_boton-{contador}",
                //                TIpoModulo = "RD",
                //                UrlNode = "/Radicacion/",
                //                PageName = pageName,
                //                NombreModulo = item.NOMBRE_PLANTILLA_RADICADO,
                //                Icono = "fa-regular fa-mailbox-open-letter",
                //                NodoPlantillaRadicado = item.NOMBRE_PLANTILLA_RADICADO
                //            });

                //            contador++;
                //        }
                //    }
                //    catch (Exception ex)
                //    {
                //        nodosNoPermitidos.Add(padreNode);
                //        Console.WriteLine($"ERROR agregando nodos dinámicos {padreNode}: {ex.Message}");
                //    }
                //}
                //int contadorGlobal = 1500000;
                //void AgregarNodosDinamicos(string padreNode, string pageName, string nodePrefix)
                //{
                //    try
                //    {
                //        if ((permisoRadicado != 1 && permisoConsultaRad != 1))
                //            return;

                //        if (retPlantilla?.Data == null || retPlantilla.Data.Count == 0)
                //            return;

                //        var padre = raMenuPrincipal.FirstOrDefault(x =>
                //            x.ValueNode.Equals(padreNode, StringComparison.OrdinalIgnoreCase));

                //        if (padre == null)
                //            return;

                //        foreach (var item in retPlantilla.Data)
                //        {
                //            raMenuPrincipal.Add(new RaMenuPrincipal
                //            {
                //                IdPadre = padre.IdMenuPrincipal,
                //                IdMenuPrincipal = contadorGlobal++,
                //                IdPlantilla = item.System_Plantilla_Radicado_id_Plantilla,
                //                TipoPlantilla = item.TIPO_PLANTILLA,
                //                ValueNode = $"{nodePrefix}-{contadorGlobal}",
                //                ValueCard = $"{nodePrefix}_card_boton-{contadorGlobal}",
                //                TIpoModulo = "RD",
                //                UrlNode = "/Radicacion/",
                //                PageName = pageName,
                //                NombreModulo = item.NOMBRE_PLANTILLA_RADICADO,
                //                Icono = "fa-regular fa-mailbox-open-letter",
                //                NodoPlantillaRadicado = item.NOMBRE_PLANTILLA_RADICADO
                //            });
                //        }
                //    }
                //    catch (Exception ex)
                //    {
                //        Console.WriteLine($"ERROR agregando nodos dinámicos {padreNode}: {ex.Message}");
                //    }
                //}

                // ========================================================================
                // CREAR NODOS DINÁMICOS
                // ========================================================================
                //AgregarNodosDinamicos("CR-PR-11", "Radicacion", "CR-PR-11-1");
                //AgregarNodosDinamicos("CR-PR-15", "ConsultaRadicacion", "CR-PR-15-1");

                // ========================================================================
                // FILTRAR NODOS NO PERMITIDOS + DESCENDIENTES
                // ========================================================================
                var idsNoPermitidos = new HashSet<int>(
                    raMenuPrincipal
                        .Where(x => nodosNoPermitidos.Contains(x.ValueNode, StringComparer.OrdinalIgnoreCase))
                        .Select(x => (int)x.IdMenuPrincipal)
                );

                void BuscarHijos(int idPadre)
                {
                    var hijos = raMenuPrincipal
                        .Where(x => x.IdPadre == idPadre)
                        .Select(x => (int)x.IdMenuPrincipal)
                        .ToList();

                    foreach (var hijo in hijos)
                    {
                        if (idsNoPermitidos.Add(hijo))
                            BuscarHijos(hijo);
                    }
                }
                foreach (var id in idsNoPermitidos.ToList())
                    BuscarHijos(id);

                var listaFiltrada = raMenuPrincipal
                    .Where(n => !idsNoPermitidos.Contains((int)n.IdMenuPrincipal))
                    .ToList();
                listaFiltrada = await ApplyDeclarativeMenuPermissionsAsync(listaFiltrada, defaultDbAlias);
                return new AppResponse<object>
                {
                    Success = true,
                    Message = "Estructura del menú principal filtrada correctamente.",
                    Data = listaFiltrada
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error general filtrando estructura del menú principal.",
                    ErrorMessage = null,
                    Data = null
                };
            }
        }

        private async Task<List<RaMenuPrincipal>> ApplyDeclarativeMenuPermissionsAsync(
            List<RaMenuPrincipal> menu,
            string defaultDbAlias)
        {
            var resolution = await _rbacPermissionService.ResolveMenuPermissionsAsync(defaultDbAlias);
            var candidates = menu.Where(x => x.VisibleNode != 0).ToList();
            if (!resolution.SourceAvailable)
            {
                var hidden = candidates.Count(x => IsAdministrativeNode(x));
                _logger.LogWarning("Menu RBAC unavailable; administrative nodes hidden usuarioId={UsuarioId} alias={Alias} read={Read} hidden={Hidden}",
                    _currentUser.UserIdInt, defaultDbAlias, menu.Count, hidden);
                return candidates.Where(x => !IsAdministrativeNode(x)).ToList();
            }

            var permissionSet = _currentUser.Permisos
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var requirements = resolution.Requirements
                .GroupBy(x => x.MenuId)
                .ToDictionary(x => x.Key, x => x.Select(y => y.PermissionCode).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var visible = candidates.ToDictionary(x => x.IdMenuPrincipal);

            // Repeated bottom-up pruning is bounded by the number of menu nodes and
            // preserves an ancestor whenever an authorized descendant remains.
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var node in visible.Values.ToList())
                {
                    if (!resolution.ProtectedMenuIds.Contains((uint)node.IdMenuPrincipal))
                        continue;

                    var hasPermission = requirements.TryGetValue((uint)node.IdMenuPrincipal, out var required) &&
                        required.Any(permissionSet.Contains);
                    var hasVisibleChild = visible.Values.Any(child => child.IdPadre == node.IdMenuPrincipal);
                    if (!hasPermission && !hasVisibleChild)
                    {
                        visible.Remove(node.IdMenuPrincipal);
                        changed = true;
                    }
                }

                foreach (var node in visible.Values.ToList())
                {
                    if (IsAdministrativeNode(node) &&
                        !resolution.ProtectedMenuIds.Contains((uint)node.IdMenuPrincipal) &&
                        !visible.Values.Any(child => child.IdPadre == node.IdMenuPrincipal))
                    {
                        visible.Remove(node.IdMenuPrincipal);
                        changed = true;
                    }
                }
            }

            return menu.Where(x => visible.ContainsKey(x.IdMenuPrincipal)).ToList();
        }

        private static bool IsAdministrativeNode(RaMenuPrincipal node) =>
            string.Equals(node.TIpoModulo?.Trim(), "ADM", StringComparison.OrdinalIgnoreCase);

        public async Task<AppResponses<object>> InicioMenuPrincipal(int idUusuarioGestion)
        {
            try
            {
                string tipo = _sesionActual.TIPOMODULO switch
                {
                    "WORKFLOW DOCUMENTAL" => "WF",
                    "GESTOR DOCUMENTAL" => "",
                    "DOCUARCHI CONTENEDOR" => "DA",
                    _ => ""
                };
                var result = await _menuR.SolicitaEstructuraMenuPrincipal(
                   tipo,
                   _sesionActual.DefaultDbAlias
               );

                if (result == null || result.Success != true || result.Data == null)
                {
                    var errorResponse = new AppResponses<object>
                    {
                        success = false,
                        message = "No se pudo obtener la estructura del menú principal.",
                        errors = new[] { 
                           new  AppError { 
                                Type = "MenuError", 
                                Message = "Error sanitizado. Consulte el requestId de la operación.", 
                                Field = null
                            }
                        },
                        data = null,
                        meta = new DTOs.DTOs.Utilidades.AppMeta { RequestId = Activity.Current?.Id }
                    };

                    return errorResponse;
                }
                var restMenu = await FiltraEstructuraPermisosMenuPrincipal(
                   _sesionActual.TIPOMODULO, idUusuarioGestion,
                   result.Data,
                   _sesionActual.DefaultDbAlias
               );
                if (restMenu== null || restMenu.Success!=true || restMenu.Data == null)
                {
                    var errorResponse = new DTOs.DTOs.Utilidades.AppResponses<object>
                    {
                        success = false,
                        message = "No se pudo filtrar la estructura del menú principal.",
                        errors = new[] {
                           new  AppError {
                                Type = "MenuFilterError",
                                Message = "Error sanitizado. Consulte el requestId de la operación.",
                                Field = null
                            }
                        },
                        data = restMenu.Data,
                        meta = new DTOs.DTOs.Utilidades.AppMeta { RequestId = Activity.Current?.Id }
                    };
                    return errorResponse;
                }
                var menuList = restMenu.Data as List<RaMenuPrincipal>; 
              
                List<RaMenuPrincipalDto> dtoList = mapper.Map<List<RaMenuPrincipalDto>>(menuList);
               
                var response = new DTOs.DTOs.Utilidades.AppResponses<object>
                {
                    success = restMenu.Success,
                    message = restMenu.Message,
                    errors = [],
                    data = dtoList,
                    meta = new DTOs.DTOs.Utilidades.AppMeta { RequestId = Activity.Current?.Id }
                };
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Menu service failed requestId={RequestId} usuarioId={UsuarioId}",
                    Activity.Current?.Id ?? "unknown", _currentUser.UserIdInt);
                return new DTOs.DTOs.Utilidades.AppResponses<object>
                {
                    success = false,
                    message = "No fue posible cargar el menú principal.",
                    errors = new[] { 
                        new AppError { 
                            Type = "GeneralError", 
                            Message = "Error sanitizado. Consulte el requestId de la operación.", 
                            Field = null
                        }
                    } ,
                    data = null
                };
            }
        }
    }
}

using DocuArchiCore.Abstractions.Security;
using MiApp.DTOs.DTOs.Radicacion.PlatillaRadicado;
using MiApp.Models.Models.Home.Menu;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using System.Dynamic;
using System.Text.Json;
namespace MiApp.Services.Service.Home.Menu
{
    public interface IMenuL
    {
        Task<AppResponse<object>> FiltraEstructuraPermisosMenuPrincipal(
            string tipoModulo,
            List<RaMenuPrincipal> raMenuPrincipal,
            string defaultDbAlias);
    }
    public  class MenuL: IMenuL
    {
        private readonly ISesionRadicacion sesionRadicacion;
        private readonly ISesionWorkflow sesionWorkflow;
        private readonly ISesionGestionDocumental sesionGestionDocumental;
        private readonly IPermisosPlantillaR _permisosPlantillaRadicadoR;
        public MenuL(ISesionRadicacion permisosPlantillaR, ISesionWorkflow sesionWorkflow, ISesionGestionDocumental sesionGestionDocumental, IPermisosPlantillaR permisosPlantillaRadicadoR)
        {
            sesionRadicacion = permisosPlantillaR;
            this.sesionWorkflow = sesionWorkflow;
            this.sesionGestionDocumental = sesionGestionDocumental;
            _permisosPlantillaRadicadoR = permisosPlantillaRadicadoR;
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
        public async Task<AppResponse<object>> FiltraEstructuraPermisosMenuPrincipal(string tipoModulo,
                                                                                     List<RaMenuPrincipal> raMenuPrincipal,
                                                                                     string defaultDbAlias)
        {
            try
            {
                var nodosNoPermitidos = new List<string>();

                // ----------------------------------------
                // PERMISOS WORKFLOW
                // ----------------------------------------
                if (sesionWorkflow.WF_DIAGRAMADOR == 0)
                {
                    nodosNoPermitidos.AddRange(new[]
                    {
                "WF-DR-06", "WF-DF-07",
                "WF-GF-04", "WF-GF-05"
            });
                }

                if (sesionWorkflow.UTIL_CONSULTA_FJUJOS_TAREA == 0)
                    nodosNoPermitidos.Add("WF-TR-02");

                if (tipoModulo != "WORKFLOW DOCUMENTAL")
                    nodosNoPermitidos.Add("WF-PC-09");

                if (tipoModulo != "DOCUARCHI CONTENEDOR")
                    nodosNoPermitidos.Add("DA-CLI-02");

                // ----------------------------------------
                // PERMISOS RADICACIÓN
                // ----------------------------------------
                if (sesionRadicacion.RA_PERMISO_GESTION_CORRESPONDENCIA_SIMPLE == 0)
                    nodosNoPermitidos.Add("CR-HR-12");

                if (sesionRadicacion.RA_PERMISO_RADICACION_INTERNA == 0)
                    nodosNoPermitidos.Add("CR-HR-13");

                if (sesionRadicacion.RA_PERMISO_RADICACION_INTERNA_CONSULTA == 0)
                    nodosNoPermitidos.Add("CR-HR-14");

                if (sesionRadicacion.RA_PERMISO_REMISION_CORRESPONDENCIA_INTERNA == 0)
                    nodosNoPermitidos.Add("CR-CR-07");

                if (sesionRadicacion.RA_PERMISO_GESTION_RESPUESTA == 0)
                {
                    nodosNoPermitidos.Add("CR-GT-01");
                    nodosNoPermitidos.Add("CR-RE-04");
                }

                if (sesionRadicacion.RA_PERMISO_HISTORIAL_CORRESPONDENCIA == 0)
                    nodosNoPermitidos.Add("CR-HR-02");

                int permisoRadicado = sesionRadicacion.RA_PERMISO_RADICADO;
                int permisoConsultaRad = sesionRadicacion.RA_PERMISO_CONSULTA;

                // ========================================================================
                // CONSULTA PLANTILLAS RADICADO (FUERTEMENTE TIPADA)
                // ========================================================================
                AppResponse<List<PlantillaRadicadoDTO>> retPlantilla = null;

                if (permisoRadicado != 0 || permisoConsultaRad != 0)
                {
                    retPlantilla = await _permisosPlantillaRadicadoR
                        .SolicitaPlantillasRadicadoPermitidasUsuarioRadicador(
                            sesionRadicacion.RA_ID_USUARIO,
                            defaultDbAlias);

                    // Validación total
                    if (retPlantilla == null ||
                        retPlantilla.Success != true)
                    {
                        return new AppResponse<object>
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
                void AgregarNodosDinamicos(string padreNode, string pageName, string nodePrefix)
                {
                    try
                    {
                        // Si NO hay permiso ↓
                        if (permisoRadicado != 1 || retPlantilla == null)
                        {
                            nodosNoPermitidos.Add(padreNode);
                            return;
                        }

                        if (retPlantilla.Message == "NO_RECORD_FOUND" ||
                            retPlantilla.Data == null ||
                            retPlantilla.Data.Count == 0)
                        {
                            nodosNoPermitidos.Add(padreNode);
                            return;
                        }

                        // Buscar nodo padre
                        var padre = raMenuPrincipal.FirstOrDefault(x =>
                            x.ValueNode.Equals(padreNode, StringComparison.OrdinalIgnoreCase));

                        if (padre == null)
                        {
                            throw new Exception($"El ítem {padreNode} no existe en el menú.");
                        }

                        int contador = 1500000;

                        foreach (var item in retPlantilla.Data)
                        {
                            raMenuPrincipal.Add(new RaMenuPrincipal
                            {
                                IdPadre = padre.IdMenuPrincipal,
                                IdMenuPrincipal = contador,
                                IdPlantilla = item.System_Plantilla_Radicado_id_Plantilla,
                                TipoPlantilla = item.TIPO_PLANTILLA,
                                ValueNode = $"{nodePrefix}-{contador}",
                                ValueCard = $"{nodePrefix}_card_boton-{contador}",
                                TIpoModulo = "RD",
                                UrlNode = "/Radicacion/",
                                PageName = pageName,
                                NombreModulo = item.NOMBRE_PLANTILLA_RADICADO,
                                Icono = "fa-regular fa-mailbox-open-letter",
                                NodoPlantillaRadicado = item.NOMBRE_PLANTILLA_RADICADO
                            });

                            contador++;
                        }
                    }
                    catch (Exception ex)
                    {
                        nodosNoPermitidos.Add(padreNode);
                        Console.WriteLine($"ERROR agregando nodos dinámicos {padreNode}: {ex.Message}");
                    }
                }

                // ========================================================================
                // CREAR NODOS DINÁMICOS
                // ========================================================================
                AgregarNodosDinamicos("CR-PR-11", "Radicacion", "CR-PR-11-1");
                AgregarNodosDinamicos("CR-PR-15", "ConsultaRadicacion", "CR-PR-15-1");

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
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }


        //public async Task<AppResponse<object>> FiltraEstructuraPermisosMenuPrincipal(
        //    string tipoModulo,
        //    List<RaMenuPrincipal> raMenuPrincipal,
        //    string defaultDbAlias)
        //{
        //    try
        //    {
        //        var nodosNoPermitidos = new List<string>();

        //        // -------------------------------
        //        // PERMISOS WORKFLOW
        //        // -------------------------------
        //        if (sesionWorkflow.WF_DIAGRAMADOR == 0)
        //        {
        //            nodosNoPermitidos.AddRange(new[]
        //            {
        //                "WF-DR-06", "WF-DF-07",
        //                "WF-GF-04", "WF-GF-05"
        //            });
        //        }

        //        var valor = sesionWorkflow.UTIL_CONSULTA_FJUJOS_TAREA;
        //        int permisoConsulta = valor;
        //        if (permisoConsulta == 0) nodosNoPermitidos.Add("WF-TR-02");

        //        if (tipoModulo != "WORKFLOW DOCUMENTAL")
        //            nodosNoPermitidos.Add("WF-PC-09");

        //        if (tipoModulo != "DOCUARCHI CONTENEDOR")
        //            nodosNoPermitidos.Add("DA-CLI-02");

        //        // -------------------------------
        //        // PERMISOS RADICACIÓN
        //        // -------------------------------
        //        valor = sesionRadicacion.RA_PERMISO_GESTION_CORRESPONDENCIA_SIMPLE;
        //        if (valor  == 0)
        //            nodosNoPermitidos.Add("CR-HR-12");

        //        valor = sesionRadicacion.RA_PERMISO_RADICACION_INTERNA;
        //        if (valor  == 0)
        //            nodosNoPermitidos.Add("CR-HR-13");

        //        valor = sesionRadicacion.RA_PERMISO_RADICACION_INTERNA_CONSULTA;
        //        if (valor == 0)
        //            nodosNoPermitidos.Add("CR-HR-14");

        //        valor = sesionRadicacion.RA_PERMISO_REMISION_CORRESPONDENCIA_INTERNA;
        //        if (valor == 0)
        //            nodosNoPermitidos.Add("CR-CR-07");

        //        valor = sesionRadicacion.RA_PERMISO_GESTION_RESPUESTA;
        //        if (valor == 0)
        //        {
        //            nodosNoPermitidos.Add("CR-GT-01");
        //            nodosNoPermitidos.Add("CR-RE-04");
        //        }

        //        // -------------------------------
        //        // Más permisos (historial, control, radicado)
        //        // -------------------------------
        //        valor = sesionRadicacion.RA_PERMISO_HISTORIAL_CORRESPONDENCIA;
        //        if (valor == 0)
        //            nodosNoPermitidos.Add("CR-HR-02");

        //        int permisoRadicado = sesionRadicacion.RA_PERMISO_RADICADO;
        //        int permisoConsultaRad = sesionRadicacion.RA_PERMISO_CONSULTA;

        //        // ----------------------------------------------------
        //        // PLANTILLAS DE RADICACIÓN
        //        // ----------------------------------------------------
        //        AppResponse<object> retPlantilla = null;

        //        if (permisoRadicado != 0 || permisoConsultaRad != 0)
        //        {
        //            retPlantilla = await _permisosPlantillaRadicadoR
        //                .SolicitaPlantillasRadicadoPermitidasUsuarioRadicador(
        //                    sesionRadicacion.RA_ID_USUARIO,
        //                    defaultDbAlias);

        //            if (!retPlantilla.Success)
        //            {
        //                return new AppResponse<object>
        //                {
        //                    Success = false,
        //                    Message = retPlantilla.Message,
        //                    ErrorMessage = retPlantilla.ErrorMessage,
        //                    Data = null
        //                };
        //            }
        //        }

        //        // ============================================================
        //        // 🔥 Add Child Nodes dynamically (CR-PR-11)
        //        // ============================================================
        //        if (permisoRadicado == 1 && retPlantilla != null)
        //        {
        //            if (retPlantilla.Message != "NO_RECORD_FOUND")
        //            {
        //                var padre = raMenuPrincipal.FirstOrDefault(x =>
        //                    x.ValueNode.Equals("CR-PR-11", StringComparison.OrdinalIgnoreCase));

        //                if (padre == null)
        //                {
        //                    return new AppResponse<object>
        //                    {
        //                        Success = false,
        //                        Message = "Item CR-PR-11 no encontrado.",
        //                        ErrorMessage = "CR-PR-11 no existe.",
        //                        Data = null
        //                    };
        //                }

        //                int contador = 1500000;
        //                var lista = retPlantilla.Data as List<dynamic>;

        //                foreach (var item in lista)
        //                {
        //                    raMenuPrincipal.Add(new RaMenuPrincipal
        //                    {
        //                        IdPadre = padre.IdMenuPrincipal,
        //                        IdMenuPrincipal = contador,
        //                        IdPlantilla = item.System_Plantilla_Radicado_id_Plantilla,
        //                        TipoPlantilla = item.TIPO_PLANTILLA,
        //                        ValueNode = $"CR-PR-11-1-{contador}",
        //                        ValueCard = $"CR-PR-11-1_card_boton-{contador}",
        //                        TIpoModulo = "RD",
        //                        UrlNode = "/Radicacion/",
        //                        PageName = "Radicacion",
        //                        NombreModulo = item.NOMBRE_PLANTILLA_RADICADO,
        //                        Icono = "fa-regular fa-mailbox-open-letter",
        //                        NodoPlantillaRadicado = item.NOMBRE_PLANTILLA_RADICADO
        //                    });

        //                    contador++;
        //                }
        //            }
        //            else
        //            {
        //                nodosNoPermitidos.Add("CR-PR-11");
        //            }
        //        }
        //        else
        //        {
        //            nodosNoPermitidos.Add("CR-PR-11");
        //        }

        //        // ============================================================
        //        // 🔥 Add Child Nodes dynamically (CR-PR-15)
        //        // ============================================================
        //        if (permisoRadicado == 1 && retPlantilla != null)
        //        {
        //            if (retPlantilla.Message != "NO_RECORD_FOUND")
        //            {
        //                var padre = raMenuPrincipal.FirstOrDefault(x =>
        //                    x.ValueNode.Equals("CR-PR-15", StringComparison.OrdinalIgnoreCase));

        //                if (padre == null)
        //                {
        //                    return new AppResponse<object>
        //                    {
        //                        Success = false,
        //                        Message = "Item CR-PR-15 no encontrado.",
        //                        ErrorMessage = "CR-PR-15 no existe.",
        //                        Data = null
        //                    };
        //                }

        //                int contador = 1500000;
        //                var lista = retPlantilla.Data as List<dynamic>;

        //                foreach (var item in lista)
        //                {
        //                    raMenuPrincipal.Add(new RaMenuPrincipal
        //                    {
        //                        IdPadre = padre.IdMenuPrincipal,
        //                        IdMenuPrincipal = contador,
        //                        IdPlantilla = item.System_Plantilla_Radicado_id_Plantilla,
        //                        TipoPlantilla = item.TIPO_PLANTILLA,
        //                        ValueNode = $"CR-PR-15-1-{contador}",
        //                        ValueCard = $"CR-PR-15-1_card_boton-{contador}",
        //                        TIpoModulo = "RD",
        //                        UrlNode = "/Radicacion/",
        //                        PageName = "ConsultaRadicacion",
        //                        NombreModulo = item.NOMBRE_PLANTILLA_RADICADO,
        //                        Icono = "fa-regular fa-mailbox-open-letter",
        //                        NodoPlantillaRadicado = item.NOMBRE_PLANTILLA_RADICADO
        //                    });

        //                    contador++;
        //                }
        //            }
        //            else
        //            {
        //                nodosNoPermitidos.Add("CR-PR-15");
        //            }
        //        }
        //        else
        //        {
        //            nodosNoPermitidos.Add("CR-PR-15");
        //        }

        //        // ============================================================
        //        // 🔍 FILTRAR NODOS Y TODOS SUS HIJOS
        //        // ============================================================
        //        var idsNoPermitidos = new HashSet<int>(
        //            raMenuPrincipal
        //                .Where(x => nodosNoPermitidos.Contains(x.ValueNode, StringComparer.OrdinalIgnoreCase))
        //                .Select(x => (int)x.IdMenuPrincipal)
        //        );

        //        void BuscarHijos(int idPadre)
        //        {
        //            var hijos = raMenuPrincipal
        //                .Where(x => x.IdPadre == idPadre)
        //                .Select(x => (int)x.IdMenuPrincipal)
        //                .ToList();

        //            foreach (var hijo in hijos)
        //            {
        //                if (idsNoPermitidos.Add(hijo))
        //                    BuscarHijos(hijo);
        //            }
        //        }

        //        // Agregar los descendientes
        //        foreach (var id in idsNoPermitidos.ToList())
        //            BuscarHijos(id);

        //        // Filtrar final
        //        var listaFiltrada = raMenuPrincipal
        //            .Where(n => !idsNoPermitidos.Contains((int)n.IdMenuPrincipal))
        //            .ToList();

        //        return new AppResponse<object>
        //        {
        //            Success = true,
        //            Message = "Estructura del menú principal filtrada correctamente.",
        //            Data = listaFiltrada
        //        };
        //    }
        //    catch (Exception ex)
        //    {
        //        return new AppResponse<object>
        //        {
        //            Success = false,
        //            Message = "Error general filtrando estructura del menú principal.",
        //            ErrorMessage = ex.Message,
        //            Data = null
        //        };
        //    }
        //}
    }
}

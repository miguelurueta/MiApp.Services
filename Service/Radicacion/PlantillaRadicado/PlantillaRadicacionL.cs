using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;

using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Radicacion.PlatillaRadicado;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.DataAccess;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Radicacion.PlantillaValidacion;
using MiApp.Services.Service.Radicacion.Tramite.Configuracion;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado
{
    public interface IPlantillaRadicacionL
    {
        Task<AppResponses<List<Class_config_general_service>>> SolicitaEstructuraCamposRadicacion(string defaultDbAlias
        );
    }

    public class PlantillaRadicacionL : IPlantillaRadicacionL
    {
        private readonly ISystemPlantillaRadicadoR _ISystemPlantillaRadicadoR;
        private readonly IDetallePlantillaRadicadoR _IDetallePlantillaRadicadoR;
        private readonly IRaScriptActividadesR _lRaScriptActividadesR;
        private readonly ITipoDocEntranteR _TipoDocEntranteR;
        private readonly IRaRadTipoRadicacionR _RaRadTipoRadicacionR;
        private readonly IPlantillaValidacionR _IPlantillaValidacionR;
        private readonly ICamposPlantillaValidacionR _CamposPlantillaValidacionR;
        private readonly IRaValoresCamposSeleccionPlantillaRadicadoR _IRaValoresCamposSeleccionPlantillaRadicadoR;
        private readonly IRadicacionCampoFijoPolicyService _campoFijoPolicy;
        
        public PlantillaRadicacionL(
            ISystemPlantillaRadicadoR iSystemPlantillaRadicadoR,
            IDetallePlantillaRadicadoR iDetallePlantillaRadicadoR,
            IRaScriptActividadesR lRaScriptActividadesR,
            ITipoDocEntranteR tipoDocEntranteR,
            IRaRadTipoRadicacionR raRadTipoRadicacionR,
            IPlantillaValidacionR iPlantillaValidacionR,
            ICamposPlantillaValidacionR camposPlantillaValidacionR,
            IRaValoresCamposSeleccionPlantillaRadicadoR iRaValoresCamposSeleccionPlantillaRadicadoR
,
            IPlantillaValidacionL plantillaValidacionL,
            IRadicacionCampoFijoPolicyService? campoFijoPolicy = null)
        {
            _ISystemPlantillaRadicadoR = iSystemPlantillaRadicadoR;
            _IDetallePlantillaRadicadoR = iDetallePlantillaRadicadoR;
            _lRaScriptActividadesR = lRaScriptActividadesR;
            _TipoDocEntranteR = tipoDocEntranteR;
            _RaRadTipoRadicacionR = raRadTipoRadicacionR;
            _IPlantillaValidacionR = iPlantillaValidacionR;
            _CamposPlantillaValidacionR = camposPlantillaValidacionR;
            _IRaValoresCamposSeleccionPlantillaRadicadoR = iRaValoresCamposSeleccionPlantillaRadicadoR;
            _campoFijoPolicy = campoFijoPolicy ?? new RadicacionCampoFijoPolicyService();
           
        }

        /// <summary>Compone controles y metadata de la plantilla entrante validada, conservando las secciones y políticas de campos existentes.</summary>
        /// <param name="defaultDbAlias">Alias DA autenticado que delimita configuración y catálogos.</param>
        /// <returns>Estructura de controles y campos de esa plantilla o fallo de configuración/consulta, sin elegir tablas de respaldo.</returns>
        public async Task<AppResponses<List<Class_config_general_service>>> SolicitaEstructuraCamposRadicacion(string defaultDbAlias
        )
        {
            var Resultado = new QueryResult<object>();

            try
            {
                // =========================================================
                // 1) Solicita estructura plantilla radicación
                // =========================================================
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var Rest = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _ISystemPlantillaRadicadoR, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);

                if (!Rest.success || Rest.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<List<Class_config_general_service>>(
                        Rest, null, "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
                        "No se pudo encontrar la plantilla de radicación por defecto. Por favor, contacte a su administrador.", campo: "Estrcutura");
                }
                int IdPlantilla = Rest.data.id_Plantilla;
                // =========================================================
                // 2) Solicita campos especializados
                // =========================================================
                var RestCmposEsp = await _IDetallePlantillaRadicadoR.SolicitaCamposEspecializados(
                    IdPlantilla,
                    Rest.data.Tipo_Plantilla,
                    defaultDbAlias,
                    Rest.data.util_fecha_vencimiento,
                    Rest.data.util_cita_respuesta,
                    Rest.data.util_consecutivo_general
                );

                if (RestCmposEsp == null ||
                            RestCmposEsp.Success != true ||
                            RestCmposEsp.Data == null ||
                            !RestCmposEsp.Data.Any())
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = RestCmposEsp?.Message ?? "NO_DATA",
                        errors = new[] {
                            new AppError
                            {
                                Type="DetallePlantillaRadicado.SolicitaEstructuraCamposRadicacio",
                                Message= RestCmposEsp?.Message?? "NO_DATA",
                                Field=""
                            }
                        } ,
                        data = new List<Class_config_general_service>(), // ⚠️ nunca null
                      };
                }

                string NombrePlantillaRadicado = Rest.data.Nombre_Plantilla_Radicado;
                CamposPlantillaDTO[] CamposPlantilla = RestCmposEsp.Data.ToArray();

                // =========================================================
                // 3) Scripts de validación por campo
                // =========================================================
                var RestCampValida = await _lRaScriptActividadesR.ListaCamposValidacionPlantilla(
                    IdPlantilla,
                    defaultDbAlias
                );

                if (RestCampValida.Success == false)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = RestCampValida.Message,
                        errors = new[] {
                            new AppError {
                                 Field="",
                                 Message=RestCampValida.Message,
                                 Type="Lista plantilla radicacion"
                            }
                        },
                        data = null
                    };
                }

                List<validacion_plantilla> CamposPlantillaValidacion = RestCampValida.Data;

                if (CamposPlantillaValidacion != null)
                {
                    for (int i2 = 0; i2 <= CamposPlantillaValidacion.Count - 1; i2++)
                    {
                        for (int i3 = 0; i3 <= CamposPlantilla.Length - 1; i3++)
                        {
                            if (CamposPlantilla[i3].Campo_Plantilla == CamposPlantillaValidacion[i2].Campo_Plantilla)
                            {
                                CamposPlantilla[i3].TIPO_SCRIPT = CamposPlantillaValidacion[i2].TIPO_SCRIPT;
                                CamposPlantilla[i3].COMBINACION_TECLA = CamposPlantillaValidacion[i2].COMBINACION_TECLA;
                                CamposPlantilla[i3].VALOR_SCRIPT = CamposPlantillaValidacion[i2].VALOR_SCRIPT;
                                CamposPlantilla[i3].ESTADO_ESCRIPT = CamposPlantillaValidacion[i2].ESTADO_ESCRIPT;
                                CamposPlantilla[i3].PLATAFORMA_SCRIPT = CamposPlantillaValidacion[i2].PLATAFORMA_SCRIPT;
                                CamposPlantilla[i3].ID_SCRIPT = CamposPlantillaValidacion[i2].ID_SCRIPT;
                            }
                        }
                    }
                }

                var destinosValidacionDinamica = await ConstruirMetadataDestinosValidacionDinamicaAsync(
                    CamposPlantillaValidacion,
                    defaultDbAlias);

                // =========================================================
                // 4) Lista final de configuración de campos (respuesta)
                // =========================================================
                var ClassConfiguracionGeneralCampos = new List<Class_config_general_service>();

                // =========================================================
                // 5) Campo fijo: Tipo trámite
                // =========================================================
                var ParameterCampos = new Class_config_general_service
                {
                    name_campo = "Descripcion_Documento",
                    aleas_campo = "Támite",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 0,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "SELECCION",
                    max_leng_campo = 120,
                    name_space_campo = "",
                    name_tab_control = "div_datos_registro_tramite",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = "tipo_doc_entrante",
                    type_cells_alow_control = "group",
                    error_gestion = "YES",
                    drow_name_controls_destino = "RE_flujo_trabajo",
                    clas_service_control = "NA",
                    obligatorio_campo = 1,
                    valida_capital_text = 0,
                    control_input_class = "form-control-drow",
                    label_input_class_font = "",
                    Tupcae_label = "",
                    tooltipAyuda = "Seleccione el tipo de tramite a radicar para su documento",
                    TagSesion = "CLASIFIC",
                    onChangeAction = "cargargenerico"
                };

                var Reslistramite = await _TipoDocEntranteR.SolicitaListaTipoTramite(
                    IdPlantilla,
                    0,
                    1,
                    defaultDbAlias
                );

                if (Reslistramite.Success == false)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = Reslistramite.Message,
                        errors = new[] {
                             new AppError {
                                  Type="Lista tramtite",
                                  Message=Reslistramite.Message,
                                  Field= "DetallePlantillaRadicado.SolicitaEstructuraCamposRadicacio"
                             }
                        } ,
                        data = null
                    };
                }

                ParameterCampos.ilist_row_drowlist = Reslistramite.Data;

                var config_service_drowlis = new List<Class_config_general_service_drowlist>();
                var item_config_service_drowlis = new Class_config_general_service_drowlist
                {
                    limit_rows = 30,
                    name_dbs_auto = defaultDbAlias,
                    name_table_auto = "ra_relacion_tramite_flujo_wokflow",
                    name_campo_primary = "ID_WF_FLUJO_TRABAJO",
                    tipo_orden = "ASC",
                    name_campo_value = "NOMBRE_FLUJO_TRABAJO",
                    name_campo_orden = "NOMBRE_FLUJO_TRABAJO",
                    name_campo_condicion = "tipo_doc_entrante_id_Tipo_Doc_Entrante",
                    defaultAlias = defaultDbAlias
                };
                config_service_drowlis.Add(item_config_service_drowlis);

                ParameterCampos.config_service_drowlis = config_service_drowlis;
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 6) Campo fijo: Tipo de Radicado
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "TipoRadicado",
                    aleas_campo = "Tipo de Radicado",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 0,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    max_leng_campo = 30,
                    name_space_campo = "",
                    name_tab_control = "",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = "ra_rad_tipo_radicacion",
                    type_cells_alow_control = "group",
                    error_gestion = "YES",
                    drow_name_controls_destino = "",
                    clas_service_control = "NA",
                    obligatorio_campo = 1,
                    valida_capital_text = 0,
                    control_input_class = "form-control-drow",
                    label_input_class_font = "",
                    Tupcae_label = "",
                    tooltipAyuda = "Seleccione el tipo de radicación",
                    TagSesion = "CRECEPCION"
                };

                var ReslistaTipo = await _RaRadTipoRadicacionR.SolicitaListaTipoRadicado(defaultDbAlias);
                if (ReslistaTipo.Success == false)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = ReslistaTipo.Message,
                        errors = new[] {
                            new AppError {
                                Type="Lista Tipo radicado", 
                                Field="DetallePlantillaRadicado.SolicitaListaTipoRadicado",
                                Message=ReslistaTipo.Message
                            }
                        } ,
                        data = null
                    };
                }

                ParameterCampos.ilist_row_drowlist = ReslistaTipo.Data;
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 7) Campo fijo: Flujo trámite (DropDown destino)
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    config_service_drowlis_destino = new List<Class_config_general_service_drowlist>(config_service_drowlis),
                    name_campo = "RE_flujo_trabajo",
                    aleas_campo = "Flujo tramite",
                    alow_null = 1,
                    alow_tipo_value = 1,
                    campo_tip = 0,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "SELECCION",
                    max_leng_campo = 120,
                    name_space_campo = "",
                    name_tab_control = "div_datos_registro_tramite",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    error_gestion = "YES",
                    drow_name_controls_destino = "",
                    clas_service_control = "NA",
                    obligatorio_campo = 1,
                    valida_capital_text = 0,
                    control_input_class = "form-control-drow",
                    label_input_class_font = "",
                    Tupcae_label = "",
                    tooltipAyuda = "Seleccione el tipo de flujo de trabajo del tramite",
                    TagSesion = "CLASIFIC"
                };
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 8) Campo fijo: ASUNTO (AUTOCOMPLETE)
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "ASUNTO",
                    aleas_campo = "Asunto",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 1,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "AUTOCOMPLETE",
                    max_leng_campo = _campoFijoPolicy.ResolverMaxLengthOrDefault("Asunto", 60),
                    name_space_campo = "",
                    name_tab_control = "div_datos_registro_tramite",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    obligatorio_campo = 1,
                    clas_service_control = "NA",
                    Tupcae_label = "",
                    Place_Holder = "",
                    tooltipAyuda = "Digite el asunto en una descripción breve no mas de 60 caracteres",
                    error_gestion = "YES",
                    TagSesion = "CLASIFIC",
                    apiMethod = "ServiceSolicitaDatosAutoCompletePlantillaRadicado",
                    serviceName = "Radicacion",
                    dataClear = "YES"
                };
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 9) Campo fijo: REMITENTE_COR (TOMSELECT + validación)
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "REMITENTE_COR",
                    aleas_campo = "Solicitante",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 15,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "TOMSELECT",
                    max_leng_campo = 120,
                    name_space_campo = "",
                    name_tab_control = "div_datos_registro_tramite",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    obligatorio_campo = 1,
                    clas_service_control = "NA",
                    Tupcae_label = "",
                    Place_Holder = "Digita y valida nombre del solicitante",
                    url_class_service_control_plantilla = "../webservice/WebService_radicacion_Simplificada.asmx",
                    service_control_plantilla = "Service_Solicita_datos_auto_complete_externo",
                    Tom_option = "solicitante",
                    Tom_item = "solicitante",
                    Tom_alow = "1",
                    serviceName = "Radicacion",
                    apiMethod = "ServiceSolicitaDatosAutoCompleteTerceroPlantilla",
                    case_Option = "solicitante",
                    case_Item = "solicitante",
                    placeholder = "Digita y valida nombre del solicitante",
                    tooltipAyuda = "Gestione o agregue el solicitante del tramite",
                    error_gestion = "YES",
                    TagSesion = "CREMIT",
                    onChangeAction = "selectTipo",
                    dataClear = "YES"
                };

                // Asigna id script desde estructura si existe
                for (int i = 0; i <= CamposPlantilla.Length - 1; i++)
                {
                    if (CamposPlantilla[i].Campo_Plantilla == "REMITENTE_COR" || CamposPlantilla[i].ID_SCRIPT != 0)
                        ParameterCampos.id_escript = CamposPlantilla[i].ID_SCRIPT;
                }

                string Tipo_script = "";
                int id_escript = -1;

                var RestTipocampovalid = await _IPlantillaValidacionR.AsignaTipoValidacionCampos(CamposPlantilla, "REMITENTE_COR");
                if (RestTipocampovalid.Success)
                {
                    Tipo_script = RestTipocampovalid.Data?.TipoScript ?? "";
                    id_escript = RestTipocampovalid.Data?.IdSCript ?? 0;
                }
                else
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = RestTipocampovalid.Message,
                        errors = new[] {
                            new AppError {
                                Type="Asinga tipo campo validación",
                                Field="",
                                Message=RestTipocampovalid.Message
                            }
                        } ,
                        data = null
                    };
                }

                var Renombreplanvalida = await _IPlantillaValidacionR.SolicitaNombrePlantillaValidacion(id_escript, defaultDbAlias);
                if (Renombreplanvalida.Success == false)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = Renombreplanvalida.Success,
                        message = Renombreplanvalida.Message,
                        errors = new[] {
                            new AppError {
                                Type="Error",
                                Field="",
                                Message = RestTipocampovalid.Message
                            }
                        },
                        data = null,

                    };
                }

                string NombrePlantillaValidacion = Renombreplanvalida.Data ?? "";

                var RestCamposValidacion = await _CamposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(id_escript,
                    defaultDbAlias);
                if (RestCamposValidacion.Success == false)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = RestCamposValidacion.Success,
                        message = RestCamposValidacion.Message,
                        errors = new[] {
                            new AppError
                            {
                                Type="Error",
                                Field = "",
                                Message= RestTipocampovalid.Message
                            }
                        },
                        data = null
                    };
                }

                var CamposPlantillaValidacionPQR = RestCamposValidacion.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();
                string CampoNombre = "";
                string campo_identificacion = "";
                string campo_anualidad = "";
                string campo_primary_key = "";

                for (int i = 0; i <= CamposPlantillaValidacionPQR.Count - 1; i++)
                {
                    if (CamposPlantillaValidacionPQR[i].Campo_nombre_pqr == 1)
                        CampoNombre = (CamposPlantillaValidacionPQR[i].Nombre_Campo ?? "").ToUpper();

                    if (CamposPlantillaValidacionPQR[i].Campo_Iidenti_pqr == 1)
                        campo_identificacion = (CamposPlantillaValidacionPQR[i].Nombre_Campo ?? "").ToUpper();

                    if (CamposPlantillaValidacionPQR[i].Campo_anualidad_pqr == 1)
                        campo_anualidad = (CamposPlantillaValidacionPQR[i].Nombre_Campo ?? "").ToUpper();

                    if (CamposPlantillaValidacionPQR[i].IDENTI_CAMPO == 1)
                        campo_primary_key = (CamposPlantillaValidacionPQR[i].Nombre_Campo ?? "").ToUpper();
                }

                if (CampoNombre == "")
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = "Imposible encontar el campo nombre del a plantilla de validación",
                        errors = new[] {
                            new AppError
                            {
                                Type="",
                                Field="",
                                Message="Imposible encontar el campo nombre del a plantilla de validación"
                            }
                        },
                        data = null
                    };
                }
                ParameterCampos.Tipo_script = Tipo_script;
                ParameterCampos.id_escript = id_escript;
                ParameterCampos.name_plantilla_validacion = NombrePlantillaValidacion;
                ParameterCampos.campo_nombre_plantilla_val = CampoNombre;
                ParameterCampos.campo_primary_plantilla_val = campo_primary_key;

                ParameterCampos.TomPParameterTomSelelect = new ParameterTomSelelect
                {
                    defaultDbAlias = defaultDbAlias,
                    NombreCampo = CampoNombre,
                    NameCampoPrimary = campo_primary_key,
                    NombrePlantillaValidacion = NombrePlantillaValidacion,
                    id_escript = id_escript,
                    CamposTomList = new List<CamposTomList>(),
                    CamposTomSelect = new List<CamposTomSelect>()
                };

                if (CampoNombre != "")
                    ParameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = CampoNombre });

                if (campo_identificacion != "")
                    ParameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = campo_identificacion });

                if (CampoNombre != "")
                    ParameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = CampoNombre });

                if (campo_identificacion != "")
                    ParameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = campo_identificacion });

                ParameterCampos.TomPParameterTomSelelect.onItemAddAction = "editarRegistro";
                ParameterCampos.TomPParameterTomSelelect.onItemRemoveAction = "eliminarRegistro";

                ClassConfiguracionGeneralCampos.Add(ParameterCampos);


               
                // =========================================================
                // 10) Campo fijo: Destinatario_Cor (TomSelect interno)
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "Destinatario_Cor",
                    aleas_campo = "Responsable del tramite",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 15,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "TOMSELECT",
                    max_leng_campo = 120,
                    name_space_campo = "",
                    name_tab_control = "div_datos_registro_tramite",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    obligatorio_campo = 1,
                    clas_service_control = "NA",
                    Tupcae_label = "",
                    Place_Holder = "Digita y valida nombre del responsable",
                    tooltipAyuda = "Seleccione el responsable del tramite",
                    url_class_service_control_plantilla = "../webservice/WebService_radicacion_Simplificada.asmx",
                    service_control_plantilla = "Service_Solicita_datos_auto_complete_interno",
                    Tom_option = "",
                    Tom_item = "",
                    Tom_alow = "1",
                    serviceName = "Radicacion",
                    apiMethod = "ServiceSolicitaAutoCompleteCamposDinamicos",
                    Tipo_script = "",
                    id_escript = 0,
                    name_plantilla_validacion = "remit_dest_interno",
                    campo_nombre_plantilla_val = "",
                    campo_primary_plantilla_val = "id_Remit_Dest_Int",
                    error_gestion = "YES",
                    TagSesion = "CRDEST",
                    dataClear = "YES"
                };

                ParameterCampos.TomPParameterTomSelelect = new ParameterTomSelelect
                {
                    defaultDbAlias = defaultDbAlias,
                    NombreCampo = "Nombre_Remitente",
                    NameCampoPrimary = "id_Remit_Dest_Int",
                    NombrePlantillaValidacion = "remit_dest_interno",
                    id_escript = 0,
                    CamposTomList = new List<CamposTomList>(),
                    CamposTomSelect = new List<CamposTomSelect>()
                };

                ParameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = "Nombre_Remitente" });
                ParameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = "Cargo_Remite" });
                ParameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = "Nombre_Remitente" });
                ParameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = "Cargo_Remite" });

                ParameterCampos.TomPParameterTomSelelect.onItemAddAction = "";
                ParameterCampos.TomPParameterTomSelelect.onItemRemoveAction = "";

                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 11) Campo fijo: FECHALIMITERESPUESTA
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "FECHALIMITERESPUESTA",
                    aleas_campo = "Fecha Límite Respuesta",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 15,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "DATE",
                    ComportamientoCampo = "DATE",
                    max_leng_campo = 12,
                    name_space_campo = "",
                    name_tab_control = "",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    obligatorio_campo = 1,
                    clas_service_control = "NA",
                    Tupcae_label = "",
                    Place_Holder = "yyyy-mm-dd",
                    tooltipAyuda = "Seleccione la fecha límite de respuesta",
                    url_class_service_control_plantilla = "",
                    service_control_plantilla = "",
                    Tom_option = "",
                    Tom_item = "",
                    Tom_alow = "0",
                    Tipo_script = "",
                    id_escript = 0,
                    name_plantilla_validacion = "",
                    campo_nombre_plantilla_val = "",
                    campo_primary_plantilla_val = "",
                    error_gestion = "YES",
                    TagSesion = "CLASIFIC",
                    dataClear = "YES"
                };
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 12) Campo fijo: ANEXOS_COR (AUTOCOMPLETE)
                // =========================================================
                ParameterCampos = new Class_config_general_service
                {
                    name_campo = "ANEXOS_COR",
                    aleas_campo = "Anexos del Radicado",
                    alow_null = 0,
                    alow_tipo_value = 1,
                    campo_tip = 15,
                    value_campo = "",
                    disable_campo = 0,
                    control_tip_correo = 0,
                    tipo_campo = "VARCHAR",
                    ComportamientoCampo = "AUTOCOMPLETE",
                    max_leng_campo = _campoFijoPolicy.ResolverMaxLengthOrDefault("Anexos_Cor", 60),
                    name_space_campo = "",
                    name_tab_control = "",
                    dbms_control = defaultDbAlias,
                    dms_id_registro = 0,
                    tbl_control = NombrePlantillaRadicado,
                    type_cells_alow_control = "group",
                    obligatorio_campo = 1,
                    clas_service_control = "NA",
                    Tupcae_label = "",
                    Place_Holder = "Describe el anexo",
                    tooltipAyuda = "Descripcion de los enexos del radicado",
                    url_class_service_control_plantilla = "",
                    service_control_plantilla = "",
                    Tom_option = "",
                    Tom_item = "",
                    Tom_alow = "0",
                    Tipo_script = "",
                    id_escript = 0,
                    name_plantilla_validacion = "",
                    campo_nombre_plantilla_val = "",
                    campo_primary_plantilla_val = "",
                    error_gestion = "YES",
                    TagSesion = "CRECEPCION",
                    apiMethod = "ServiceSolicitaDatosAutoCompletePlantillaRadicado",
                    serviceName = "Radicacion",
                    dataClear = "YES"
                };
                ClassConfiguracionGeneralCampos.Add(ParameterCampos);

                // =========================================================
                // 13) Campos dinámicos (de la plantilla)
                // =========================================================
                for (int i3 = 0; i3 <= CamposPlantilla.Length - 1; i3++)
                {
                    if (CamposPlantilla[i3].Estado_Campo == 1 && CamposPlantilla[i3].campo_sistema != 1)
                    {
                        ParameterCampos = new Class_config_general_service
                        {
                            name_campo = CamposPlantilla[i3].Campo_Plantilla,
                            aleas_campo = CamposPlantilla[i3].Alias_Campo,
                            alow_null = 0,
                            alow_tipo_value = 1,
                            campo_tip = 1,
                            value_campo = "",
                            control_tip_correo = 0,
                            tipo_campo = CamposPlantilla[i3].Tipo_Campo,
                            ComportamientoCampo = CamposPlantilla[i3].Comportamiento_Campo,
                            max_leng_campo = 30,
                            name_space_campo = "",
                            name_tab_control = "",
                            dbms_control = defaultDbAlias,
                            dms_id_registro = 0,
                            tbl_control = NombrePlantillaRadicado,
                            type_cells_alow_control = "group",
                            error_gestion = "YES",
                            drow_name_controls_destino = "",
                            clas_service_control = "NA",
                            obligatorio_campo = 1,
                            valida_capital_text = 0,
                            control_input_class = "form-control-drow",
                            label_input_class_font = "",
                            Tupcae_label = "",
                            tooltipAyuda = "Seleccione el tipo",
                            TagSesion = CamposPlantilla[i3].TagSesion,
                            disable_campo = CamposPlantilla[i3].disable_campo
                        };
                       

                        // --- SELECCION -> carga valores por tabla ra_valores_campos...
                        if (CamposPlantilla[i3].Comportamiento_Campo == "SELECCION")
                        {
                            var ReslistaTipoeXterno = await _IRaValoresCamposSeleccionPlantillaRadicadoR
                                .ListaValoresCampoSeleccionPlantillaRadicacion(
                                    IdPlantilla,
                                    CamposPlantilla[i3].Campo_Plantilla,
                                    defaultDbAlias
                                );

                            if (ReslistaTipoeXterno.Success == false)
                            {
                                return new AppResponses<List<Class_config_general_service>>
                                {
                                    success = false,
                                    message = ReslistaTipoeXterno.Message,
                                    errors = new[] {
                                        new AppError {
                                            Type="DetallePlantillaRadicado.SolicitaEstructuraCamposRadicacio",
                                            Field="",
                                            Message=ReslistaTipoeXterno.Message
                                        }
                                    },
                                    data = null,
                                };
                            }
                            else {
                                ParameterCampos.ilist_row_drowlist = ReslistaTipoeXterno.Data;
                            }
    
                        }

                        // --- DIGITACION -> se convierte a AUTOCOMPLETE (como VB)
                        if (CamposPlantilla[i3].Comportamiento_Campo == "DIGITACION")
                        {
                            ParameterCampos.ComportamientoCampo = "AUTOCOMPLETE";
                            ParameterCampos.apiMethod = "ServiceSolicitaDatosAutoCompletePlantillaRadicado";
                            ParameterCampos.serviceName = "Radicacion";
                            ParameterCampos.dataClear = "YES";
                        }

                        ClassConfiguracionGeneralCampos.Add(ParameterCampos);
                    }
                }

                // =========================================================
                // 14) Return final (igual VB)
                // =========================================================
                AplicarMetadataDestinosValidacionDinamica(ClassConfiguracionGeneralCampos, destinosValidacionDinamica);

                return new AppResponses<List<Class_config_general_service>>
                {
                    success = true,
                    message = Reslistramite.Message,
                    errors = new[] { 
                        new AppError {
                            Field="DetallePlantillaRadicado.SolicitaEstructuraCamposRadicacio",
                            Type="Auto complete",
                            Message=Reslistramite.Message
                        }
                    },
                    data = ClassConfiguracionGeneralCampos,
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<Class_config_general_service>>
                {
                    success = false,
                    message = "Error solicitando estructura." + ex.Message,
                    errors = new[] {
                        new AppError
                        {
                            Field="",
                            Type="Error",
                            Message= "Error solicitando estructura." + ex.Message
                        }
                    },
                    data = null
                };
            }
        }

        /// <summary>
        /// Vincula cada destino configurado al campo origen y al script activo que lo completa,
        /// aunque los nombres de origen y destino sean distintos. Omite destinos vacíos y consultas sin relaciones disponibles.
        /// </summary>
        /// <param name="scriptsValidacion">Scripts de la plantilla; solo se consultan los activos con identificador positivo.</param>
        /// <param name="defaultDbAlias">Alias autenticado de la base donde se consultan las relaciones de cada script.</param>
        /// <returns>Destinos indexados sin distinguir mayúsculas, con su origen e identificador de script; vacío si no hay relaciones utilizables.</returns>
        private async Task<Dictionary<string, (string CampoOrigen, int IdScript)>> ConstruirMetadataDestinosValidacionDinamicaAsync(
            List<validacion_plantilla>? scriptsValidacion,
            string defaultDbAlias)
        {
            var destinos = new Dictionary<string, (string CampoOrigen, int IdScript)>(StringComparer.OrdinalIgnoreCase);

            if (scriptsValidacion == null || scriptsValidacion.Count == 0)
            {
                return destinos;
            }

            foreach (var script in scriptsValidacion.Where(x => x.ID_SCRIPT > 0 && x.ESTADO_ESCRIPT == 1))
            {
                var relaciones = await _IPlantillaValidacionR.SolicitaRelacionCamposValidacionDinamica(
                    script.ID_SCRIPT,
                    defaultDbAlias);

                if (!relaciones.Success || relaciones.Data == null)
                {
                    continue;
                }

                foreach (var relacion in relaciones.Data)
                {
                    if (string.IsNullOrWhiteSpace(relacion.Campo_Destino_Plan_Radic))
                    {
                        continue;
                    }

                    destinos[relacion.Campo_Destino_Plan_Radic] = (script.Campo_Plantilla, script.ID_SCRIPT);
                }
            }

            return destinos;
        }

        private static void AplicarMetadataDestinosValidacionDinamica(
            List<Class_config_general_service> campos,
            Dictionary<string, (string CampoOrigen, int IdScript)> destinos)
        {
            if (destinos.Count == 0)
            {
                return;
            }

            foreach (var campo in campos)
            {
                if (string.IsNullOrWhiteSpace(campo.name_campo))
                {
                    continue;
                }

                if (!destinos.TryGetValue(campo.name_campo, out var metadata))
                {
                    continue;
                }

                campo.disable_campo = 1;
                campo.validacionDinamicaDestino = true;
                campo.validacionDinamicaOrigen = metadata.CampoOrigen;
                campo.idScriptOrigen = metadata.IdScript;
            }
        }
    }
}

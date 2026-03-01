using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaValidacion;
namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
  
    public interface IPlantillaValidacionL
    {
        Task<AppResponses<List<Class_config_general_service>>>ConstruirEstructuraConsultaAutoCompletePlantValidacion(int id_escript, string defaultDbAlias, string Tipo_script);
    }
    public class PlantillaValidacionL: IPlantillaValidacionL
    {
        private readonly IPlantillaValidacionR _plantillaValidacionR;
        private readonly ICamposPlantillaValidacionR _camposPlantillaValidacionR;

        public PlantillaValidacionL(IPlantillaValidacionR plantillaValidacionR,
        ICamposPlantillaValidacionR camposPlantillaValidacionR)
        {
            _plantillaValidacionR = plantillaValidacionR; _camposPlantillaValidacionR = camposPlantillaValidacionR;
        }
        /// <summary>
        /// Builds the configuration structure required for the autocomplete validation template query based on the
        /// specified script and database alias.  2026-02-18
        /// </summary>
        /// <remarks>If required template or field information cannot be found, the response indicates
        /// failure and provides an appropriate error message. The returned configuration is intended for use in
        /// scenarios where dynamic validation templates are needed, such as autocomplete or form validation
        /// workflows.</remarks>
        /// <param name="id_escript">The identifier of the script for which the validation template configuration is to be constructed.</param>
        /// <param name="defaultDbAlias">The alias of the default database to use when retrieving template and field information. Cannot be null or
        /// empty.</param>
        /// <param name="Tipo_script">The type of script to associate with the configuration. Determines the script context for the generated
        /// structure.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an AppResponses object with a
        /// list of Class_config_general_service instances representing the constructed configuration. If the operation
        /// fails, the response contains error details and a null data value.</returns>
        public async Task<AppResponses<List<Class_config_general_service>>>
        ConstruirEstructuraConsultaAutoCompletePlantValidacion(int id_escript, string defaultDbAlias, string Tipo_script)
        {
            try
            {
                // 1. Solicitar nombre de plantilla
                var renombrePlanValida = await _plantillaValidacionR.SolicitaNombrePlantillaValidacion(id_escript, defaultDbAlias);
                if (!renombrePlanValida.Success)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = renombrePlanValida.Message,
                        errors = new[] { new AppError { Type = "Error", Message = renombrePlanValida.Message } },
                        data = null
                    };
                }

                string nombrePlantillaValidacion = renombrePlanValida.Data ?? "";

                // 2. Solicitar campos de validación
                var restCamposValidacion = await _camposPlantillaValidacionR.SolicitaCamposPlantillaValidacionPqr(id_escript, defaultDbAlias);
                if (!restCamposValidacion.Success)
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = restCamposValidacion.Message,
                        errors = new[] { new AppError { Type = "Error", Message = restCamposValidacion.Message } },
                        data = null
                    };
                }

                var camposPlantillaValidacionPQR = restCamposValidacion.Data ?? new List<CAMPOS_PLANTILLA_VALIDACION_PQR>();

                // 3. Extraer campos clave
                string campoNombre = camposPlantillaValidacionPQR.FirstOrDefault(c => c.Campo_nombre_pqr == 1)?.Nombre_Campo?.ToUpper() ?? "";
                string campoIdentificacion = camposPlantillaValidacionPQR.FirstOrDefault(c => c.Campo_Iidenti_pqr == 1)?.Nombre_Campo?.ToUpper() ?? "";
                string campoAnualidad = camposPlantillaValidacionPQR.FirstOrDefault(c => c.Campo_anualidad_pqr == 1)?.Nombre_Campo?.ToUpper() ?? "";
                string campoPrimaryKey = camposPlantillaValidacionPQR.FirstOrDefault(c => c.IDENTI_CAMPO == 1)?.Nombre_Campo?.ToUpper() ?? "";

                if (string.IsNullOrEmpty(campoNombre))
                {
                    return new AppResponses<List<Class_config_general_service>>
                    {
                        success = false,
                        message = "Imposible encontrar el campo nombre de la plantilla de validación",
                        errors = new[] { new AppError { Type = "Error", Message = "Campo nombre no encontrado" } },
                        data = null
                    };
                }

                // 4. Construir parámetros
                var parameterCampos = new Class_config_general_service
                {
                    Tipo_script = Tipo_script,
                    id_escript = id_escript,
                    name_plantilla_validacion = nombrePlantillaValidacion,
                    campo_nombre_plantilla_val = campoNombre,
                    campo_primary_plantilla_val = campoPrimaryKey,
                    TomPParameterTomSelelect = new ParameterTomSelelect
                    {
                        defaultDbAlias = defaultDbAlias,
                        NombreCampo = campoNombre,
                        NameCampoPrimary = campoPrimaryKey,
                        NombrePlantillaValidacion = nombrePlantillaValidacion,
                        id_escript = id_escript,
                        CamposTomList = new List<CamposTomList>(),
                        CamposTomSelect = new List<CamposTomSelect>(),
                        onItemAddAction = "editarRegistro",
                        onItemRemoveAction = "eliminarRegistro"
                    }
                };

                if (!string.IsNullOrEmpty(campoNombre))
                {
                    parameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = campoNombre });
                    parameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = campoNombre });
                }

                if (!string.IsNullOrEmpty(campoIdentificacion))
                {
                    parameterCampos.TomPParameterTomSelelect.CamposTomList.Add(new CamposTomList { NombreCampoTomList = campoIdentificacion });
                    parameterCampos.TomPParameterTomSelelect.CamposTomSelect.Add(new CamposTomSelect { NombreCampoTomSlect = campoIdentificacion });
                }

                // 5. Retornar resultado
                var classConfiguracionGeneralCampos = new List<Class_config_general_service> { parameterCampos };

                return new AppResponses<List<Class_config_general_service>>
                {
                    success = true,
                    message = "Configuración generada correctamente",
                    data = classConfiguracionGeneralCampos
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<Class_config_general_service>>
                {
                    success = false,
                    message = "Error inesperado al construir configuración: " + ex.Message,
                    errors = new[] { new AppError { Type = "System", Message = ex.Message } },
                    data = null
                };
            }
        }
     }
}

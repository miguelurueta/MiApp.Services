using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Radicacion.Tramite;
using RelacionCamposRutaWorklflowModel = MiApp.Models.Models.Radicacion.RelacionCamposRutaWorklflow.RelacionCamposRutaWorklflow;

namespace MiApp.Services.Service.Radicacion.RelacionCamposRutaWorklflow
{
    public interface IAsingacionValoresDatosRadicadoRutaWorklflow
    {
        Task<AppResponses<List<RelacionCamposRutaWorklflowModel>>> AsignaDatosRadicacionAsync(
            IReadOnlyCollection<RelacionCamposRutaWorklflowModel>? relaciones,
            RegistrarRadicacionEntranteRequestDto? request);
    }

    public sealed class AsingacionValoresDatosRadicadoRutaWorklflow : IAsingacionValoresDatosRadicadoRutaWorklflow
    {
        public Task<AppResponses<List<RelacionCamposRutaWorklflowModel>>> AsignaDatosRadicacionAsync(
            IReadOnlyCollection<RelacionCamposRutaWorklflowModel>? relaciones,
            RegistrarRadicacionEntranteRequestDto? request)
        {
            try
            {
                if (request == null)
                {
                    return Task.FromResult(new AppResponses<List<RelacionCamposRutaWorklflowModel>>
                    {
                        success = false,
                        message = "Request requerido",
                        data = [],
                        errors =
                        [
                            new AppError
                            {
                                Field = "request",
                                Message = "Request requerido",
                                Type = "Validation"
                            }
                        ]
                    });
                }

                if (relaciones == null || relaciones.Count == 0)
                {
                    return Task.FromResult(new AppResponses<List<RelacionCamposRutaWorklflowModel>>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = [],
                        errors = []
                    });
                }

                var campos = CamposRadicacionRequestMap.Build(request);
                var data = new List<RelacionCamposRutaWorklflowModel>(relaciones.Count);

                foreach (var relacion in relaciones)
                {
                    if (relacion == null)
                    {
                        continue;
                    }

                    campos.TryGetValue(relacion.NombreCampoPlantilla?.Trim() ?? string.Empty, out var valor);

                    data.Add(new RelacionCamposRutaWorklflowModel
                    {
                        NombreCampoPlantilla = relacion.NombreCampoPlantilla ?? string.Empty,
                        TipoCampoPlantilla = relacion.TipoCampoPlantilla ?? string.Empty,
                        DimensionCampoPlantilla = relacion.DimensionCampoPlantilla ?? string.Empty,
                        DatoCampoPlantilla = ToText(valor),
                        NombreCampoRuta = relacion.NombreCampoRuta ?? string.Empty,
                        TipoCampoRuta = relacion.TipoCampoRuta ?? string.Empty,
                        DimensionCampoRuta = relacion.DimensionCampoRuta ?? string.Empty
                    });
                }

                return Task.FromResult(new AppResponses<List<RelacionCamposRutaWorklflowModel>>
                {
                    success = true,
                    message = data.Count == 0 ? "Sin resultados" : "OK",
                    data = data,
                    errors = []
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AppResponses<List<RelacionCamposRutaWorklflowModel>>
                {
                    success = false,
                    message = "Error asignando datos de radicacion a campos relacionados workflow",
                    data = [],
                    errors =
                    [
                        new AppError
                        {
                            Field = "AsignaDatosRadicacionAsync",
                            Message = ex.Message,
                            Type = "Technical"
                        }
                    ]
                });
            }
        }

        private static string ToText(object? value)
        {
            return value?.ToString()?.Trim() ?? string.Empty;
        }
    }
}

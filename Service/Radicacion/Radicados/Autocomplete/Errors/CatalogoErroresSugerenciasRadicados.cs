namespace MiApp.Services.Service.Radicacion.Radicados.Autocomplete.Errors;

/// <summary>Once códigos públicos del contrato v1, separados de los catálogos de Consulta Previa.</summary>
public static class CatalogoErroresSugerenciasRadicados
{
    public const string Prefijo = "RADICADOS_AUTOCOMPLETE_";

    /// <summary>Resuelve estado, tipo, campo y mensaje funcional de un código reconocido.</summary>
    /// <param name="codigo">Sufijo estable del catálogo, no mensaje del proveedor.</param>
    /// <returns>Descriptor del contrato; un código no reconocido produce consulta fallida.</returns>
    public static (int EstadoHttp, string Tipo, string? Campo, string Mensaje) ConsultarDescriptorErrorSugerencias(string codigo)
        => codigo switch
        {
            "SOLICITUD_INVALIDA" => (400,"Validation","request","Verifique la solicitud de búsqueda de radicados."),
            "PLANTILLA_INVALIDA" => (400,"Validation","idPlantilla","Seleccione una plantilla válida para buscar."),
            "TEXTO_INVALIDO" => (400,"Validation","texto","Escriba entre 2 y 60 caracteres para buscar el radicado."),
            "TIPO_INVALIDO" => (400,"Validation","tipo","La dirección debe corresponder a la plantilla seleccionada."),
            "LIMITE_INVALIDO" => (400,"Validation","limite","Indique un límite entero entre 1 y 20."),
            "CONTEXTO_INVALIDO" => (400,"Validation","contexto","No fue posible validar el contexto de consulta."),
            "PLANTILLA_NO_ENCONTRADA" => (404,"Business","idPlantilla","No se encontró la plantilla seleccionada."),
            "IDENTIDAD_INCONSISTENTE" => (409,"Business",null,"No fue posible confirmar una identidad documental única."),
            "CONFIGURACION_INVALIDA" => (500,"Technical",null,"La configuración de la plantilla no permite realizar la búsqueda."),
            "DEPENDENCIA_NO_DISPONIBLE" => (503,"Technical",null,"La consulta no está disponible temporalmente. Intente nuevamente."),
            _ => (500,"Technical",null,"No fue posible consultar las sugerencias de radicados.")
        };
}

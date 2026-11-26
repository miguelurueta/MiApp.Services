using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

/// <summary>Proyecta contexto y descriptores del listado sin evaluar permisos de otros módulos.</summary>
internal static class ContratoMenuDocumental
{
    /// <summary>Agrega referencias de encaminamiento ya acreditadas, sin convertirlas en autorización.</summary>
    /// <param name="solicitud">Solicitud normalizada después de resolver su contexto por servidor.</param>
    /// <param name="filas">Filas autorizadas cuyo identificador y gabinete permanecen sin cambios.</param>
    internal static void AgregarContextoDocumental(
        ListaDocumentosRadicadosTreeQueryRequestDto solicitud, IEnumerable<UiRowDto> filas)
    {
        if (solicitud.DocumentActionsVersion != 2) return;
        foreach (var fila in filas)
        {
            var contexto = new Dictionary<string, object?>
            {
                ["ResolutionSource"] = solicitud.ResolutionSource,
                ["SourceModule"] = solicitud.SourceModule,
                ["NombreGabinete"] = solicitud.NombreGabinete,
                ["Radicado"] = solicitud.Radicado
            };
            if (ReferenciasListadoDocumental.EsOrigenPorDocumento(solicitud.ResolutionSource))
            {
                contexto.Remove("Radicado");
                contexto["IdDocumento"] = solicitud.IdDocumentoResuelto;
                if (solicitud.IdRegistroProduccionDocumental is not null)
                    contexto["IdRegistroProduccionDocumental"] = solicitud.IdRegistroProduccionDocumental;
                if (solicitud.IdRegistroMigracion is not null)
                    contexto["IdRegistroMigracion"] = solicitud.IdRegistroMigracion;
                if (solicitud.IdExpediente.HasValue) contexto["IdExpediente"] = solicitud.IdExpediente;
            }
            else if (string.Equals(solicitud.ResolutionSource, "WORKFLOW", StringComparison.OrdinalIgnoreCase))
            {
                contexto["IdRutaWorkflow"] = solicitud.IdRutaWorkflow;
                contexto["IdTareaWorkflow"] = solicitud.IdTareaWorkflow;
                contexto["WorkflowAccessMode"] = solicitud.WorkflowAccessMode;
            }
            else if (!string.IsNullOrWhiteSpace(solicitud.Tipo))
            {
                contexto["Tipo"] = solicitud.Tipo;
            }

            fila.Meta ??= new Dictionary<string, object?>();
            fila.Meta["DocumentContext"] = contexto;
        }
    }

    /// <summary>Identifica la versión de presentación sin publicar nuevas concesiones o capacidades.</summary>
    /// <param name="metadata">Metadata del resultado de consulta que se completa.</param>
    /// <param name="solicitud">Solicitud cuya versión de acciones ya fue validada.</param>
    /// <param name="requestId">Correlación de la petición recibida por el servicio.</param>
    internal static void CompletarVersionRespuesta(
        AppMeta metadata, ListaDocumentosRadicadosTreeQueryRequestDto solicitud, string requestId)
    {
        metadata.RequestId = requestId;
        metadata.ResponseVersion = solicitud.DocumentActionsVersion == 2 ? "2.0" : "1.0";
        if (solicitud.DocumentActionsVersion == 2)
        {
            metadata.Metadata ??= new Dictionary<string, object?>();
            metadata.Metadata["DocumentActionsVersion"] = 2;
        }
    }

    /// <summary>Compone el menú solicitado; Consulta conserva solo la entrada de lectura de versiones.</summary>
    /// <param name="tabla">Tabla documental cuyas opciones se sustituyen para la versión dos.</param>
    /// <param name="solicitud">Contexto acreditado; la versión omitida o uno mantiene el menú anterior.</param>
    /// <param name="accionEliminar">Descriptor de eliminación existente cuyo Request y validación se conservan.</param>
    internal static void AplicarMenuDocumental(
        DynamicUiTableDto tabla, ListaDocumentosRadicadosTreeQueryRequestDto solicitud, UiActionDto accionEliminar)
    {
        if (solicitud.DocumentActionsVersion != 2) return;
        var consulta = string.Equals(solicitud.SourceModule, "CONSULTA", StringComparison.OrdinalIgnoreCase);
        var versiones = CrearAccionModulo("ver_versiones", "Versiones del documento");
        accionEliminar.Label = "Eliminar documento";
        tabla.MenuActions = consulta
            ? [versiones]
            : [
                accionEliminar,
                CrearAccionModulo("cambiar_tipologia", "Cambiar tipología"),
                CrearAccionModulo("firmar_documento", "Firma digital"),
                versiones,
                CrearAccionModulo("reemplazar_documento", "Reemplazar documento")
            ];
        tabla.RowActions = [];
        if (!tabla.Columns.Any(columna => string.Equals(columna.Key, "acciones", StringComparison.Ordinal)))
        {
            tabla.Columns.Add(new UiColumnDto
            {
                Key = "acciones", ColumnName = "acciones", HeaderName = string.Empty,
                DataType = "action", RenderType = "grid_actions", IsActionColumn = true,
                Visible = true, Sortable = false, Filterable = false,
                Order = tabla.Columns.Count + 1, Width = 84
            });
        }
        tabla.CellActions =
        [
            new UiCellActionDto
            {
                ColumnKey = "acciones",
                Action = new UiActionDto
                {
                    ActionId = "documento_menu", Label = "Acciones", Placement = "row",
                    Presentation = "icon_button", Behavior = "client_event", Tone = "primary",
                    BehaviorConfig = new Dictionary<string, object?>
                    {
                        ["menuItems"] = tabla.MenuActions.Select(accion => accion.ActionId).ToArray()
                    }
                }
            }
        ];
    }

    /// <summary>Crea un evento de módulo con referencias planas y sin URL o permiso de ejecución inventados.</summary>
    /// <param name="actionId">Identificador estable que selecciona el handler del consumidor.</param>
    /// <param name="etiqueta">Texto de la opción observado en el menú acordado.</param>
    /// <returns>Descriptor de presentación cuyo módulo valida y ejecuta su propia operación.</returns>
    private static UiActionDto CrearAccionModulo(string actionId, string etiqueta) => new()
    {
        ActionId = actionId, Label = etiqueta, Placement = "row", Presentation = "menu_item",
        Behavior = "client_event", RequiresConfirm = false,
        Request = new DynamicUiActionRequestDto
        {
            RowIdField = "ID",
            PayloadFields = new Dictionary<string, string>
            {
                ["IdDocumento"] = "ID", ["NombreGabinete"] = "NOMBRE_GABINETE"
            }
        },
        BehaviorConfig = new Dictionary<string, object?> { ["eventName"] = $"gestor_documental.{actionId}" }
    };
}

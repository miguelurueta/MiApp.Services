using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System.Collections.Generic;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WFD
{
    public static class WorkflowDiagramadorPermissionMetadata
    {
        private const string Table = "wf_perfil_diagramador";

        public static IEnumerable<PermissionMetadata> All()
        {
            yield return P("wf.diagram.importador.ruta", "IMPORTADOR_RUTA", "Importar ruta");
            yield return P("wf.diagram.flujo.crear", "CREA_FLUJO_TRABAJO", "Crear flujo");
            yield return P("wf.diagram.actividad.agregar", "AGREGA_ACTIVIDAD", "Agregar actividad");
            yield return P("wf.diagram.actividad.conectar", "CONECTA_ACTIVIDAD", "Conectar actividad");
            yield return P("wf.diagram.actividad.eliminar", "ELIMINA_ACTIVIDAD", "Eliminar actividad");
            yield return P("wf.diagram.conector.eliminar", "ELIMINA_CONECTOR", "Eliminar conector");
            yield return P("wf.diagramador", "DIAGRAMADOR", "Acceso diagramador");
        }

        private static PermissionMetadata P(string claim, string field, string desc)
            => new()
            {
                Claim = claim,
                Modulo = "WFD",
                Table = Table,
                Field = field,
                Description = desc
            };
    }
}

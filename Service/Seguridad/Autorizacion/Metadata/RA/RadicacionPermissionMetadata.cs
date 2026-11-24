using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System.Collections.Generic;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata.RA
{
    public static class RadicacionPermissionMetadata
    {
        private const string Table = "perfilar_usuario_radicador";

        /// <summary>Enumera metadatos de permisos RADICACION e identifica el campo persistido de cambio de tipología.</summary>
        /// <returns>Catálogo compatible con los consumidores de metadatos del módulo.</returns>
        public static IEnumerable<PermissionMetadata> All()
        {
            yield return P("ra.documentos.cambiar-tipologia", "UTIL_RA_UPDATE_TIPOLOGIA", "Cambiar tipología documental");

            // =========================
            // CONSULTAS
            // =========================
            yield return P("ra.consultar", "CONSULTAR", "Consultar radicados");

            // =========================
            // CONTROL
            // =========================
            yield return P("ra.control.archivar", "CONTROL_ARCHIVAR", "Archivar radicado");
            yield return P("ra.control.correspondencia", "CONTROL_CORRESPONDENCIA", "Control correspondencia");
            yield return P("ra.control.reasignar", "CONTROL_REASIGNAR", "Reasignar radicado");
            yield return P("ra.control.reversar", "CONTROL_REVERSAR", "Reversar radicado");

            // =========================
            // CORRESPONDENCIA
            // =========================
            yield return P("ra.correspondencia.gestion.simple", "GESTION_SIMPLE", "Gestión simple correspondencia");
            yield return P("ra.correspondencia.historial", "HISTORIAL", "Historial correspondencia");
            yield return P("ra.correspondencia.reasignar", "REASIGNAR", "Reasignar correspondencia");
            yield return P("ra.correspondencia.remision.interna", "REMISION_INTERNA", "Remisión interna");

            // =========================
            // DESTINO INTERNO
            // =========================
            yield return P("ra.destino.interno.adicionar", "DESTINO_INTERNO_ADICIONAR", "Adicionar destino interno");

            // =========================
            // GESTIÓN
            // =========================
            yield return P("ra.gestion.correspondencia", "GESTION_CORRESPONDENCIA", "Gestión de correspondencia");
            yield return P("ra.gestion.reportes", "GESTION_REPORTES", "Gestión de reportes");
            yield return P("ra.gestion.respuesta", "GESTION_RESPUESTA", "Gestión de respuestas");

            // =========================
            // GUÍAS
            // =========================
            yield return P("ra.guia.editar", "GUIA_EDITAR", "Editar guía");
            yield return P("ra.guia.eliminar", "GUIA_ELIMINAR", "Eliminar guía");

            // =========================
            // RADICACIÓN INTERNA
            // =========================
            yield return P("ra.interna.consultar", "INTERNA_CONSULTAR", "Consultar radicación interna");
            yield return P("ra.interna.documento.editar", "INTERNA_DOC_EDITAR", "Editar documento interno");
            yield return P("ra.interna.nombre.tercero", "INTERNA_NOMBRE_TERCERO", "Nombre tercero interno");
            yield return P("ra.interna.radicacion", "INTERNA_RADICACION", "Radicación interna");
            yield return P("ra.interna.radicado.editar", "INTERNA_RADICADO_EDITAR", "Editar radicado interno");

            // =========================
            // TERCEROS
            // =========================
            yield return P("ra.interna.tercero.adicionar", "TERCERO_ADICIONAR", "Adicionar tercero");
            yield return P("ra.interna.tercero.editar", "TERCERO_EDITAR", "Editar tercero");
            yield return P("ra.interna.tercero.eliminar", "TERCERO_ELIMINAR", "Eliminar tercero");

            // =========================
            // TIPO TRÁMITE
            // =========================
            yield return P("ra.interna.tipo.tramite.editar", "TIPO_TRAMITE_EDITAR", "Editar tipo de trámite");

            // =========================
            // RADICADO
            // =========================
            yield return P("ra.radicado.imprimir", "RADICADO_IMPRIMIR", "Imprimir radicado");

            yield return P("ra.correspondencia.archivar", "COR_ARCHIVAR", "Archivar correspondencia");
            yield return P("ra.correspondencia.reversar", "COR_REVERSAR", "Reversar correspondencia");

            yield return P("ra.guia.generar", "GUIA_GENERAR", "Generar guía");
            yield return P("ra.guia.imprimir", "GUIA_IMPRIMIR", "Imprimir guía");

            yield return P("ra.radicado.crear", "RADICADO_CREAR", "Crear radicado");
            yield return P("ra.radicado.editar", "RADICADO_EDITAR", "Editar radicado");
            yield return P("ra.radicado.eliminar", "RADICADO_ELIMINAR", "Eliminar radicado");
            yield return P("ra.consulta-previa.anexar-expediente", "CONSULTA_PREVIA_ANEXAR_EXPEDIENTE", "Anexar expediente desde consulta previa");
            yield return P("ra.consulta-previa.relacionar-radicado", "CONSULTA_PREVIA_RELACIONAR_RADICADO", "Relacionar radicados desde consulta previa");

        }

        private static PermissionMetadata P(string claim, string field, string desc)
            => new()
            {
                Claim = claim,
                Modulo = "RA",
                Table = Table,
                Field = field,
                Description = desc
            };
    }
}

using System;
using System.Collections.Generic;
using System.Text;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Claims
{
    /// <summary>
    /// 🔐 Catálogo ÚNICO de claims GD
    /// Fuente de verdad para builders y metadata
    /// </summary>
    public static class DocuArchiGDClaims
    {
        public const string CambiarTipologiaDocumental = "gd.produccion.documentos.cambiar-tipologia";

        // ---- Manager ----
        public const string ManagerProduccion = "gd.manager.produccion";
        public const string ManagerConfiguracion = "gd.manager.configuracion";
        public const string ManagerGestion = "gd.manager.gestion";

        // ---- Documentos ----
        public const string DocGenerar = "gd.doc.generar";
        public const string DocAnular = "gd.doc.anular";
        public const string DocEliminar = "gd.doc.eliminar";
        public const string DocAlmacenar = "gd.doc.almacenar";
        public const string DocRadicarEnviar = "gd.doc.radicar.enviar";
        public const string DocRegistrar = "gd.doc.registrar";
        public const string DocEditar = "gd.doc.editar";
        public const string DocEliminarRegistro = "gd.doc.eliminar.registro";
        public const string DocArchivar = "gd.doc.archivar";
        public const string DocClasificar = "gd.doc.clasificar";
        public const string DocAsignarUC = "gd.doc.asignar.uc";
        public const string DocAsignarExp = "gd.doc.asignar.exp";
        public const string DocSeleccionarClase = "gd.doc.seleccionar.clase";
        public const string DocTRDAplicar = "gd.doc.trd.aplicar";
        public const string DocTrasladar = "gd.doc.trasladar";

        // ---- Unidades de conservación ----
        public const string UCRegistrar = "gd.uc.registrar";
        public const string UCEditar = "gd.uc.editar";
        public const string UCEliminar = "gd.uc.eliminar";
        public const string UCArchivar = "gd.uc.archivar";
        public const string UCClasificar = "gd.uc.clasificar";
        public const string UCTrasladar = "gd.uc.trasladar";
        public const string UCTRDAplicar = "gd.uc.trd.aplicar";

        // ---- Expedientes ----
        public const string ExpRegistrar = "gd.exp.registrar";
        public const string ExpEditar = "gd.exp.editar";
        public const string ExpEliminar = "gd.exp.eliminar";
        public const string ExpArchivar = "gd.exp.archivar";
        public const string ExpClasificar = "gd.exp.clasificar";
        public const string ExpTrasladar = "gd.exp.trasladar";
        public const string ExpTRDAplicar = "gd.exp.trd.aplicar";

        // ---- Consultas ----
        public const string ConsultaExpediente = "gd.consulta.expediente";
        public const string ConsultaTRD = "gd.consulta.trd";
        public const string ConsultaCCD = "gd.consulta.ccd";

        // ---- Firma ----
        public const string FirmaDigital = "gd.firma.digital";

        // ---- Correspondencia ----
        public const string CorArchivarTramite = "gd.cor.archiva.tramite";

        // ---- Migración ----
        public const string MigraConsulta = "gd.migra.consulta";

        public const string GA_PRESTAMO_ARCHIVO = "gd.archivo.prestamo";

    }
}

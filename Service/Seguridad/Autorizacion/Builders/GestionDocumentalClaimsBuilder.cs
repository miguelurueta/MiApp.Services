using System.Collections.Generic;
using System.Security.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Builders
{
    /// <summary>
    /// 🧱 Builder de claims GD
    /// </summary>
    public static class GestionDocumentalClaimsBuilder
    {
        public static IEnumerable<Claim> Build(dynamic perfil)
        {
            var claims = new List<Claim>();

            if (perfil == null) return claims;

            if (perfil.Generar_Documento)
                claims.Add(P(DocuArchiGDClaims.DocGenerar));

            if (perfil.Radicar_enviar_documento)
                claims.Add(P(DocuArchiGDClaims.DocRadicarEnviar));

            if (perfil.Eliminar_documento)
                claims.Add(P(DocuArchiGDClaims.DocEliminar));

            if (perfil.Manager_Produccion)
                claims.Add(P(DocuArchiGDClaims.ManagerProduccion));

            if (perfil.UTIL_MODULO_CONSULTA_MIGRA_FORMATO_ARCHIVO)
            {
                claims.Add(P(DocuArchiGDClaims.MigraConsulta));
            }
            else {
                var k = 1;
            }



                // 👉 agrega aquí progresivamente los demás
                return claims;
        }

        private static Claim P(string value) =>
            new Claim(DocuArchiClaimTypes.permisos, value);
    }
}


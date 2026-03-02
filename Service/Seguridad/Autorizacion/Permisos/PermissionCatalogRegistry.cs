using System;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Permisos
{
    public static class PermissionCatalogRegistry
    {
        public static IReadOnlyCollection<string> GetAllPermissions()
        {
            var catalogs = new[]
            {
            typeof(DocuArchiPermissionsGD),
            typeof(DocuArchiPermissionsWF),
            typeof(DocuArchiPermissionsWFDiagramador),
            typeof(DocuArchiPermissionsRA)
        };

            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in catalogs)
            {
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (f.FieldType == typeof(string) && f.GetValue(null) is string v && !string.IsNullOrWhiteSpace(v))
                        perms.Add(v);
                }
            }

            return perms;
        }
    }

}
